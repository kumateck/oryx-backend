using APP.Extensions;
using APP.IRepository;
using APP.Services.Rnd;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.RndProjects;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class RndProjectRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IApprovalRepository approvalRepository
) : IRndProjectRepository
{
    private static Result<RndProject> ValidateStatus(RndProject project, params RndProjectStatus[] allowed)
    {
        if (!allowed.Contains(project.Status))
            return Error.Validation(
                "RndProject.InvalidStatus",
                $"This action is not allowed while the project is {project.Status}."
            );

        return project;
    }

    private async Task<Result> ValidateReferences(Guid? productId, Guid? qtppFormId, Guid? attachmentId)
    {
        if (productId.HasValue && !await context.Products.IgnoreQueryFilters().AnyAsync(p => p.Id == productId.Value))
            return Error.NotFound("RndProject.ProductNotFound", "Product not found.");
        var deletedProduct = await DeletedProductGuard.Refuse(context, productId);
        if (deletedProduct is not null) return deletedProduct;

        if (qtppFormId.HasValue && !await context.Forms.AnyAsync(f => f.Id == qtppFormId.Value))
            return Error.NotFound("RndProject.FormNotFound", "QTPP form not found.");

        if (attachmentId.HasValue && !await context.Attachments.AnyAsync(a => a.Id == attachmentId.Value))
            return Error.NotFound("Attachment.NotFound", "Attachment not found.");

        return Result.Success();
    }

    private async Task<Error> ValidateDetails(string title, string objective, RndProjectPurpose purpose, Guid? productId, Guid? requestingDepartmentId)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(objective))
            return Error.Validation("RndProject.Details", "Give the project a title and an objective.");
        if (purpose == RndProjectPurpose.Redevelopment && productId is null)
            return Error.Validation("RndProject.Product", "Choose the product being redeveloped.");
        // Whether a new idea becomes a product is decided by its results, so it is linked to one later (LinkProduct).
        if (purpose == RndProjectPurpose.NewProduct && productId is not null)
            return Error.Validation("RndProject.Product", "A new product has no product yet. Link it after a trial has met its objective, or choose redevelopment.");
        return requestingDepartmentId is { } id && !await context.Departments.AnyAsync(d => d.Id == id && d.Type == DepartmentType.Production)
            ? Error.Validation("RndProject.RequestingDepartment", "Choose a production department.") : null;
    }

    public async Task<Result<Guid>> CreateProject(CreateRndProjectRequest request, Guid userId)
    {
        var validation = await ValidateReferences(request.ProductId, request.QtppFormId, request.AttachmentId);
        if (validation.IsFailure)
            return Result.Failure<Guid>(validation.Errors);
        var details = await ValidateDetails(request.Title, request.Objective, request.Purpose, request.ProductId, request.RequestingDepartmentId);
        if (details is not null) return details;

        // Many sites have no R&D department. Each trial names the department whose store supplies it.
        var department = await context.Departments.FirstOrDefaultAsync(d => d.Type == DepartmentType.RnD);

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var project = mapper.Map<RndProject>(request);
        project.Code = await RndCodes.Next(context, "RND", context.RndProjects.IgnoreQueryFilters().Select(p => p.Code));
        project.DepartmentId = department?.Id;
        project.RequestedById = userId;
        project.Status = RndProjectStatus.Intake;
        project.Approved = false;
        project.CreatedById = userId;

        await context.RndProjects.AddAsync(project);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();

        await approvalRepository.CreateInitialApprovalsAsync(nameof(RndProject), project.Id);

        return project.Id;
    }

    public async Task<Result> UpdateProject(Guid id, UpdateRndProjectRequest request, Guid userId)
    {
        var project = await context.RndProjects.FirstOrDefaultAsync(p => p.Id == id);
        if (project is null)
            return Error.NotFound("RndProject.NotFound", "R&D project not found.");

        var statusCheck = ValidateStatus(project, RndProjectStatus.Intake, RndProjectStatus.FeasibilityReview);
        if (statusCheck.IsFailure)
            return statusCheck.Error;

        var validation = await ValidateReferences(request.ProductId, request.QtppFormId, request.AttachmentId);
        if (validation.IsFailure)
            return validation;
        var details = await ValidateDetails(request.Title, request.Objective, request.Purpose, request.ProductId, request.RequestingDepartmentId);
        if (details is not null) return details;

        project.Purpose = request.Purpose;
        project.RequestingDepartmentId = request.RequestingDepartmentId;
        project.ProductId = request.ProductId;
        project.Title = request.Title;
        project.Objective = request.Objective;
        project.TargetLaunchDate = request.TargetLaunchDate;
        project.QtppFormId = request.QtppFormId;
        project.AttachmentId = request.AttachmentId;
        project.LastUpdatedById = userId;

        context.RndProjects.Update(project);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteProject(Guid id, Guid userId)
    {
        var project = await context.RndProjects.FirstOrDefaultAsync(p => p.Id == id);
        if (project is null)
            return Error.NotFound("RndProject.NotFound", "R&D project not found.");

        var statusCheck = ValidateStatus(project, RndProjectStatus.Intake);
        if (statusCheck.IsFailure)
            return statusCheck.Error;

        project.DeletedAt = DateTime.UtcNow;
        project.LastDeletedById = userId;

        context.RndProjects.Update(project);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private IQueryable<RndProject> ProjectDetailQuery() =>
        context
            .RndProjects.IgnoreQueryFilters().AsSplitQuery()
            .Where(p => !p.DeletedAt.HasValue)
            .Include(p => p.Product)
            .Include(p => p.Department)
            .Include(p => p.RequestingDepartment)
            .Include(p => p.RequestedBy);

    public async Task<Result<RndProjectDto>> GetProject(Guid id)
    {
        var project = await ProjectDetailQuery().FirstOrDefaultAsync(p => p.Id == id);
        return project is null
            ? Error.NotFound("RndProject.NotFound", "R&D project not found.")
            : mapper.Map<RndProjectDto>(project);
    }

    public async Task<Result<Paginateable<IEnumerable<RndProjectDto>>>> GetProjects(
        int page,
        int pageSize,
        string searchQuery,
        RndProjectStatus? status
    )
    {
        var query = ProjectDetailQuery().AsQueryable();

        if (status.HasValue)
            query = query.Where(p => p.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(searchQuery))
            query = query.WhereSearch(searchQuery, p => p.Code, p => p.Title);

        query = query.OrderByDescending(p => p.CreatedAt);

        return await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize, mapper.Map<RndProjectDto>);
    }
}

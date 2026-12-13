using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.RndFormulations;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

public class RndFormulationRepository(ApplicationDbContext context, IMapper mapper) : IRndFormulationRepository
{
    private static Result<RndFormulation> ValidateStatus(
        RndFormulation formulation,
        params RndFormulationStatus[] allowed
    )
    {
        if (!allowed.Contains(formulation.Status))
            return Error.Validation(
                "RndFormulation.InvalidStatus",
                $"This action is not allowed while the formulation is {formulation.Status}."
            );

        return formulation;
    }

    private async Task<Result<List<RndFormulationItem>>> BuildItems(
        List<CreateRndFormulationItemRequest> requestItems
    )
    {
        if (requestItems.Count == 0)
            return Error.Validation("RndFormulation.Items", "Add at least one material to the formula.");
        if (requestItems.Any(item => item.BaseQuantity < 0 || item.Percentage is < 0 or > 100 || item.OveragePercent < 0))
            return Error.Validation("RndFormulation.Quantity", "Quantities cannot be negative, and a percentage cannot be above 100.");
        if (requestItems.Any(item => item.OveragePercent > 0 && string.IsNullOrWhiteSpace(item.OverageReason)))
            return Error.Validation("RndFormulation.Overage", "Say why each overage is needed.");

        var materialIds = requestItems.Select(i => i.MaterialId).ToList();
        var existingMaterialIds = await context
            .Materials.Where(m => materialIds.Contains(m.Id))
            .Select(m => m.Id)
            .ToListAsync();
        var missing = materialIds.Except(existingMaterialIds).ToList();
        if (missing.Count != 0)
            return Error.NotFound("RndFormulation.MaterialNotFound", "One or more materials were not found.");

        var items = requestItems
            .Select(item => new RndFormulationItem
            {
                MaterialId = item.MaterialId,
                MaterialTypeId = item.MaterialTypeId,
                Grade = item.Grade,
                CasNumber = item.CasNumber,
                Order = item.Order,
                IsSubstitutable = item.IsSubstitutable,
                BaseQuantity = item.BaseQuantity,
                BaseUoMId = item.BaseUoMId,
                Percentage = item.Percentage,
                Function = item.Function,
                OveragePercent = item.OveragePercent,
                OverageReason = item.OverageReason,
                Substitutes = item
                    .SubstituteMaterialIds.Select(substituteId => new RndFormulationItemSubstitute
                    {
                        SubstituteMaterialId = substituteId,
                    })
                    .ToList(),
            })
            .ToList();

        return items;
    }

    public async Task<Result<Guid>> CreateFormulation(
        Guid rndProjectId,
        CreateRndFormulationRequest request,
        Guid userId
    )
    {
        var project = await context.RndProjects.FirstOrDefaultAsync(p => p.Id == rndProjectId);
        if (project is null)
            return Error.NotFound("RndFormulation.ProjectNotFound", "R&D project not found.");

        var approvalGate = project.EnsureApprovedForProgression("R&D project");
        if (approvalGate.IsFailure)
            return approvalGate.Error;
        if (Closed(project) is { } closed) return closed;

        var itemsResult = await BuildItems(request.Items);
        if (itemsResult.IsFailure)
            return Result.Failure<Guid>(itemsResult.Errors);

        await using var transaction = await Begin();
        var formulation = new RndFormulation
        {
            RndProjectId = rndProjectId,
            Version = await NextVersion(rndProjectId),
            Status = RndFormulationStatus.Draft,
            Approved = false,
            Items = itemsResult.Value,
            CreatedById = userId,
        };

        await context.RndFormulations.AddAsync(formulation);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return formulation.Id;
    }

    public async Task<Result<Guid>> CreateNewVersion(
        Guid previousFormulationId,
        CreateRndFormulationRequest request,
        Guid userId
    )
    {
        if (string.IsNullOrWhiteSpace(request.ChangeReason))
            return Error.Validation("RndFormulation.ChangeReason", "Say what changed and why.");

        var previous = await context.RndFormulations.FirstOrDefaultAsync(f => f.Id == previousFormulationId);
        if (previous is null)
            return Error.NotFound("RndFormulation.NotFound", "Formulation not found.");

        var project = await context.RndProjects.FirstOrDefaultAsync(p => p.Id == previous.RndProjectId);
        if (project is null)
            return Error.NotFound("RndFormulation.ProjectNotFound", "R&D project not found.");

        var approvalGate = project.EnsureApprovedForProgression("R&D project");
        if (approvalGate.IsFailure)
            return approvalGate.Error;
        if (Closed(project) is { } closed) return closed;

        var itemsResult = await BuildItems(request.Items);
        if (itemsResult.IsFailure)
            return Result.Failure<Guid>(itemsResult.Errors);

        await using var transaction = await Begin();
        var newVersion = new RndFormulation
        {
            RndProjectId = previous.RndProjectId,
            Version = await NextVersion(previous.RndProjectId),
            SupersedesId = previous.Id,
            ChangeReason = request.ChangeReason.Trim(),
            Status = RndFormulationStatus.Draft,
            Approved = false,
            Items = itemsResult.Value,
            CreatedById = userId,
        };

        // The previous version stays usable until this one is approved; see RndFormulationApproval.
        await context.RndFormulations.AddAsync(newVersion);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return newVersion.Id;
    }

    private async Task<IDbContextTransaction> Begin() =>
        context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;

    /// <summary>Numbers run across the whole project, so "version 3" names one formula and no other.</summary>
    private async Task<int> NextVersion(Guid projectId)
    {
        if (context.Database.IsRelational())
            await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndProjects" WHERE "Id" = {projectId} FOR UPDATE""");
        return (await context.RndFormulations.Where(f => f.RndProjectId == projectId).MaxAsync(f => (int?)f.Version) ?? 0) + 1;
    }

    public async Task<Result> UpdateFormulation(Guid id, CreateRndFormulationRequest request, Guid userId)
    {
        await using var transaction = await Begin();
        // Starting a trial locks the same row, so a formula cannot change while a trial is copying it.
        if (transaction is not null)
            await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndFormulations" WHERE "Id" = {id} FOR UPDATE""");
        var formulation = await context
            .RndFormulations.Include(f => f.Items)
                .ThenInclude(i => i.Substitutes)
            .FirstOrDefaultAsync(f => f.Id == id);
        if (formulation is null)
            return Error.NotFound("RndFormulation.NotFound", "Formulation not found.");

        var statusCheck = ValidateStatus(formulation, RndFormulationStatus.Draft);
        if (statusCheck.IsFailure)
            return statusCheck.Error;

        if (formulation.LockedAt.HasValue)
            return Error.Conflict(
                "RndFormulation.Locked",
                "A trial has used this version, so it can no longer change. Create a new version."
            );

        var itemsResult = await BuildItems(request.Items);
        if (itemsResult.IsFailure)
            return Result.Failure(itemsResult.Errors);

        context.RndFormulationItems.RemoveRange(formulation.Items);
        formulation.Items = itemsResult.Value;
        formulation.LastUpdatedById = userId;

        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateStatus(Guid id, RndFormulationStatus status, Guid userId)
    {
        var formulation = await context.RndFormulations.FirstOrDefaultAsync(f => f.Id == id);
        if (formulation is null)
            return Error.NotFound("RndFormulation.NotFound", "Formulation not found.");

        if (status == RndFormulationStatus.InReview && await Incomplete(id) is { } incomplete) return incomplete;

        var validTransition = (formulation.Status, status) switch
        {
            (RndFormulationStatus.Draft, RndFormulationStatus.InReview) => true,
            (RndFormulationStatus.InReview, RndFormulationStatus.Draft) => true,
            _ => false,
        };

        if (!validTransition)
            return Error.Validation(
                "RndFormulation.InvalidStatus",
                $"Cannot move a formulation from {formulation.Status} to {status}."
            );

        formulation.Status = status;
        formulation.LastUpdatedById = userId;

        context.RndFormulations.Update(formulation);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>A reviewer must be able to see what every material is for and how much of it is used.</summary>
    private async Task<Error> Incomplete(Guid id)
    {
        var items = await context.RndFormulationItems.Where(item => item.RndFormulationId == id && item.DeletedAt == null)
            .Select(item => new { item.Material.Name, item.Function, item.BaseQuantity, item.BaseUoMId, item.Percentage }).ToListAsync();
        if (items.Count == 0) return Error.Conflict("RndFormulation.Empty", "The formula has no materials.");
        var missing = items.Where(item => string.IsNullOrWhiteSpace(item.Function) || item.BaseQuantity <= 0 || item.BaseUoMId is null).Select(item => item.Name).ToList();
        if (missing.Count == 0 && items.Sum(item => item.Percentage ?? 0) > 100.5m)
            return Error.Conflict("RndFormulation.Percentages", "The percentages add up to more than 100.");
        return missing.Count == 0 ? null
            : Error.Conflict("RndFormulation.Incomplete", $"Give the function, quantity and unit of: {string.Join(", ", missing)}.");
    }

    /// <summary>A formula is written while the project is being developed or transferred.</summary>
    private static Error Closed(DOMAIN.Entities.RndProjects.RndProject project) =>
        project.Status is DOMAIN.Entities.RndProjects.RndProjectStatus.InDevelopment or DOMAIN.Entities.RndProjects.RndProjectStatus.TechnologyTransfer ? null
            : Error.Conflict("RndFormulation.Project", "The project must be in development or transfer.");

    private IQueryable<RndFormulation> FormulationDetailQuery() =>
        context
            .RndFormulations.IgnoreQueryFilters().AsSplitQuery()
            .Include(f => f.Items.Where(i => i.DeletedAt == null))
                .ThenInclude(i => i.Material)
            .Include(f => f.Items)
                .ThenInclude(i => i.MaterialType)
            .Include(f => f.Items)
                .ThenInclude(i => i.BaseUoM)
            .Include(f => f.Items)
                .ThenInclude(i => i.Substitutes.Where(s => s.DeletedAt == null));

    private RndFormulationDto MapFormulation(RndFormulation formulation)
    {
        var dto = mapper.Map<RndFormulationDto>(formulation);
        dto.Items = formulation
            .Items.Select(item => new RndFormulationItemDto
            {
                Id = item.Id,
                Material = mapper.Map<CollectionItemDto>(item.Material),
                MaterialType = mapper.Map<CollectionItemDto>(item.MaterialType),
                Grade = item.Grade,
                CasNumber = item.CasNumber,
                Order = item.Order,
                IsSubstitutable = item.IsSubstitutable,
                BaseQuantity = item.BaseQuantity,
                BaseUoM = mapper.Map<CollectionItemDto>(item.BaseUoM),
                Percentage = item.Percentage,
                Function = item.Function,
                OveragePercent = item.OveragePercent,
                OverageReason = item.OverageReason,
                SubstituteMaterialIds = item.Substitutes.Select(s => s.SubstituteMaterialId).ToList(),
            })
            .ToList();
        return dto;
    }

    public async Task<Result<RndFormulationDto>> GetFormulation(Guid id)
    {
        var formulation = await FormulationDetailQuery().FirstOrDefaultAsync(f => f.Id == id);
        return formulation is null
            ? Error.NotFound("RndFormulation.NotFound", "Formulation not found.")
            : MapFormulation(formulation);
    }

    public async Task<Result<Paginateable<IEnumerable<RndFormulationDto>>>> GetFormulationsForProject(
        Guid rndProjectId,
        int page,
        int pageSize
    )
    {
        var query = FormulationDetailQuery()
            .Where(f => f.RndProjectId == rndProjectId)
            .OrderByDescending(f => f.Version)
            .AsQueryable();

        return await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize, MapFormulation);
    }

    public Task<Result<Paginateable<IEnumerable<RndFormulationReviewDto>>>> GetReviewQueue(
        int page,
        int pageSize
    ) => RndFormulationReviewQueue.Get(context, mapper, page, pageSize);

    public Task<Result<RndFormulationReviewDto>> GetReviewItem(Guid formulationId) =>
        RndFormulationReviewQueue.GetItem(context, mapper, formulationId);
}

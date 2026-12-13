using APP.Extensions;
using APP.IRepository;
using APP.Services.Rnd;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndTrialBatches;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class RndTrialBatchRepository(ApplicationDbContext context, IMapper mapper) : IRndTrialBatchRepository
{
    public async Task<Result<Guid>> CreateTrialBatch(
        Guid rndProjectId,
        CreateRndTrialBatchRequest request,
        Guid userId
    )
    {
        var project = await context.RndProjects.FirstOrDefaultAsync(p => p.Id == rndProjectId);
        if (project is null)
            return Error.NotFound("RndTrialBatch.ProjectNotFound", "R&D project not found.");

        var approvalGate = project.EnsureApprovedForProgression("R&D project");
        if (approvalGate.IsFailure)
            return approvalGate.Error;
        if (project.Status is not (DOMAIN.Entities.RndProjects.RndProjectStatus.InDevelopment or DOMAIN.Entities.RndProjects.RndProjectStatus.TechnologyTransfer))
            return Error.Conflict("RndTrialBatch.Project", "The project must be in development or transfer.");

        var formulation = await context.RndFormulations.FirstOrDefaultAsync(f =>
            f.Id == request.RndFormulationId
        );
        if (formulation is null)
            return Error.NotFound("RndTrialBatch.FormulationNotFound", "Formulation not found.");

        if (formulation.RndProjectId != rndProjectId)
            return Error.Validation(
                "RndTrialBatch.FormulationMismatch",
                "This formulation does not belong to the specified R&D project."
            );

        if (request.ProtocolFormId.HasValue && !await context.Forms.AnyAsync(f => f.Id == request.ProtocolFormId))
            return Error.NotFound("RndTrialBatch.FormNotFound", "Protocol form not found.");

        if (formulation.Status == RndFormulationStatus.Superseded)
            return Error.Conflict("RndTrialBatch.FormulationSuperseded", "This formula version has been replaced. Choose the current version.");

        if (request.BatchSize <= 0)
            return Error.Validation("RndTrialBatch.BatchSize", "Enter a batch size greater than zero.");
        if (request.BatchSizeUoMId is null || !await context.UnitOfMeasures.AnyAsync(unit => unit.Id == request.BatchSizeUoMId))
            return Error.Validation("RndTrialBatch.BatchSizeUnit", "Choose the batch size unit.");

        if (!Enum.IsDefined(request.Purpose) || !Enum.IsDefined(request.ScaleType))
            return Error.Validation("RndTrialBatch.Purpose", "Choose the purpose and the scale.");
        if (request.RndTechnologyTransferId is { } transferId)
        {
            var transfer = await context.RndTechnologyTransfers.FirstOrDefaultAsync(item => item.Id == transferId && item.RndProjectId == rndProjectId);
            if (transfer is null) return Error.NotFound("RndTrialBatch.TransferNotFound", "Choose a transfer on this project.");
            if (transfer.Status != DOMAIN.Entities.RndTechnologyTransfers.RndTechnologyTransferStatus.InProgress)
                return Error.Conflict("RndTrialBatch.TransferStatus", "Transfer batches are made while the transfer is in progress.");
            if (transfer.RndFormulationId != request.RndFormulationId)
                return Error.Validation("RndTrialBatch.TransferFormula", "A transfer batch must use the formula being transferred.");
            if (request.Purpose == RndTrialPurpose.Trial)
                return Error.Validation("RndTrialBatch.TransferPurpose", "A transfer batch is a scale-up or validation batch.");
        }

        if (request.DepartmentId is not { } departmentId || (await RndTrialDepartments.List(context, rndProjectId)).All(item => item.Id != departmentId))
            return RndTrialDepartments.Unknown;

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var trialBatch = mapper.Map<RndTrialBatch>(request);
        trialBatch.RndProjectId = rndProjectId;
        trialBatch.BatchCode = await RndCodes.Next(context, "TRB", context.RndTrialBatches.Select(b => b.BatchCode));
        trialBatch.Status = RndTrialBatchStatus.Planned;
        trialBatch.CreatedById = userId;

        await context.RndTrialBatches.AddAsync(trialBatch);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return trialBatch.Id;
    }

    public async Task<Result<List<RndTrialDepartmentDto>>> GetDepartments(Guid rndProjectId) =>
        await context.RndProjects.AnyAsync(item => item.Id == rndProjectId)
            ? await RndTrialDepartments.List(context, rndProjectId)
            : Error.NotFound("RndTrialBatch.ProjectNotFound", "R&D project not found.");

    private IQueryable<RndTrialBatch> TrialBatchDetailQuery() =>
        context
            .RndTrialBatches.AsSplitQuery()
            .Include(b => b.BatchSizeUoM)
            .Include(b => b.Department)
            .Include(b => b.PerformedBy);

    public async Task<Result<RndTrialBatchDto>> GetTrialBatch(Guid id)
    {
        var trialBatch = await TrialBatchDetailQuery().FirstOrDefaultAsync(b => b.Id == id);
        return trialBatch is null
            ? Error.NotFound("RndTrialBatch.NotFound", "Trial batch not found.")
            : mapper.Map<RndTrialBatchDto>(trialBatch);
    }

    public async Task<Result<Paginateable<IEnumerable<RndTrialBatchDto>>>> GetTrialBatchesForProject(
        Guid rndProjectId,
        int page,
        int pageSize
    )
    {
        var query = TrialBatchDetailQuery()
            .Where(b => b.RndProjectId == rndProjectId)
            .OrderByDescending(b => b.CreatedAt)
            .AsQueryable();

        return await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize, mapper.Map<RndTrialBatchDto>);
    }
}

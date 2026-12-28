using APP.Services.Authorization;
using APP.Utils;
using APP.IRepository;
using AutoMapper;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSampling;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class MaterialSamplingRepository(ApplicationDbContext context, IMapper mapper)
    : IMaterialSamplingRepository
{
    public async Task<Result<Guid>> CreateMaterialSampling(
        CreateMaterialSamplingRequest materialSamplingRequest
    )
    {
        var grn = await context
            .Grns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(gr => gr.Id == materialSamplingRequest.GrnId);

        if (grn == null)
        {
            return Error.Validation("GRN.Invalid", "Invalid GRN");
        }

        var batch = await context.MaterialBatches.Include(b => b.Material).Include(b => b.UoM).FirstOrDefaultAsync(b =>
            b.Id == materialSamplingRequest.MaterialBatchId
        );
        if (batch is null)
            return Error.NotFound("MaterialBatchId.NotFound", "MaterialBatch not found");

        var selection = await QualityAnalysisSnapshot.ForMaterialAsync(context, batch.MaterialId);
        if (selection.IsFailure) return selection.Errors;
        var request = mapper.Map<MaterialSampling>(materialSamplingRequest);
        request.ChemicalArdId = selection.Value.ChemicalArdId;
        request.MicrobialArdId = selection.Value.MicrobialArdId;
        request.MicrobialRequired = selection.Value.MicrobialRequired;

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        if (materialSamplingRequest.SampleMeasurement != null)
        {
            var sample = SampleMeasurements.Normalize(materialSamplingRequest.SampleMeasurement, batch.UoM?.Symbol);
            if (sample.IsFailure) return sample.Errors;
            if (sample.Value.Quantity > batch.TotalQuantity)
                return Error.Validation("SampleQuantity", "The sample exceeds the quantity received.");
            request.SampleQuantity = sample.Value.Quantity;
            request.SampleAsTaken = sample.Value.AsTaken;
        }
        var permission = batch.Material.Kind == DOMAIN.Entities.Materials.MaterialKind.Raw
            ? PermissionKeys.CanTakeRawMaterialSample : PermissionKeys.CanTakePackagingMaterialSample;
        if (!(await CurrentPermissionSet.Load(context, context.CurrentActorId ?? Guid.Empty)).Contains(permission))
            return Error.Forbidden("MaterialSample.Permission", "Your current permissions do not allow taking this sample.");
        await context.MaterialSamplings.AddAsync(request);
        batch.Status = BatchStatus.Sampled;
        batch.SampledQuantity += request.SampleQuantity;
        context.MaterialBatches.Update(batch);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        return request.Id;
    }

    public async Task<Result> AddIssueNumberToMaterialSample(
        Guid materialSampleId,
        string issueNumber,
        Guid userId
    )
    {
        var materialSample = await context.MaterialSamplings.FirstOrDefaultAsync(m =>
            m.Id == materialSampleId
        );

        if (materialSample == null)
            return Error.NotFound("MaterialSamplingId.NotFound", "MaterialSampling not found");

        materialSample.IssueNumber = issueNumber;
        materialSample.IssuedById = userId;
        materialSample.IssuedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>The batch's newest sample, with or without a goods receipt note (a retest of migrated stock has none).</summary>
    public async Task<Result<MaterialSamplingDto>> GetLatestMaterialSampling(Guid batchId)
    {
        var sampling = await context.MaterialSamplings.AsSplitQuery().IgnoreQueryFilters()
            .Include(m => m.IssuedBy).Include(m => m.Grn).Include(m => m.MaterialBatch)
            .Where(m => m.MaterialBatchId == batchId && m.DeletedAt == null)
            .OrderByDescending(m => m.SampleDate).ThenByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync();
        return sampling == null
            ? Error.Validation("MaterialSampling.NotFound", "Material Sampling not found")
            : Result.Success(mapper.Map<MaterialSamplingDto>(sampling));
    }

    public async Task<Result<MaterialSamplingDto>> GetMaterialSamplingByGrnAndBatch(
        Guid grnId,
        Guid batchId
    )
    {
        var materialSampling = await context
            .MaterialSamplings.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.IssuedBy)
            .Include(m => m.Grn)
            .Include(m => m.MaterialBatch)
            .Where(ps => ps.GrnId == grnId && ps.MaterialBatchId == batchId && ps.DeletedAt == null)
            // A batch retested after receipt has a newer sample; its test is the one now running.
            .OrderByDescending(ps => ps.SampleDate).ThenByDescending(ps => ps.CreatedAt)
            .FirstOrDefaultAsync();

        return materialSampling == null
            ? Error.Validation("MaterialSampling.NotFound", "Material Sampling not found")
            : Result.Success(mapper.Map<MaterialSamplingDto>(materialSampling));
    }

    // ---------------------------------------------------------------------
    // ✅ PRE-SAMPLE CHECKLIST METHODS
    // ---------------------------------------------------------------------

    public async Task<Result<Guid>> CreatePreSampleChecklist(
        CreatePreSampleChecklistRequest request
    )
    {
        var grn = await context
            .Grns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(g => g.Id == request.GrnId);
        if (grn is null)
            return Error.Validation("GRN.Invalid", "Invalid GRN");

        var batch = await context.MaterialBatches.Include(b => b.Material).Include(b => b.UoM).FirstOrDefaultAsync(b =>
            b.Id == request.MaterialBatchId
        );
        if (batch is null)
            return Error.NotFound("MaterialBatch.NotFound", "Material batch not found");

        var checklist = mapper.Map<PreSampleChecklist>(request);

        await context.PreSampleChecklists.AddAsync(checklist);
        await context.SaveChangesAsync();

        return checklist.Id;
    }

    public async Task<Result<PreSampleChecklistDto>> GetPreSampleChecklistByGrnAndBatch(
        Guid grnId,
        Guid batchId
    )
    {
        var checklist = await context
            .PreSampleChecklists.AsSplitQuery()
            .Include(x => x.Grn)
            .Include(x => x.MaterialBatch)
            .FirstOrDefaultAsync(x => x.GrnId == grnId && x.MaterialBatchId == batchId);

        if (checklist is null)
            return Error.NotFound("PreSampleChecklist.NotFound", "Pre-sample checklist not found");

        var dto = mapper.Map<PreSampleChecklistDto>(checklist);
        return Result.Success(dto);
    }
}

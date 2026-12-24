using APP.Services.Forms;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.MaterialARD;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.UniformityOfWeights;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class MaterialAnalyticalRawDataRepository(ApplicationDbContext context, IMapper mapper)
    : IMaterialAnalyticalRawDataRepository
{
    public async Task<Result<Guid>> CreateAnalyticalRawData(
        CreateMaterialAnalyticalRawDataRequest request
    )
    {
        if (!Enum.IsDefined(request.AnalysisType))
            return Error.Validation("MaterialArd.AnalysisType", "Invalid analysis type.");
        var form = await context
            .Forms.AsNoTracking().AsSplitQuery().Include(item => item.Sections)
                .ThenInclude(section => section.Fields)
                .ThenInclude(field => field.Question)
            .FirstOrDefaultAsync(item => item.Id == request.FormId);

        if (form == null)
        {
            return Error.Validation("Form.Invalid", "Form is invalid.");
        }

        var formValidation = FormValidator.ValidateForUse(form, request.AnalysisType);
        if (formValidation.IsFailure)
            return formValidation.Errors;

        var stpNumber = await context.MaterialStandardTestProcedures.AnyAsync(mstp =>
            mstp.Id == request.StpId && mstp.MaterialId == request.MaterialId
        );

        if (!stpNumber)
        {
            return Error.Validation(
                "MaterialAnalyticalRawData.StpNumberNotFound",
                "Stp number not found."
            );
        }

        if (await context.MaterialAnalyticalRawData.AnyAsync(item =>
            item.MaterialStandardTestProcedure.MaterialId == request.MaterialId &&
            item.AnalysisType == request.AnalysisType))
            return Error.Conflict("MaterialArd.Exists",
                "This material already has an ARD for the requested analysis type.");
        var specifiedMicrobialForm = await context.MaterialSpecifications.AsNoTracking()
            .Where(item => item.MaterialId == request.MaterialId && item.MicrobialFormId != null)
            .Select(item => item.MicrobialFormId).FirstOrDefaultAsync();
        var requiredForm = SpecificationTemplateSlots.RequiredArdForm(request.AnalysisType, null, specifiedMicrobialForm);
        if (requiredForm.HasValue && requiredForm != request.FormId)
            return Error.Validation("MaterialArd.MicrobialForm",
                "A microbial ARD must use the microbial template named on the material's specification.");
        if (!form.Sections.Any(section =>
            section.AnalysisType == null || section.AnalysisType == request.AnalysisType))
            return Error.Validation("MaterialArd.Worksheet",
                "The worksheet form has no sections configured for the requested analysis type.");
        var specification = await ArdSpecificationLink.ForMaterial(context, request.MaterialId);
        if (specification.IsFailure) return specification.Errors;
        var analyticalRawData = mapper.Map<MaterialAnalyticalRawData>(request);
        analyticalRawData.Id = Guid.NewGuid();
        analyticalRawData.MaterialSpecificationId = specification.Value;
        var coaItems = CommercialCoaConfiguration.Build(
            form, request.AnalysisType, request.CoaItems,
            materialArdId: analyticalRawData.Id,
            productArdId: null);
        if (coaItems.IsFailure) return coaItems.Errors;
        analyticalRawData.CoaItems = coaItems.Value;

        await context.MaterialAnalyticalRawData.AddAsync(analyticalRawData);
        await context.SaveChangesAsync();

        return analyticalRawData.Id;
    }

    public async Task<
        Result<Paginateable<IEnumerable<MaterialAnalyticalRawDataDto>>>
    > GetAnalyticalRawData(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind materialKind,
        bool? isVerified = null
    )
    {
        var query = context
            .MaterialAnalyticalRawData.AsSplitQuery()
            .Include(ad => ad.CoaItems)
            .Include(ad => ad.MaterialSpecification)
            .Include(ad => ad.MaterialStandardTestProcedure)
                .ThenInclude(ad => ad.Material)
            .Include(ad => ad.Form)
            .Where(ad => ad.MaterialStandardTestProcedure.Material.Kind == materialKind)
            .OrderBy(ad => ad.MaterialStandardTestProcedure.StpNumber)
            .ThenBy(ad => ad.MaterialSpecification.SpecificationNumber)
            .AsQueryable();

        if (isVerified.HasValue)
        {
            query = query.Where(p => p.IsVerified == isVerified.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                ad => ad.MaterialSpecification.SpecificationNumber,
                ad => ad.MaterialStandardTestProcedure.StpNumber,
                ad => ad.MaterialStandardTestProcedure.Material.Name,
                ad => ad.MaterialStandardTestProcedure.Material.Code
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            entity =>
                mapper.Map<MaterialAnalyticalRawDataDto>(
                    entity,
                    opts => opts.Items[AppConstants.ModelType] = nameof(MaterialAnalyticalRawData)
                )
        );
    }

    public async Task<Result<MaterialAnalyticalRawDataDto>> GetAnalyticalRawData(Guid id)
    {
        var analyticalRawData = await context
            .MaterialAnalyticalRawData.AsSplitQuery()
            .Include(ad => ad.CoaItems)
            .Include(ad => ad.MaterialSpecification)
            .Include(ad => ad.MaterialStandardTestProcedure)
                .ThenInclude(ad => ad.Material)
            .Include(ad => ad.Form)
            .FirstOrDefaultAsync(ad => ad.Id == id);

        return analyticalRawData is null
            ? Error.NotFound("MaterialAnalyticalRawData.NotFound", "Analytical raw data not found")
            : mapper.Map<MaterialAnalyticalRawDataDto>(
                analyticalRawData,
                opts =>
                {
                    opts.Items[AppConstants.ModelType] = nameof(MaterialAnalyticalRawData);
                }
            );
    }

    public async Task<Result<MaterialAnalyticalRawDataDto>> GetAnalyticalRawDataByMaterial(Guid id)
    {
        var analyticalRawData = await context
            .MaterialAnalyticalRawData.AsSplitQuery()
            .Include(ad => ad.CoaItems)
            .Include(ad => ad.MaterialSpecification)
            .Include(ad => ad.MaterialStandardTestProcedure)
                .ThenInclude(ad => ad.Material)
            .Include(ad => ad.Form)
            .FirstOrDefaultAsync(ad => ad.MaterialStandardTestProcedure.MaterialId == id
                && ad.AnalysisType == DOMAIN.Entities.QualityRoutines.AnalysisType.Chemical);

        if (analyticalRawData is null)
            return Error.NotFound(
                "MaterialAnalyticalRawData.NotFound",
                "No material standard test procedure for this material found."
            );

        return mapper.Map<MaterialAnalyticalRawDataDto>(
            analyticalRawData,
            opt =>
            {
                opt.Items[AppConstants.ModelType] = nameof(MaterialAnalyticalRawData);
            }
        );
    }

    public async Task<Result<MaterialAnalyticalRawDataDto>> GetAnalyticalRawDataByMaterialBatch(
        Guid id
    )
    {
        var batch = await context.MaterialBatches.FirstOrDefaultAsync(m => m.Id == id);
        if (batch is null)
            return Error.NotFound("MaterialBatch.NotFound", "Batch not found.");

        var analyticalRawData = await context
            .MaterialAnalyticalRawData.AsSplitQuery()
            .Include(ad => ad.CoaItems)
            .Include(ad => ad.MaterialSpecification)
            .Include(ad => ad.MaterialStandardTestProcedure)
                .ThenInclude(ad => ad.Material)
            .Include(ad => ad.Form)
            .FirstOrDefaultAsync(ad =>
                ad.MaterialStandardTestProcedure.MaterialId == batch.MaterialId
                && ad.AnalysisType == DOMAIN.Entities.QualityRoutines.AnalysisType.Chemical
            );

        if (analyticalRawData is null)
            return Error.NotFound(
                "MaterialAnalyticalRawData.NotFound",
                "No material ard for this material found."
            );

        return mapper.Map<MaterialAnalyticalRawDataDto>(
            analyticalRawData,
            opt =>
            {
                opt.Items[AppConstants.ModelType] = nameof(MaterialAnalyticalRawData);
            }
        );
    }

    public async Task<Result<MaterialBatchArd>> GetRelevantMaterialInfoForArd(Guid materialBatchId)
    {
        var materialBatch = await context
            .MaterialBatches.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(materialBatch => materialBatch.Grn)
            .Include(m => m.Material)
            .FirstOrDefaultAsync(m => m.Id == materialBatchId);

        if (materialBatch is null)
            return Error.NotFound("MaterialBatch.NotFound", "MaterialBatch not found.");

        var materialSampling = await context
            .MaterialSamplings.AsSplitQuery()
            .Include(m => m.CreatedBy)
            .Where(m => m.MaterialBatchId == materialBatchId)
            .OrderByDescending(m => m.SampleDate).ThenByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync();

        var samplingId = materialSampling?.ChemicalArdId.HasValue == true ? materialSampling.Id : (Guid?)null;
        var worksheet = await context.Responses.AsNoTracking()
            .Where(response => response.MaterialBatchId == materialBatchId && response.MaterialSamplingId == samplingId
                && response.RoutineTrackId == null && response.BatchManufacturingRecordId == null
                && response.ProductionActivityStepId == null)
            .OrderByDescending(response => response.ReworkSequence).ThenByDescending(response => response.CreatedAt)
            .Select(response => new { response.Id, response.FormId })
            .FirstOrDefaultAsync();

        var checkList = await context
            .Checklists.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(checklist => checklist.Supplier)
            .Include(checklist => checklist.Manufacturer)
            .FirstOrDefaultAsync(c => c.Id == materialBatch.ChecklistId);

        var materialArd = await context
            .MaterialAnalyticalRawData.AsSplitQuery()
            .Include(ad => ad.CoaItems)
            .Include(ad => ad.MaterialSpecification)
            .IgnoreQueryFilters()
            .Include(ad => ad.MaterialStandardTestProcedure)
            .Where(ad=>ad.DeletedAt==null)
            .FirstOrDefaultAsync(m =>
                m.MaterialStandardTestProcedure.MaterialId == materialBatch.MaterialId
            );

        var materialSpec = await context.MaterialSpecifications
            .IgnoreQueryFilters()
            .Where(ms=>ms.DeletedAt==null)
            .FirstOrDefaultAsync(ms => ms.MaterialId == materialBatch.MaterialId);

        var materialStp = await context.MaterialStandardTestProcedures
            .IgnoreQueryFilters()
            .Where(ms=>ms.DeletedAt==null)
            .FirstOrDefaultAsync(stp => stp.MaterialId == materialBatch.MaterialId);

        return new MaterialBatchArd
        {
            WorksheetResponseId = worksheet?.Id,
            WorksheetFormId = worksheet?.FormId,
            MaterialBatch = mapper.Map<MaterialBatchReducedDto>(materialBatch),
            ArNumber = materialSampling?.ArNumber,
            // Migrated opening stock has no receipt note or checklist; it keeps the note number it came with.
            GrnNumber = materialBatch.Grn is null ? materialBatch.MigrationGrnNumber : materialBatch.Grn.GrnNumber,
            SpecNumber = materialArd?.MaterialSpecification?.SpecificationNumber ?? materialSpec?.SpecificationNumber,
            StpNumber =
                materialArd?.MaterialStandardTestProcedure?.StpNumber ?? materialStp?.StpNumber,
            SampledDate = materialSampling?.SampleDate,
            Supplier = mapper.Map<CollectionItemDto>(checkList?.Supplier),
            Manufacturer = mapper.Map<CollectionItemDto>(checkList?.Manufacturer),
            SampledBy = mapper.Map<UserDto>(materialSampling?.CreatedBy),
            QuantitySampled = materialSampling?.SampleQuantity ?? 0,
            QuantityReceived = materialBatch.TotalQuantity,
        };
    }

    public async Task<Result> UpdateAnalyticalRawData(
        Guid id,
        CreateMaterialAnalyticalRawDataRequest request
    )
    {
        var analyticalRawData = await context.MaterialAnalyticalRawData.FirstOrDefaultAsync(ad =>
            ad.Id == id
        );

        if (analyticalRawData is null)
        {
            return Error.NotFound(
                "MaterialAnalyticalRawData.NotFound",
                "Analytical raw data not found"
            );
        }

        if (request.AnalysisType != analyticalRawData.AnalysisType)
            return Error.Conflict("MaterialArd.AnalysisType",
                "An existing ARD cannot change analysis type; create a governed revision.");
        var specifiedMicrobialForm = await context.MaterialSpecifications.AsNoTracking()
            .Where(item => item.MaterialId == request.MaterialId && item.MicrobialFormId != null)
            .Select(item => item.MicrobialFormId).FirstOrDefaultAsync();
        var requiredForm = SpecificationTemplateSlots.RequiredArdForm(request.AnalysisType, null, specifiedMicrobialForm);
        if (requiredForm.HasValue && requiredForm != request.FormId)
            return Error.Validation("MaterialArd.MicrobialForm",
                "A microbial ARD must use the microbial template named on the material's specification.");
        // The procedure may have changed, so the worksheet follows the specification of the material it now belongs to.
        var specification = await ArdSpecificationLink.ForMaterial(context, request.MaterialId);
        if (specification.IsFailure && analyticalRawData.MaterialSpecificationId.HasValue) return specification.Errors;
        mapper.Map(request, analyticalRawData);
        analyticalRawData.MaterialSpecificationId = specification.IsSuccess ? specification.Value : null;

        context.MaterialAnalyticalRawData.Update(analyticalRawData);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteAnalyticalRawData(Guid id, Guid userId)
    {
        var analyticalRawData = await context.MaterialAnalyticalRawData.FirstOrDefaultAsync(ad =>
            ad.Id == id
        );
        if (analyticalRawData is null)
        {
            return Error.NotFound(
                "MaterialAnalyticalRawData.NotFound",
                "Analytical raw data not found"
            );
        }

        analyticalRawData.DeletedAt = DateTime.UtcNow;
        analyticalRawData.LastDeletedById = userId;

        context.MaterialAnalyticalRawData.Update(analyticalRawData);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> StartTestForMaterialBatch(Guid id)
    {
        var materialBatch = await context.MaterialBatches.FirstOrDefaultAsync(b => b.Id == id);
        if (materialBatch is null)
            return Error.NotFound("MaterialBatch.NotFound", "MaterialBatch not found");

        // A retest batch stays held; the retest records that testing started.
        if (!await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, materialBatch.Id, DOMAIN.Entities.Materials.Batch.MaterialRetestStatus.Testing, null, "Testing started."))
            materialBatch.Status = BatchStatus.Testing;
        context.MaterialBatches.Update(materialBatch);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateUniformityOfWeight(CreateUniformityOfWeight request)
    {
        var entity = mapper.Map<UniformityOfWeight>(request);
        await context.UniformityOfWeights.AddAsync(entity);
        await context.SaveChangesAsync();
        return entity.Id;
    }

    public async Task<
        Result<Paginateable<IEnumerable<UniformityOfWeightDto>>>
    > GetUniformityOfWeights(int page, int pageSize, string searchQuery)
    {
        var query = context
            .UniformityOfWeights.AsSplitQuery()
            .Include(u => u.DisintegrationInstrument)
            .Include(u => u.HardnessInstrument)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery, u => u.Name);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            entity =>
                mapper.Map<UniformityOfWeightDto>(
                    entity,
                    opts => opts.Items[AppConstants.ModelType] = nameof(UniformityOfWeight)
                )
        );
    }

    public async Task<Result<UniformityOfWeightDto>> GetUniformityOfWeight(Guid id)
    {
        var entity = await context
            .UniformityOfWeights.Include(u => u.DisintegrationInstrument)
            .Include(u => u.HardnessInstrument)
            .FirstOrDefaultAsync(u => u.Id == id);

        return entity is null
            ? Error.NotFound("UniformityOfWeight.NotFound", "Entry not found")
            : mapper.Map<UniformityOfWeightDto>(
                entity,
                opts => opts.Items[AppConstants.ModelType] = nameof(UniformityOfWeight)
            );
    }

    public async Task<Result> UpdateUniformityOfWeight(Guid id, CreateUniformityOfWeight request)
    {
        var entity = await context.UniformityOfWeights.FirstOrDefaultAsync(u => u.Id == id);
        if (entity is null)
        {
            return Error.NotFound("UniformityOfWeight.NotFound", "Entry not found");
        }

        mapper.Map(request, entity);
        context.UniformityOfWeights.Update(entity);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteUniformityOfWeight(Guid id, Guid userId)
    {
        var entity = await context.UniformityOfWeights.FirstOrDefaultAsync(u => u.Id == id);
        if (entity is null)
        {
            return Error.NotFound("UniformityOfWeight.NotFound", "Entry not found");
        }

        entity.DeletedAt = DateTime.UtcNow;
        entity.LastDeletedById = userId;
        context.UniformityOfWeights.Update(entity);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> SubmitUniformityOfWeightResponse(
        CreateUniformityOfWeightResponse request
    )
    {
        var entity = mapper.Map<UniformityOfWeightResponse>(request);
        await context.UniformityOfWeightResponses.AddAsync(entity);
        await context.SaveChangesAsync();
        return entity.Id;
    }

    public async Task<
        Result<IEnumerable<UniformityOfWeightResponseDto>>
    > GetResponsesByMaterialBatchId(Guid uniformityOfWeightId, Guid materialBatchId)
    {
        var responses = await context
            .UniformityOfWeightResponses.AsSplitQuery()
            .Include(r => r.UniformityOfWeight)
            .Include(r => r.MaterialBatch)
            .Where(r =>
                r.UniformityOfWeightId == uniformityOfWeightId
                && r.MaterialBatchId == materialBatchId
            )
            .ToListAsync();

        return mapper.Map<List<UniformityOfWeightResponseDto>>(responses);
    }
}

using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Formulas;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class AnalyticalTestRequestRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IProductionActivityStepEventPublisher stepEventPublisher
) : IAnalyticalTestRequestRepository
{
    public async Task<Result<Guid>> CreateAnalyticalTestRequest(CreateAnalyticalTestRequest request)
    {
        // One request per production step. A batch that started under a procedure later corrected
        // can hold a request at this stage raised by another step; that one must not block this step.
        // A deleted request no longer counts, as the step's own lookup does not find it either.
        var existing = context.AnalyticalTestRequests.Where(a =>
            a.BatchManufacturingRecordId == request.BatchManufacturingRecordId
            && a.ProductionScheduleProductId == request.ProductionScheduleProductId);
        existing = request.ProductionActivityStepId is { } stepId
            ? existing.Where(a => a.ProductionActivityStepId == stepId)
            : existing.Where(a => a.Stage == request.Stage);
        if (await existing.AnyAsync())
            return Error.Validation("Atr", request.ProductionActivityStepId.HasValue
                ? "This step already has an analytical test request."
                : $"This atr at stage {request.Stage} already exists");

        var productId = await context.ProductionScheduleProducts
            .Where(item => item.Id == request.ProductionScheduleProductId)
            .Select(item => item.ProductId).FirstOrDefaultAsync();
        if (productId == Guid.Empty)
            return Error.NotFound("Atr.Product", "Production schedule product was not found.");
        var selection = await QualityAnalysisSnapshot.ForProductAsync(
            context, productId, request.Stage);
        if (selection.IsFailure) return selection.Errors;
        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var validation = await ValidateMeasurements(request, PermissionKeys.CanUpdateProductionStep);
        if (validation.IsFailure) return validation.Errors;
        var test = mapper.Map<AnalyticalTestRequest>(request);
        test.ChemicalArdId = selection.Value.ChemicalArdId;
        test.MicrobialArdId = selection.Value.MicrobialArdId;
        test.MicrobialRequired = selection.Value.MicrobialRequired;
        await context.AddAsync(test);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return test.Id;
    }

    public async Task<
        Result<Paginateable<IEnumerable<AnalyticalTestRequestDto>>>
    > GetAnalyticalTestRequests(
        int page,
        int pageSize,
        string searchQuery,
        AnalyticalTestStatus? status,
        Guid? batchManufacturingRecordId = null
    )
    {
        var query = context
            .AnalyticalTestRequests.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.Product).ThenInclude(p => p.BaseUoM)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.ProductPacking).ThenInclude(p => p.BasePackingUoM)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.ProductionSchedule)
            .Include(s => s.ProductionActivityStep)
            .Include(s => s.BatchManufacturingRecord)
            .Include(s => s.Assignees)
                .ThenInclude(a => a.User)
            .Include(s => s.CreatedBy)
            .Include(s => s.IssuedBy)
            // The list shows who requested, sampled, received, tested and released each request, with the time.
            .Include(s => s.SampledBy)
            .Include(s => s.AcknowledgedBy)
            .Include(s => s.TestedBy)
            .Include(s => s.ReleasedBy)
            .AsSplitQuery()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                q => q.ArNumber,
                q => q.Filled,
                q => q.SampledQuantity
            );
        }

        if (status.HasValue)
        {
            query = query.Where(s => s.Status == status.Value);
        }

        // One batch's requests, so its finished test can find the bulk test of the same batch.
        if (batchManufacturingRecordId.HasValue)
        {
            query = query.Where(s => s.BatchManufacturingRecordId == batchManufacturingRecordId.Value && !s.DeletedAt.HasValue);
        }

        var result = await PaginationHelper.GetPaginatedResultAsync(
            query.OrderByDescending(test => test.CreatedAt).ThenByDescending(test => test.Id), page, pageSize);
        var tests = await result.Data.ToListAsync();
        var assignments = await GetWorksheetAnalysts(tests);
        var dtos = tests.Select(test => MapWithAnalysts(test, assignments)).ToList();
        await AnalyticalTestRequestCoaStatus.Apply(context, tests, dtos);
        return Result.Success(new Paginateable<IEnumerable<AnalyticalTestRequestDto>>
        {
            Data = dtos,
            PageIndex = result.PageIndex,
            PageCount = result.PageCount,
            TotalRecordCount = result.TotalRecordCount,
            NumberOfPagesToShow = result.NumberOfPagesToShow,
            StartPageIndex = result.StartPageIndex,
            StopPageIndex = result.StopPageIndex
        });
    }

    private async Task<Dictionary<(Guid? Batch, Guid? Step, TestStage? Stage), List<UserDto>>> GetWorksheetAnalysts(
        IReadOnlyCollection<AnalyticalTestRequest> tests)
    {
        var steps = tests.Select(test => test.ProductionActivityStepId).Distinct().ToArray();
        if (steps.Length == 0) return [];

        var assignments = await context.FormAssignees.AsNoTracking().AsSplitQuery()
            .Where(item => item.ProductionActivityStepId.HasValue && steps.Contains(item.ProductionActivityStepId.Value)
                && item.BatchManufacturingRecordId.HasValue && item.MaterialBatchId == null
                && item.RoutineTrackId == null && !item.DeletedAt.HasValue)
            .Include(item => item.FieldAssignees).ThenInclude(item => item.Assignee)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .ToListAsync();

        return assignments.GroupBy(item => (item.BatchManufacturingRecordId, item.ProductionActivityStepId, item.Stage))
            .ToDictionary(group => group.Key, group => group.First().FieldAssignees
                .Where(field => field.Assignee is not null && !field.DeletedAt.HasValue)
                .Select(field => field.Assignee)
                .DistinctBy(user => user.Id)
                .Select(ToAnalyst)
                .ToList());
    }

    private AnalyticalTestRequestDto MapWithAnalysts(
        AnalyticalTestRequest test, Dictionary<(Guid? Batch, Guid? Step, TestStage? Stage), List<UserDto>> assignments)
    {
        var dto = mapper.Map<AnalyticalTestRequestDto>(test);
        var key = (test.BatchManufacturingRecordId, test.ProductionActivityStepId, test.Stage);
        if (assignments.TryGetValue(key, out var analysts) ||
            assignments.TryGetValue((test.BatchManufacturingRecordId, test.ProductionActivityStepId, null), out analysts))
            dto.Assignees = analysts;
        else
            dto.Assignees = test.Assignees.Where(item => item.User is not null && !item.DeletedAt.HasValue)
                .Select(item => ToAnalyst(item.User)).ToList();
        return dto;
    }

    private static UserDto ToAnalyst(User user) => new()
    {
        Id = user.Id,
        FirstName = user.FirstName,
        LastName = user.LastName
    };

    public async Task<Result<AnalyticalTestRequestDto>> GetAnalyticalTestRequest(Guid id)
    {
        var test = await context
            .AnalyticalTestRequests.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.Product).ThenInclude(p => p.BaseUoM)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.ProductPacking).ThenInclude(p => p.BasePackingUoM)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(s => s.ProductionSchedule)
            .Include(s => s.ProductionActivityStep)
            .Include(s => s.BatchManufacturingRecord)
            .Include(s => s.CreatedBy)
            .Include(s => s.SampledBy)
            .Include(s => s.ReleasedBy)
            .Include(s => s.AcknowledgedBy)
            .Include(s => s.TestedBy)
            .Include(s => s.IssuedBy)
            .Include(s => s.Assignees).ThenInclude(item => item.User)
            .FirstOrDefaultAsync(atr => atr.Id == id);
        if (test is null) return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        // Loaded on its own: the state is required, so an Include would join it and hide a request whose state row is missing.
        test.State = await context.Set<ProductState>().IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(state => state.Id == test.StateId);
        var dto = MapWithAnalysts(test, await GetWorksheetAnalysts([test]));
        dto.WorksheetFormulaDefinitions = ProductTestFormulaSelection.Read(test.FormulaSelectionsJson)
            .ToDictionary(selection => selection.Key.ToString(), selection => selection.Value.Definition);
        await AnalyticalTestRequestCoaStatus.Apply(context, [test], [dto]);
        return dto;
    }

    public async Task<Result> UpdateAnalyticalTestRequest(
        Guid id,
        CreateAnalyticalTestRequest request
    )
    {
        var test = await context.AnalyticalTestRequests.FirstOrDefaultAsync(atr => atr.Id == id);

        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var validation = await ValidateMeasurements(request, PermissionKeys.CanEditAnalyticalTestRequest);
        if (validation.IsFailure) return validation;
        mapper.Map(request, test);
        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        return Result.Success();
    }

    public async Task<Result> UpdateAnalyticalTestRequest(
        Guid id,
        UpdateAnalyticalTestRequest request,
        Guid userId
    )
    {
        if (request.Status == AnalyticalTestStatus.Sampled)
            return await RecordSample(id, request, userId);
        if (request.Status == AnalyticalTestStatus.Testing)
            return await StartAnalyticalTestRequest(id, userId);

        var test = await context.AnalyticalTestRequests.FirstOrDefaultAsync(atr => atr.Id == id);

        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        if (request.Status == AnalyticalTestStatus.Acknowledged)
        {
            test.AcknowledgedAt = DateTime.UtcNow;
            test.Status = request.Status;
            test.AcknowledgedById = userId;
            test.ArNumber = request.ArNumber;
        }
        else if (request.Status == AnalyticalTestStatus.Released)
        {
            var readiness = await QualityAnalysisReadiness.ProductStageAsync(context, test);
            if (readiness.IsFailure) return readiness.Errors;
            if (!readiness.Value)
                return Error.Conflict("Atr.QcPending",
                    "Chemical or configured Microbial analysis is not fully approved.");
            test.Status = AnalyticalTestStatus.Released;
            test.ReleasedAt = DateTime.UtcNow;
            test.ReleasedById = userId;
            var activityStep = await context.ProductionActivitySteps.FirstOrDefaultAsync(p =>
                p.Id == test.ProductionActivityStepId
            );
            if (activityStep is not null)
            {
                activityStep.Status = ProductionStatus.Completed;
                context.ProductionActivitySteps.Update(activityStep);
            }
        }

        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();

        if (request.Status == AnalyticalTestStatus.Released)
        {
            await stepEventPublisher.PublishStatusChanged(
                test.ProductionActivityStepId,
                ProductionStatus.Completed,
                userId
            );
        }

        return Result.Success();
    }

    private async Task<Result> ValidateMeasurements(CreateAnalyticalTestRequest request, string permission)
    {
        if (request.FilledMeasurement != null)
        {
            var fill = await SampleMeasurements.ForProduct(context, request.ProductionScheduleProductId, request.FilledMeasurement);
            if (fill.IsFailure) return fill.Errors;
            request.Filled = fill.Value.AsTaken;
        }
        if (request.SampleMeasurement != null)
        {
            var sample = await SampleMeasurements.ForProduct(context, request.ProductionScheduleProductId,
                request.SampleMeasurement, request.Stage == TestStage.Finished);
            if (sample.IsFailure) return sample.Errors;
            request.SampledQuantity = sample.Value.AsTaken;
        }
        var grants = await CurrentPermissionSet.Load(context, context.CurrentActorId ?? Guid.Empty);
        if (!grants.Contains(permission) || (request.SampleMeasurement != null && !grants.Contains(PermissionKeys.CanTakeSamples)))
            return Error.Forbidden("ATR.Permission", "Your current permissions do not allow this measurement.");
        return Result.Success();
    }

    private async Task<Result> RecordSample(Guid id, UpdateAnalyticalTestRequest request, Guid actor)
    {
        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        var query = transaction is null ? context.AnalyticalTestRequests.AsQueryable()
            : context.AnalyticalTestRequests.FromSqlInterpolated($"""
                SELECT * FROM "AnalyticalTestRequests" WHERE "Id" = {id} FOR UPDATE
                """);
        var test = await query.SingleOrDefaultAsync(item => item.Id == id);
        if (test == null) return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        if (test.Status != AnalyticalTestStatus.New)
            return Error.Conflict("ATR.Status", "Only a new request can be sampled.");
        if (request.NumberOfContainers <= 0)
            return Error.Validation("ATR.Containers", "Enter the number of containers sampled.");
        var asTaken = request.SampledQuantity?.Trim();
        if (request.SampleMeasurement != null)
        {
            var sample = await SampleMeasurements.ForProduct(context, test.ProductionScheduleProductId,
                request.SampleMeasurement, test.Stage == TestStage.Finished);
            if (sample.IsFailure) return sample.Errors;
            asTaken = sample.Value.AsTaken;
        }
        if (string.IsNullOrEmpty(asTaken)) return Error.Validation("ATR.Sample", "Enter the sample quantity.");
        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanTakeSamples))
            return Error.Forbidden("ATR.SamplePermission", "Your current permissions do not allow taking samples.");
        test.SampledAt = DateTime.UtcNow;
        test.SampledById = actor;
        test.NumberOfContainers = request.NumberOfContainers;
        test.Status = AnalyticalTestStatus.Sampled;
        test.SampledQuantity = asTaken;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return Result.Success();
    }

    private async Task<Result> StartAnalyticalTestRequest(Guid id, Guid userId)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync()
            : null;
        var permission = PermissionKeys.CanChangeAnalyticalTestRequestStatus;
        var denied = Error.Forbidden("ATR.StartPermission", "Your current permissions do not allow starting this test.");
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
            return denied;

        var query = transaction is null ? context.AnalyticalTestRequests.AsQueryable()
            : context.AnalyticalTestRequests.FromSqlInterpolated($"""
                SELECT * FROM "AnalyticalTestRequests" WHERE "Id" = {id} FOR UPDATE
                """);
        var test = await query.SingleOrDefaultAsync(atr => atr.Id == id);
        if (test is null)
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");

        if (test.Status is not (AnalyticalTestStatus.Assigned or AnalyticalTestStatus.Testing))
            return Error.Conflict("ATR.StartStatus", "Only an assigned product test can be started.");

        var startedAt = DateTime.UtcNow;
        string selections = null;
        if (test.Status == AnalyticalTestStatus.Assigned && test.TestedAt == null && test.FormulaSelectionsJson is null)
        {
            var captured = await ProductTestFormulaSelection.Capture(context, test, startedAt);
            if (captured.IsFailure) return captured.Errors;
            selections = captured.Value;
        }

        if (test.Status == AnalyticalTestStatus.Testing) return Result.Success();
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
            return denied;

        test.FormulaSelectionsJson ??= selections;
        test.TestedById ??= userId;
        test.TestedAt ??= startedAt;
        test.Status = AnalyticalTestStatus.Testing;
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> AssignAnalyticalTestRequest(
        Guid id,
        AssignAnalyticalTestRequest request
    )
    {
        var test = await context
            .AnalyticalTestRequests.AsSplitQuery()
            .Include(a => a.Assignees)
            .FirstOrDefaultAsync(atr => atr.Id == id);

        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        test.Assignees.Clear();
        test.Assignees.AddRange(
            request.UserIds.Select(userId => new AnalyticalTestRequestAssignee
            {
                AnalyticalTestRequestId = id,
                UserId = userId,
            })
        );

        test.Status = AnalyticalTestStatus.Assigned;
        test.AssignedAt = DateTime.UtcNow;

        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> ReassignAnalyticalTestRequest(
        Guid id,
        AssignAnalyticalTestRequest request
    )
    {
        return await AssignAnalyticalTestRequest(id, request);
    }

    public async Task<Result> RequestRetest(Guid id, Guid userId)
    {
        var test = await context.AnalyticalTestRequests.FirstOrDefaultAsync(atr => atr.Id == id);
        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        test.Status = AnalyticalTestStatus.Testing;
        test.IsRetest = true;
        test.LastUpdatedById = userId;
        test.UpdatedAt = DateTime.UtcNow;

        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> CompleteRetest(Guid id, DateTime extendedExpiryDate, Guid userId)
    {
        var test = await context.AnalyticalTestRequests.FirstOrDefaultAsync(atr => atr.Id == id);
        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        var readiness = await QualityAnalysisReadiness.ProductStageAsync(context, test);
        if (readiness.IsFailure) return readiness.Errors;
        if (!readiness.Value)
            return Error.Conflict("Atr.QcPending",
                "Chemical or configured Microbial analysis is not fully approved.");
        test.ExpiryDate = extendedExpiryDate;
        test.Status = AnalyticalTestStatus.Released;
        test.LastUpdatedById = userId;
        test.UpdatedAt = DateTime.UtcNow;

        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteAnalyticalTestRequest(Guid id, Guid userId)
    {
        var test = await context.AnalyticalTestRequests.FirstOrDefaultAsync(atr => atr.Id == id);

        if (test is null)
        {
            return Error.NotFound("ATR.NotFound", "Analytical test request not found");
        }

        test.LastDeletedById = userId;
        test.DeletedAt = DateTime.UtcNow;

        context.AnalyticalTestRequests.Update(test);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result<AnalyticalTestRequestDto>> GetAnalyticalTestRequestByActivityStep(
        Guid activityStepId
    )
    {
        var id = await context.AnalyticalTestRequests.Where(atr => atr.ProductionActivityStepId == activityStepId)
            .Select(atr => (Guid?)atr.Id).FirstOrDefaultAsync();
        // The same full request as by id: the approval page prints its request form from it.
        return id is { } found
            ? await GetAnalyticalTestRequest(found)
            : Error.NotFound("ATR.NotFound", "Analytical test request not found");
    }

    // Create QC Equipment
    public async Task<Result<Guid>> CreateQcEquipment(CreateQcEquipment request, Guid userId)
    {
        var equipment = mapper.Map<QcEquipment>(request);
        equipment.CreatedById = userId;

        await context.QcEquipments.AddAsync(equipment);
        await context.SaveChangesAsync();

        return equipment.Id;
    }

    // Get QC Equipment by ID
    public async Task<Result<QcEquipmentDto>> GetQcEquipment(Guid equipmentId)
    {
        var equipment = await context
            .QcEquipments.AsSplitQuery()
            .Include(e => e.QcEquipmentCategory)
            .FirstOrDefaultAsync(e => e.Id == equipmentId);

        return equipment is null
            ? Error.NotFound("QcEquipment.NotFound", "QC Equipment with this Id not found")
            : mapper.Map<QcEquipmentDto>(equipment);
    }

    // Get paginated QC Equipments
    public async Task<Result<Paginateable<IEnumerable<QcEquipmentDto>>>> GetQcEquipments(
        int page,
        int pageSize,
        string searchQuery
    )
    {
        var query = context
            .QcEquipments.AsSplitQuery()
            .Include(e => e.QcEquipmentCategory)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                e => e.Name,
                e => e.SerialNumber,
                e => e.Make,
                e => e.Model
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<QcEquipmentDto>
        );
    }

    // Get all QC Equipments
    public async Task<Result<List<QcEquipmentDto>>> GetQcEquipments()
    {
        return mapper.Map<List<QcEquipmentDto>>(
            await context
                .QcEquipments.AsSplitQuery()
                .Include(e => e.QcEquipmentCategory)
                .ToListAsync()
        );
    }

    // Update QC Equipment
    public async Task<Result> UpdateQcEquipment(
        CreateQcEquipment request,
        Guid equipmentId,
        Guid userId
    )
    {
        var existingEquipment = await context.QcEquipments.FirstOrDefaultAsync(e =>
            e.Id == equipmentId
        );
        if (existingEquipment is null)
        {
            return Error.NotFound("QcEquipment.NotFound", "QC Equipment with this Id not found");
        }

        mapper.Map(request, existingEquipment);
        existingEquipment.LastUpdatedById = userId;

        context.QcEquipments.Update(existingEquipment);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Delete QC Equipment (soft delete)
    public async Task<Result> DeleteQcEquipment(Guid equipmentId, Guid userId)
    {
        var equipment = await context.QcEquipments.FirstOrDefaultAsync(e => e.Id == equipmentId);
        if (equipment is null)
        {
            return Error.NotFound("QcEquipment.NotFound", "QC Equipment with this Id not found");
        }

        equipment.DeletedAt = DateTime.UtcNow;
        equipment.LastDeletedById = userId;

        context.QcEquipments.Update(equipment);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<List<QcEquipmentDto>>> GetQcEquipmentsWithCalibrationDue(
        int withinDays,
        DateTime? asOf = null
    )
    {
        if (withinDays < 0)
            return Error.Validation("QcEquipment.Days", "Within-days must be zero or greater.");

        var start = (asOf ?? DateTime.UtcNow).Date;
        var end = start.AddDays(withinDays);

        var equipment = await context
            .QcEquipments.AsSplitQuery()
            .Include(e => e.QcEquipmentCategory)
            .Where(e =>
                e.CalibrationDueDate.HasValue
                && e.CalibrationDueDate.Value.Date >= start
                && e.CalibrationDueDate.Value.Date <= end
            )
            .OrderBy(e => e.CalibrationDueDate)
            .ToListAsync();

        return mapper.Map<List<QcEquipmentDto>>(equipment);
    }
}

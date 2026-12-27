using System.Data;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Formulas;
using APP.Services.Forms;
using APP.Services.SpecificationLimits;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.Formulas;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class FormRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IFileRepository fileRepository,
    IApprovalRepository approvalRepository,
    IFormulaSubmissionService formulaSubmissionService,
    IFormulaCalculationClient calculationClient = null
) : IFormRepository
{
    public async Task<Result<Guid>> CreateForm(CreateFormRequest request)
    {
        var form = mapper.Map<Form>(request);

        var validate = FormValidator.Validate(form);

        if (validate.IsFailure)
            return validate.Errors;

        if (await ProductTestFormulaSelection.PlacementProblem(context, QuestionsOn(form.Sections)) is { } unapproved) return unapproved;

        await context.Forms.AddAsync(form);
        await context.SaveChangesAsync();

        return form.Id;
    }

    public async Task<Result<FormDto>> GetForm(Guid formId, Guid? responseId = null)
    {
        var form = await context
            .Forms.AsSplitQuery()
            .Include(f => f.Sections.OrderBy(s => s.Order))
                .ThenInclude(s => s.Fields.OrderBy(f => f.Rank))
                    .ThenInclude(f => f.Question)
                        .ThenInclude(q => q.Options)
            .Include(f => f.Sections.OrderBy(s => s.Order))
                .ThenInclude(f => f.Instrument)
                    .ThenInclude(f => f.QcEquipmentCategory)
            .FirstOrDefaultAsync(f => f.Id == formId);

        if (form == null)
            return FormErrors.NotFound(formId);

        var dto = mapper.Map<FormDto>(form);
        if (responseId.HasValue && !await context.Responses.IgnoreQueryFilters().AnyAsync(r => r.Id == responseId && r.FormId == formId))
            return Error.NotFound("Response.FormMismatch", "Response and form do not match.");
        LegacyFormulaConfigurationReader.Apply(dto,
            responseId.HasValue ? await LegacyFormulaConfigurationReader.Latest(context, [responseId.Value]) : [],
            responseId.HasValue
                ? (await ProductTestFormulaSelection.ForResponses(context, [responseId.Value])).GetValueOrDefault(responseId.Value) ?? []
                : []);
        if (responseId.HasValue) await SpecificationTestReferences.Apply(context, dto, responseId.Value);
        return dto;
    }

    public async Task<Result<Paginateable<IEnumerable<FormDto>>>> GetForms(FormFilter filter)
    {
        var query = context
            .Forms.AsSplitQuery()
            .OrderByDescending(f => f.CreatedAt)
            .Include(f => f.Sections.OrderBy(s => s.Order))
                .ThenInclude(f => f.Fields.OrderBy(fi => fi.Rank))
            .Include(f => f.Sections)
                .ThenInclude(f => f.Instrument)
                    .ThenInclude(f => f.QcEquipmentCategory)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.SearchQuery))
        {
            query = query.WhereSearch(
                filter.SearchQuery,
                f => f.Name,
                f => f.CreatedBy.FirstName,
                f => f.CreatedBy.LastName
            );
        }

        if (filter.Type.HasValue)
        {
            query = query.Where(q => q.Type == filter.Type);
        }

        return await PaginationHelper.GetPaginatedResultAsync(query, filter, mapper.Map<FormDto>);
    }

    public async Task<Result<Paginateable<IEnumerable<FormSectionDto>>>> GetFormSections(
        FormFilter filter
    )
    {
        var query = context
            .FormSections.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(f => f.Form)
            .Include(f => f.Instrument)
                .ThenInclude(i => i.QcEquipmentCategory)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.SearchQuery))
        {
            query = query.WhereSearch(
                filter.SearchQuery,
                f => f.Name,
                f => f.CreatedBy.FirstName,
                f => f.CreatedBy.LastName
            );
        }

        if (filter.MaterialId.HasValue)
        {
            query = query.Where(f => f.MaterialSpecification.MaterialId == filter.MaterialId);
        }

        if (filter.ProductId.HasValue)
        {
            query = query.Where(f => f.ProductSpecification.ProductId == filter.ProductId);
        }

        if (!string.IsNullOrEmpty(filter.MaterialSpecificationNumber))
        {
            query = query.Where(q =>
                q.MaterialSpecification.SpecificationNumber == filter.MaterialSpecificationNumber
            );
        }

        if (!string.IsNullOrEmpty(filter.ProductSpecificationNumber))
        {
            query = query.Where(q =>
                q.ProductSpecification.SpecificationNumber == filter.ProductSpecificationNumber
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            filter,
            mapper.Map<FormSectionDto>
        );
    }

    private static IEnumerable<Guid> QuestionsOn(IEnumerable<FormSection> sections) =>
        (sections ?? []).SelectMany(section => section.Fields ?? []).Select(field => field.QuestionId);

    public async Task<Result> UpdateForm(CreateFormRequest request, Guid formId, Guid userId)
    {
        var form = await context.Forms.FirstOrDefaultAsync(f => f.Id == formId);

        if (form == null)
            return FormErrors.NotFound(formId);

        // Repaired formula history references these fields; replacing them would break pinned test configurations.
        if (await context.LegacyFormulaConfigurationPins.AnyAsync(p => context.FormFields.IgnoreQueryFilters()
                .Any(f => f.Id == p.FormFieldId && f.FormSection.FormId == formId)))
            return Error.Conflict("Form.FormulaRepairHistory",
                "Tests on this form have repaired formula history, so its fields cannot be replaced. Create a new form version instead.");

        // Validate before touching the database: the deletes below are immediate.
        mapper.Map(request, form);

        var validate = FormValidator.Validate(form);

        if (validate.IsFailure)
            return Result.Failure<FormDto>(validate.Errors);

        // Only questions this edit adds: a template already waiting for a formula can still be corrected.
        var existing = await context.FormFields.AsNoTracking().Where(f => f.FormSection.FormId == formId).Select(f => f.QuestionId).ToListAsync();
        if (await ProductTestFormulaSelection.PlacementProblem(context, QuestionsOn(form.Sections).Except(existing)) is { } unapproved) return unapproved;

        await using var transaction = await context.Database.BeginTransactionAsync();

        // Lock the template's sections and fields so no answer, CoA item or specification value can be
        // attached to them between the check and the delete (FK inserts wait on these row locks).
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"FormSections\" WHERE \"FormId\" = {formId} FOR UPDATE"
        );
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"FormFields\" f JOIN \"FormSections\" s ON s.\"Id\" = f.\"FormSectionId\" WHERE s.\"FormId\" = {formId} FOR UPDATE OF f"
        );

        // Deleting fields cascades to saved answers and CoA items, and deleting sections drops their
        // specification values. Once a template holds any of that, it can only change field by field.
        if (await FormHasSavedFieldData(formId))
            return FormErrors.FieldsInUse(formId);

        // Hard delete existing relations to avoid soft-deleted "ghost" records showing up with IgnoreQueryFilters elsewhere.
        // We delete in order of dependency to avoid FK violations.
        await context.FormFields.Where(f => f.FormSection.FormId == formId).ExecuteDeleteAsync();
        await context.FormSections.Where(s => s.FormId == formId).ExecuteDeleteAsync();
        await context.FormReviewers.Where(r => r.FormId == formId).ExecuteDeleteAsync();
        await context
            .FormFieldAssignees.Where(fa => fa.FormAssignee.FormId == formId)
            .ExecuteDeleteAsync();
        await context.FormAssignees.Where(a => a.FormId == formId).ExecuteDeleteAsync();

        form.LastUpdatedById = userId;
        form.UpdatedAt = DateTime.UtcNow;
        context.Forms.Update(form);

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return Result.Success();
    }

    // Includes soft-deleted rows: they are still audit history and the database cascade removes them too.
    private async Task<bool> FormHasSavedFieldData(Guid formId)
    {
        var fieldIds = context
            .FormFields.IgnoreQueryFilters()
            .Where(f => f.FormSection.FormId == formId)
            .Select(f => f.Id);

        return await context.FormResponses.IgnoreQueryFilters().AnyAsync(r => fieldIds.Contains(r.FormFieldId))
            || await context.FormFieldRevisions.IgnoreQueryFilters().AnyAsync(r => fieldIds.Contains(r.FormFieldId))
            || await context.CommercialCoaItems.IgnoreQueryFilters().AnyAsync(i => fieldIds.Contains(i.FormFieldId))
            || await context.RoutineCoaItems.IgnoreQueryFilters().AnyAsync(i => fieldIds.Contains(i.FormFieldId))
            || await context.SpecificationCoaReportings.IgnoreQueryFilters().AnyAsync(i => fieldIds.Contains(i.FormFieldId))
            || await context.FormSectionLimitRevisions.AnyAsync(r => context.FormSections.IgnoreQueryFilters().Any(s => s.Id == r.FormSectionId && s.FormId == formId))
            || await context.SpecificationLimitRevisions.AnyAsync(r => context.FormSections.IgnoreQueryFilters().Any(s => s.Id == r.FormSectionId && s.FormId == formId))
            || await context
                .FormSections.IgnoreQueryFilters()
                .AnyAsync(s =>
                    s.FormId == formId
                    && (
                        s.Value != null
                        || s.MaterialSpecificationId != null
                        || s.ProductSpecificationId != null
                    )
                );
    }

    public async Task<Result> UpdateFormMetadata(
        Guid formId,
        UpdateFormMetadataRequest request,
        Guid userId
    )
    {
        var form = await context.Forms.FirstOrDefaultAsync(f => f.Id == formId);

        if (form == null)
            return FormErrors.NotFound(formId);

        form.Name = request.Name;
        form.Type = request.Type;
        form.LastUpdatedById = userId;
        form.UpdatedAt = DateTime.UtcNow;

        context.Forms.Update(form);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> AddFormSection(
        Guid formId,
        CreateFormSectionRequest request,
        Guid userId
    )
    {
        var form = await context.Forms.FirstOrDefaultAsync(f => f.Id == formId);
        if (form == null)
            return FormErrors.NotFound(formId);

        var section = mapper.Map<FormSection>(request);
        section.FormId = formId;
        section.CreatedById = userId;

        if (await ProductTestFormulaSelection.PlacementProblem(context, QuestionsOn([section])) is { } unapproved) return unapproved;

        await context.FormSections.AddAsync(section);
        await context.SaveChangesAsync();

        return section.Id;
    }

    public async Task<Result> UpdateFormSection(
        Guid sectionId,
        UpdateFormSectionRequest request,
        Guid userId
    )
    {
        var section = await context.FormSections.FirstOrDefaultAsync(s => s.Id == sectionId);
        if (section == null)
            return Error.NotFound("FormSection.NotFound", "Form section not found");

        mapper.Map(request, section);
        section.LastUpdatedById = userId;
        section.UpdatedAt = DateTime.UtcNow;

        context.FormSections.Update(section);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteFormSection(Guid sectionId, Guid userId)
    {
        var section = await context.FormSections.FirstOrDefaultAsync(s => s.Id == sectionId);
        if (section == null)
            return Error.NotFound("FormSection.NotFound", "Form section not found");

        section.DeletedAt = DateTime.UtcNow;
        section.LastDeletedById = userId;

        context.FormSections.Update(section);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> AddFormField(
        Guid sectionId,
        CreateFormFieldRequest request,
        Guid userId
    )
    {
        var section = await context.FormSections.FirstOrDefaultAsync(s => s.Id == sectionId);
        if (section == null)
            return Error.NotFound("FormSection.NotFound", "Form section not found");

        var field = mapper.Map<FormField>(request);
        field.FormSectionId = sectionId;
        field.CreatedById = userId;

        if (await ProductTestFormulaSelection.PlacementProblem(context, [field.QuestionId]) is { } unapproved) return unapproved;

        await context.FormFields.AddAsync(field);
        await context.SaveChangesAsync();

        return field.Id;
    }

    public async Task<Result> UpdateFormField(
        Guid fieldId,
        UpdateFormFieldRequest request,
        Guid userId
    )
    {
        var field = await context.FormFields.FirstOrDefaultAsync(f => f.Id == fieldId);
        if (field == null)
            return Error.NotFound("FormField.NotFound", "Form field not found");

        var previous = field.QuestionId;
        mapper.Map(request, field);
        if (field.QuestionId != previous && await FormSectionLimitService.Checks(context, field.FormSectionId, field.Id))
            return Error.Conflict("FormField.Limit", "An acceptance limit checks this question. Remove the question and add the new one, then set its limit.");
        if (field.QuestionId != previous && await ProductTestFormulaSelection.PlacementProblem(context, [field.QuestionId]) is { } unapproved) return unapproved;
        field.LastUpdatedById = userId;
        field.UpdatedAt = DateTime.UtcNow;

        context.FormFields.Update(field);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteFormField(Guid fieldId, Guid userId)
    {
        var field = await context.FormFields.FirstOrDefaultAsync(f => f.Id == fieldId);
        if (field == null)
            return Error.NotFound("FormField.NotFound", "Form field not found");

        field.DeletedAt = DateTime.UtcNow;
        field.LastDeletedById = userId;

        context.FormFields.Update(field);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> AddFormReviewer(
        Guid formId,
        CreateFormReviewerRequest request,
        Guid userId
    )
    {
        var form = await context.Forms.FirstOrDefaultAsync(f => f.Id == formId);
        if (form == null)
            return FormErrors.NotFound(formId);

        if (
            await context.FormReviewers.AnyAsync(r =>
                r.FormId == formId && r.UserId == request.UserId
            )
        )
            return Error.Validation("FormReviewer", "User is already a reviewer for this form");

        var reviewer = mapper.Map<FormReviewer>(request);
        reviewer.FormId = formId;

        await context.FormReviewers.AddAsync(reviewer);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteFormReviewer(Guid formId, Guid reviewerUserId, Guid userId)
    {
        var reviewer = await context.FormReviewers.FirstOrDefaultAsync(r =>
            r.FormId == formId && r.UserId == reviewerUserId
        );

        if (reviewer == null)
            return Error.NotFound("FormReviewer.NotFound", "Form reviewer not found");

        context.FormReviewers.Remove(reviewer);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteForm(Guid formId, Guid userId)
    {
        var form = await context.Forms.FirstOrDefaultAsync(f => f.Id == formId);

        if (form == null)
            return FormErrors.NotFound(formId);

        form.LastDeletedById = userId;
        form.DeletedAt = DateTime.UtcNow;
        context.Forms.Update(form);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid?>> GetResponseId(GetResponseIdRequest request)
    {
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var response = await context.Responses.Where(r =>
            r.MaterialBatchId == request.MaterialBatchId
            && r.MaterialSamplingId == sample.Value
            && r.BatchManufacturingRecordId == request.BatchManufacturingRecordId
            && r.ProductionActivityStepId == request.ProductionActivityStepId
            && r.RoutineTrackId == request.RoutineTrackId
            && (!request.FormId.HasValue || r.FormId == request.FormId)
        ).OrderByDescending(r => r.ReworkSequence).ThenByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();

        return Result.Success<Guid?>(response?.Id);
    }

    public async Task<Result<Guid?>> GetFormAssigneeId(GetResponseIdRequest request)
    {
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var formAssignee = await context.FormAssignees.FirstOrDefaultAsync(r =>
            r.MaterialBatchId == request.MaterialBatchId
            && r.MaterialSamplingId == sample.Value
            && r.BatchManufacturingRecordId == request.BatchManufacturingRecordId
            && r.ProductionActivityStepId == request.ProductionActivityStepId
            && r.RoutineTrackId == request.RoutineTrackId
            && (!request.FormId.HasValue || r.FormId == request.FormId)
        );

        return formAssignee?.Id;
    }

    public async Task<Result<Guid>> SaveFormResponseDraft(SaveResponseDraftRequest request, Guid userId)
    {
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var boundSampleId = sample.Value;
        var formField = await context
            .FormFields.AsSplitQuery()
            .Include(f => f.Question)
            .Include(f => f.FormSection)
            .FirstOrDefaultAsync(f => f.Id == request.FormFieldId);

        if (formField is null)
            return Error.Validation(
                "Response.FormField",
                $"FormField not found {request.FormFieldId}"
            );

        if (formField.FormSection.FormId != request.FormId)
            return Error.Validation(
                "Response.FormMismatch",
                "The submitted field does not belong to the response form."
            );

        var microbialAnswer = APP.Services.Forms.Microbial.MicrobialValues.Validate(formField.Question.Type, request.Value);
        if (microbialAnswer.IsFailure) return microbialAnswer.Errors;
        // The server calculates CFU results; whatever the browser sends for one is replaced below.
        if (formField.Question.Type == QuestionType.CfuCalculation) request.Value = null;
        var isFormula = formField.Question.Type == QuestionType.Formula;
        var isAttachment = formField.Question.Type is QuestionType.Signature or QuestionType.FileUpload;
        await using var draftTransaction = context.Database.IsRelational()
            && context.Database.CurrentTransaction is null ? await context.Database.BeginTransactionAsync() : null;
        // Serialise writes to the draft so revision pinning and field saves see the same answers.
        if (isFormula && context.Database.IsRelational())
            await LegacyFormulaConfigurationReader.LockQuestion(context, formField.QuestionId, shared: true);
        if (request.ResponseId is Guid responseId && context.Database.IsRelational())
        {
            var lockKey = $"form-response-draft:{responseId}";
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))");
        }

        var response = await context
            .Responses.Include(r => r.FormResponses)
            .FirstOrDefaultAsync(r => r.Id == request.ResponseId);

        if (response is not null)
        {
            var correctionWriter = await APP.Services.Forms.TestCorrectionGuard.Writer(context, response, userId);
            if (correctionWriter.IsFailure) return correctionWriter.Errors;
        }

        if (response is null && request.ResponseId.HasValue)
            return Error.Validation("Response", $"ResponseId {request.ResponseId} is invalid");

        if (response is not null &&
            (response.FormId != request.FormId
             || response.MaterialBatchId != request.MaterialBatchId
             || response.MaterialSamplingId != boundSampleId
             || response.BatchManufacturingRecordId != request.BatchManufacturingRecordId
             || response.ProductionActivityStepId != request.ProductionActivityStepId
             || response.RoutineTrackId != request.RoutineTrackId))
            return Error.Conflict(
                "Response.ContextMismatch",
                "The response does not belong to the requested form, batch, and production step."
            );

        if (request.RoutineTrackId.HasValue &&
            await context.RoutineTracks.AnyAsync(item => item.Id == request.RoutineTrackId &&
                item.WorksheetFinalizedAt.HasValue))
            return Error.Conflict("Response.RoutineFinalized", "Finalized routine worksheet is immutable.");
        if (response is not null &&
            (response.CheckedAt.HasValue || response.Approved || response.Rejected ||
             await APP.Services.Forms.TestCorrectionGuard.IsReturned(context, response.Id) ||
             response.FormRevisionId.HasValue &&
             await context.ResponseFormulaSubmissionSets.AnyAsync(item =>
                 item.ResponseId == response.Id)))
            return Error.Conflict(
                "Response.Finalized",
                "A finalized or reviewed response is immutable. Start an audited revision."
            );

        if (response is null)
        {
            if (request.BatchManufacturingRecordId.HasValue)
            {
                var existingBmrResponse = await context.Responses.FirstOrDefaultAsync(r =>
                    r.BatchManufacturingRecordId == request.BatchManufacturingRecordId.Value
                    && r.FormId == request.FormId
                    && r.ProductionActivityStepId == request.ProductionActivityStepId
                );

                if (existingBmrResponse != null)
                {
                    return Error.Validation(
                        "Response",
                        $"Response for this bmr and form has already been saved."
                            + $" Pass the responseId {existingBmrResponse.Id} to update the draft"
                    );
                }
            }

            if (request.MaterialBatchId.HasValue)
            {
                var existingMaterialBatchResponse = await context.Responses.FirstOrDefaultAsync(r =>
                    r.MaterialBatchId == request.MaterialBatchId.Value && r.FormId == request.FormId
                    && r.MaterialSamplingId == boundSampleId
                );

                if (existingMaterialBatchResponse != null)
                {
                    return Error.Validation(
                        "Response",
                        "Response for this material batch and form has already been saved."
                            + $" Pass the responseId {existingMaterialBatchResponse.Id} to update the draft"
                    );
                }
            }
            if (request.RoutineTrackId.HasValue)
            {
                var track = await context.RoutineTracks.FirstOrDefaultAsync(item =>
                    item.Id == request.RoutineTrackId && item.FormId == request.FormId);
                if (track is null) return Error.Validation("Response.RoutineTrack", "Routine track and form do not match.");
                if (await context.Responses.AnyAsync(item => item.RoutineTrackId == request.RoutineTrackId))
                    return Error.Conflict("Response.RoutineTrack", "A worksheet already exists for this routine track.");
            }
            // Create a new draft if not yet started
            response = new Response
            {
                FormId = request.FormId,
                MaterialBatchId = request.MaterialBatchId,
                MaterialSamplingId = boundSampleId,
                BatchManufacturingRecordId = request.BatchManufacturingRecordId,
                ProductionActivityStepId = request.ProductionActivityStepId,
                RoutineTrackId = request.RoutineTrackId,
                CreatedById = userId,
                FormResponses = [],
            };
        }

        // 🧩 VALIDATION: Check if user is allowed in this specific context
        var fieldAssignee = await context.FormFieldAssignees.FirstOrDefaultAsync(a =>
            a.FormFieldId == formField.Id
            && a.FormAssignee.MaterialBatchId == request.MaterialBatchId
            && a.FormAssignee.MaterialSamplingId == boundSampleId
            && a.FormAssignee.BatchManufacturingRecordId == request.BatchManufacturingRecordId
            && a.FormAssignee.ProductionActivityStepId == request.ProductionActivityStepId
            && a.FormAssignee.RoutineTrackId == request.RoutineTrackId
        );

        if (request.RoutineTrackId.HasValue && fieldAssignee is null)
            return Error.Validation("Response.RoutineAssignment",
                "Routine worksheet field has not been assigned.");
        if (fieldAssignee != null && fieldAssignee.AssigneeId != userId)
            return Error.Validation(
                "Response.Unauthorized",
                "You are not assigned to this field in this context."
            );

        var isNewDraft = !request.ResponseId.HasValue;
        var revisionId = isNewDraft
            ? await FormRevisionSelection.EffectiveIdAsync(context, request.FormId)
            : response.FormRevisionId;
        var unpinnedGovernedDraft = !revisionId.HasValue &&
            await FormRevisionSelection.RequiresApprovedRevisionAsync(context, request.FormId);
        if (unpinnedGovernedDraft)
        {
            if (!isNewDraft)
                revisionId = await FormRevisionSelection.EffectiveIdAsync(context, request.FormId);
            if (isFormula && !revisionId.HasValue)
                return FormulaResponseRuntimeErrors.ConfigurationUnavailable;
        }

        if (isFormula && !revisionId.HasValue && request.MaterialBatchId == null && request.RoutineTrackId == null)
        {
            var initial = await ProductTestFormulaSelection.ForWorksheet(context,
                request.BatchManufacturingRecordId, request.ProductionActivityStepId);
            if (initial.TryGetValue(formField.Id, out var selection)
                && (selection.RevisionId.HasValue || !string.IsNullOrEmpty(request.FormulaConfigurationHash))
                && selection.Hash != request.FormulaConfigurationHash
                && !await context.LegacyFormulaConfigurationPins.AnyAsync(pin =>
                    pin.ResponseId == response.Id && pin.FormFieldId == formField.Id))
                return Error.Conflict("Response.FormulaChanged", "Reload the test before saving readings for its approved formula.");
        }

        // Existing repair pins recalculate from the saved readings under the explicit repaired definition.

        var formFieldRevisionId = await FormRevisionSelection.FieldIdAsync(context, revisionId, formField.Id);
        if (revisionId.HasValue && !formFieldRevisionId.HasValue)
            return Error.Conflict(
                "Response.FormRevisionMismatch",
                "The field is not part of the approved form revision.");

        Dictionary<Guid, Guid> fieldRevisions = null;
        if (!response.FormRevisionId.HasValue && revisionId.HasValue && response.FormResponses.Count > 0)
        {
            var savedFieldIds = response.FormResponses.Select(answer => answer.FormFieldId).Distinct().ToList();
            fieldRevisions = await context.FormFieldRevisions.AsNoTracking()
                .Where(field => field.FormRevisionId == revisionId && savedFieldIds.Contains(field.FormFieldId))
                .ToDictionaryAsync(field => field.FormFieldId, field => field.Id);
            if (fieldRevisions.Count != savedFieldIds.Count)
                return Error.Conflict("Response.FormRevisionMismatch",
                    "The approved form revision does not include every field already saved in this draft.");
        }

        if (unpinnedGovernedDraft && !await CanSaveGovernedDraftAsync(userId))
            return DraftPermissionDenied;

        // Pin the earlier answers together with the draft when approval becomes available.
        if (fieldRevisions is not null)
            foreach (var answer in response.FormResponses)
                answer.FormFieldRevisionId = fieldRevisions[answer.FormFieldId];
        response.FormRevisionId = revisionId;
        if (isNewDraft)
            await context.Responses.AddAsync(response);

        // Handle file-based questions
        if (isAttachment)
        {
            var upload = await APP.Services.Forms.FormDraftAttachments.Save(
                response, formField, formFieldRevisionId, request.Value, userId, fileRepository, context);
            if (upload.IsFailure) return upload.Errors;
        }
        else
        {
            // Update or insert text-based responses
            // Write to the newest answer for the field: recalculation, submission and the worksheet all read that one.
            // Older duplicates (there is no unique index) must not swallow the readings.
            var existingFormResponse = response.FormResponses
                .Where(fr => fr.FormFieldId == formField.Id && !fr.DeletedAt.HasValue)
                .OrderByDescending(fr => fr.CreatedAt)
                .FirstOrDefault();
            if (existingFormResponse != null)
            {
                existingFormResponse.Value = request.Value;
                existingFormResponse.FormFieldRevisionId ??= formFieldRevisionId;
                context.FormResponses.Update(existingFormResponse);
            }
            else
            {
                response.FormResponses.Add(
                    new FormResponse
                    {
                        FormFieldId = formField.Id,
                        FormFieldRevisionId = formFieldRevisionId,
                        Value = request.Value
                    }
                );
            }
        }

        if (request.MaterialSpecificationId.HasValue)
        {
            var materialSpecification = await context.MaterialSpecifications.FirstOrDefaultAsync(
                s => s.Id == request.MaterialSpecificationId
            );
            if (materialSpecification is null)
                return Error.NotFound(
                    "MaterialSpecification.NotFound",
                    "Material specification not found"
                );

            materialSpecification.ResponseId = response.Id;
            context.MaterialSpecifications.Update(materialSpecification);
        }

        if (request.ProductSpecificationId.HasValue)
        {
            var productSpecification = await context.ProductSpecifications.FirstOrDefaultAsync(s =>
                s.Id == request.ProductSpecificationId
            );
            if (productSpecification is null)
                return Error.NotFound(
                    "ProductSpecification.NotFound",
                    "Product specification not found"
                );

            productSpecification.ResponseId = response.Id;
            context.ProductSpecifications.Update(productSpecification);
        }

        if (unpinnedGovernedDraft && isAttachment && !await CanSaveGovernedDraftAsync(userId))
            return DraftPermissionDenied;

        if (APP.Services.Forms.Microbial.MicrobialCalculation.Feeds(formField.Question.Type))
            await APP.Services.Forms.Microbial.MicrobialCalculation.Apply(context, response, formField.FormSectionId, response.FormRevisionId);

        await context.SaveChangesAsync();
        if (draftTransaction is not null) await draftTransaction.CommitAsync();
        return Result.Success(response.Id);
    }

    private static Error DraftPermissionDenied =>
        Error.Forbidden("Response.DraftPermission", "Your current permissions do not allow saving this draft.");

    private async Task<bool> CanSaveGovernedDraftAsync(Guid actorId)
    {
        // Keep the same grants as the shared draft action when deferring or attaching approval.
        var grants = await CurrentPermissionSet.Load(context, actorId);
        return grants.Overlaps([
            PermissionKeys.CanCreatePackagingMaterialSpecification,
            PermissionKeys.CanCreateProductSpecification,
            PermissionKeys.CanCreateRawMaterialSpecification,
            PermissionKeys.CanEditPackagingMaterialSpecification,
            PermissionKeys.CanEditProductSpecification,
            PermissionKeys.CanEditRawMaterialSpecification,
            PermissionKeys.CanExecuteFormulaResponse,
            PermissionKeys.CanPerformRoutineTest,
            PermissionKeys.CanStartPackagingMaterialTest,
            PermissionKeys.CanStartProductTest,
            PermissionKeys.CanStartRawMaterialTest
        ]);
    }

    public async Task<Result> SubmitFormResponseFinal(Guid responseId, Guid userId)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;
        var response = await context
            .Responses.Include(r => r.FormResponses)
            .FirstOrDefaultAsync(r => r.Id == responseId);

        if (response == null)
            return Error.NotFound("Response.NotFound", "Response not found");
        if (response.CheckedAt.HasValue || response.Approved || response.Rejected || await APP.Services.Forms.TestCorrectionGuard.IsReturned(context, response.Id))
            return Error.Conflict("Response.Finalized", "Previous test records cannot be resubmitted for rework.");
        var correctionWriter = await APP.Services.Forms.TestCorrectionGuard.Writer(context, response, userId);
        if (correctionWriter.IsFailure) return correctionWriter;
        await APP.Services.Forms.TestCorrectionGuard.Lock(context, response.MaterialBatchId, response.BatchManufacturingRecordId, response.ProductionActivityStepId);
        var reworkTask = await context.ResponseReworkTasks
            .SingleOrDefaultAsync(item => item.NewResponseId == response.Id);

        var hasForeignFields = await context.FormResponses.AnyAsync(item =>
            item.ResponseId == response.Id
            && item.FormField.FormSection.FormId != response.FormId
        );
        if (hasForeignFields)
            return Error.Conflict(
                "Response.FormMismatch",
                "The response contains fields from another form and must be reconciled before submission."
            );

        if (await LegacyFormulaConfigurationReader.Pending(context, response))
            return Error.Conflict("FormulaRepair.RecalculationRequired", "Recalculate repaired formula fields from their saved readings before submitting.");
        // Reject missing or incomplete saved drafts before formula execution or workflow writes.
        var missingFields = await FormRevisionSelection.MissingRequiredFieldsAsync(
            context, response, requireAllFields: response.MaterialBatchId.HasValue
                || response.BatchManufacturingRecordId.HasValue || response.RoutineTrackId.HasValue);

        if (missingFields.Count != 0)
        {
            var missingList = string.Join(", ", missingFields);
            return Error.Validation(
                "Response.MissingFields",
                $"Complete and save all worksheet answers before submitting. Missing or incomplete fields: {missingList}"
            );
        }

        correctionWriter = await APP.Services.Forms.TestCorrectionGuard.Writer(context, response, userId);
        if (correctionWriter.IsFailure) return correctionWriter;
        var formulaSubmission = await formulaSubmissionService.FinalizeAsync(
            response.Id, userId);
        if (formulaSubmission.IsFailure)
            return formulaSubmission.Errors;
        // Repaired fields have no governed execution; their recalculated results become final with this submission.
        await LegacyFormulaConfigurationReader.Finalize(context, response, userId);

        // Perform final entity updates
        if (response.BatchManufacturingRecordId.HasValue || response.MaterialBatchId.HasValue)
        {
            if (response.MaterialBatchId.HasValue)
            {
                var batch = await context.MaterialBatches.FirstOrDefaultAsync(b =>
                    b.Id == response.MaterialBatchId
                );
                if (batch != null && reworkTask is null
                    && !await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, batch.Id, MaterialRetestStatus.TestTaken, userId, "Results submitted."))
                {
                    batch.Status = BatchStatus.TestTaken;
                    context.MaterialBatches.Update(batch);
                }
            }
            else if (response.BatchManufacturingRecordId.HasValue)
            {
                var bmr = await context.BatchManufacturingRecords.FirstOrDefaultAsync(b =>
                    b.Id == response.BatchManufacturingRecordId
                );
                if (bmr != null && reworkTask is null)
                {
                    bmr.Status = BatchManufacturingStatus.TestTaken;
                    context.BatchManufacturingRecords.Update(bmr);
                }
            }
        }

        if (response.ProductionActivityStepId.HasValue)
        {
            var step = await context.ProductionActivitySteps.FirstOrDefaultAsync(s =>
                s.Id == response.ProductionActivityStepId
            );
            if (step == null)
                return Error.NotFound(
                    "ProductionActivityStep",
                    $"Not found {response.ProductionActivityStepId}"
                );

            var atr = await context.AnalyticalTestRequests.FirstOrDefaultAsync(a =>
                a.ProductionActivityStepId == response.ProductionActivityStepId
                && a.BatchManufacturingRecordId == response.BatchManufacturingRecordId
            );
            if (atr == null)
                return Error.NotFound("ATR", $"ATR not found {response.ProductionActivityStepId}");

            atr.Status = AnalyticalTestStatus.TestTaken;
            if (await context.TestCorrectionReturns.AnyAsync(h => h.CorrectionResponseId == response.Id))
            {
                atr.TestedAt = DateTime.UtcNow;
                atr.TestedById = userId;
            }
            context.AnalyticalTestRequests.Update(atr);
        }

        // Optional: Handle linking with Material/Product Specifications
        var materialSpec = await context.MaterialSpecifications.FirstOrDefaultAsync(s =>
            s.ResponseId == response.Id
        );
        if (materialSpec != null)
        {
            materialSpec.ResponseId = response.Id;
            context.MaterialSpecifications.Update(materialSpec);
        }

        var productSpec = await context.ProductSpecifications.FirstOrDefaultAsync(s =>
            s.ResponseId == response.Id
        );
        if (productSpec != null)
        {
            productSpec.ResponseId = response.Id;
            context.ProductSpecifications.Update(productSpec);
        }

        if (response.RoutineTrackId.HasValue)
        {
            var track = await context.RoutineTracks.FirstAsync(item =>
                item.Id == response.RoutineTrackId);
            if (track.WorksheetFinalizedAt.HasValue)
                return Error.Conflict("Response.RoutineFinalized", "Routine worksheet already finalized.");
            track.FormRevisionId = response.FormRevisionId;
            track.WorksheetFinalizedAt = DateTime.UtcNow;
            track.WorksheetFinalizedById = userId;
        }
        correctionWriter = await APP.Services.Forms.TestCorrectionGuard.Writer(context, response, userId);
        if (correctionWriter.IsFailure) return correctionWriter;
        await context.SaveChangesAsync();
        if (reworkTask is not null)
        {
            reworkTask.Status = ResponseReworkStatus.AwaitingQa;
            correctionWriter = await APP.Services.Forms.TestCorrectionGuard.Writer(context, response, userId);
            if (correctionWriter.IsFailure) return correctionWriter;
            await context.SaveChangesAsync();
        }
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success("Form successfully submitted and finalized.");
    }

    public async Task<Result> SubmitFormResponse(CreateResponseRequest request, Guid userId)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var boundSampleId = sample.Value;
        var requestedFieldIds = request.FormResponses
            .Select(item => item.FormFieldId)
            .Distinct()
            .ToList();
        var requestedFields = await context.FormFields
            .Where(item => requestedFieldIds.Contains(item.Id))
            .Select(item => new { item.Id, item.FormSection.FormId })
            .ToListAsync();
        if (requestedFields.Count != requestedFieldIds.Count)
            return Error.Validation(
                "Response.FormField",
                "One or more submitted form fields do not exist."
            );
        if (requestedFields.Any(item => item.FormId != request.FormId))
            return Error.Validation(
                "Response.FormMismatch",
                "Every submitted field must belong to the response form."
            );

        var revisionSelection = await FormRevisionSelection.ForNewResponseAsync(
            context, request.FormId);
        if (revisionSelection.IsFailure) return revisionSelection.Errors;
        var effectiveFormRevisionId = revisionSelection.Value;
        if ((request.MaterialBatchId.HasValue || request.BatchManufacturingRecordId.HasValue)
            && await context.Responses.AnyAsync(item => item.FormId == request.FormId
                && item.MaterialBatchId == request.MaterialBatchId
                && item.MaterialSamplingId == boundSampleId
                && item.BatchManufacturingRecordId == request.BatchManufacturingRecordId
                && item.ProductionActivityStepId == request.ProductionActivityStepId))
            return Error.Conflict("Response.Existing",
                "A test Response already exists for this form and batch. Use its draft ID or an approved rework task.");
        if (request.RoutineTrackId.HasValue)
        {
            var track = await context.RoutineTracks.FirstOrDefaultAsync(item =>
                item.Id == request.RoutineTrackId && item.FormId == request.FormId);
            if (track is null) return Error.Validation("Response.RoutineTrack", "Routine track and form do not match.");
            if (await context.Responses.AnyAsync(item => item.RoutineTrackId == request.RoutineTrackId))
                return Error.Conflict("Response.RoutineTrack", "A worksheet already exists for this routine track.");
        }
        var newResponse = new Response
        {
            FormId = request.FormId,
            MaterialBatchId = request.MaterialBatchId,
            MaterialSamplingId = boundSampleId,
            BatchManufacturingRecordId = request.BatchManufacturingRecordId,
            ProductionActivityStepId = request.ProductionActivityStepId,
            RoutineTrackId = request.RoutineTrackId,
            FormRevisionId = effectiveFormRevisionId,
            FormResponses = [],
            CreatedById = userId,
        };

        // The legacy direct-submit endpoint must enforce the same completeness rule before uploads or writes.
        newResponse.FormResponses = request.FormResponses.Select(item => new FormResponse
        {
            FormFieldId = item.FormFieldId, Value = item.Value
        }).ToList();
        var missingFields = await FormRevisionSelection.MissingRequiredFieldsAsync(context, newResponse,
            requireAllFields: newResponse.MaterialBatchId.HasValue
                || newResponse.BatchManufacturingRecordId.HasValue || newResponse.RoutineTrackId.HasValue);
        if (missingFields.Count != 0)
            return Error.Validation("Response.MissingFields",
                $"Complete all worksheet answers before submitting. Missing or incomplete fields: {string.Join(", ", missingFields)}");
        newResponse.FormResponses.Clear();

        foreach (var response in request.FormResponses)
        {
            var formField = await context
                .FormFields.AsSplitQuery()
                .Include(f => f.Question)
                .Include(f => f.FormSection)
                .FirstOrDefaultAsync(field => field.Id == response.FormFieldId);

            if (formField == null)
            {
                return Error.Validation(
                    "Response.FormField",
                    $"FormField not found {response.FormFieldId}"
                );
            }

            if (formField.FormSection.FormId != request.FormId)
                return Error.Validation(
                    "Response.FormMismatch",
                    "The submitted field does not belong to the response form."
                );

            var formFieldRevisionId = await FormRevisionSelection.FieldIdAsync(
                context, newResponse.FormRevisionId, formField.Id);
            if (newResponse.FormRevisionId.HasValue && !formFieldRevisionId.HasValue)
                return Error.Conflict(
                    "Response.FormRevisionMismatch",
                    "The field is not part of the approved form revision.");

            // 🧩 VALIDATION: Check if user is allowed in this specific context
            var fieldAssignee = await context.FormFieldAssignees.FirstOrDefaultAsync(a =>
                a.FormFieldId == formField.Id
                && a.FormAssignee.MaterialBatchId == request.MaterialBatchId
                && a.FormAssignee.MaterialSamplingId == boundSampleId
                && a.FormAssignee.BatchManufacturingRecordId == request.BatchManufacturingRecordId
                && a.FormAssignee.ProductionActivityStepId == request.ProductionActivityStepId
                && a.FormAssignee.RoutineTrackId == request.RoutineTrackId
            );

            if (request.RoutineTrackId.HasValue && fieldAssignee is null)
                return Error.Validation("Response.RoutineAssignment",
                    "Routine worksheet field has not been assigned.");
            if (fieldAssignee != null && fieldAssignee.AssigneeId != userId)
                return Error.Validation(
                    "Response.Unauthorized",
                    "You are not assigned to this field in this context."
                );

            var type = formField.Question.Type;

            if (type is QuestionType.Signature or QuestionType.FileUpload)
            {
                var values = response.Value.Split("|");
                var formResponse = new FormResponse
                {
                    Id = Guid.NewGuid(),
                    FormFieldId = formField.Id,
                    FormFieldRevisionId = formFieldRevisionId,
                    Value = "form response attachment.",
                };
                newResponse.FormResponses.Add(formResponse);
                foreach (var value in values)
                {
                    var reference = Guid.NewGuid().ToString();
                    await fileRepository.SaveBlobItem(
                        nameof(FormResponse),
                        formResponse.Id,
                        reference,
                        value.ConvertFromBase64(),
                        userId
                    );
                }
            }
            else
            {
                var mappedResponse = mapper.Map<FormResponse>(response);
                mappedResponse.FormFieldRevisionId = formFieldRevisionId;
                newResponse.FormResponses.Add(mappedResponse);
            }
        }

        await context.Responses.AddAsync(newResponse);
        await context.SaveChangesAsync();

        var formulaSubmission = await formulaSubmissionService.FinalizeAsync(
            newResponse.Id, userId);
        if (formulaSubmission.IsFailure)
            return formulaSubmission.Errors;

        if (request.BatchManufacturingRecordId.HasValue || request.MaterialBatchId.HasValue)
        {
            if (request.MaterialBatchId.HasValue)
            {
                var batch = await context.MaterialBatches.FirstOrDefaultAsync(b =>
                    b.Id == request.MaterialBatchId
                );
                if (!await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, batch.Id, MaterialRetestStatus.TestTaken, userId, "Results submitted."))
                    batch.Status = BatchStatus.TestTaken;
                context.MaterialBatches.Update(batch);
            }
            else if (request.BatchManufacturingRecordId.HasValue)
            {
                var bmr = await context.BatchManufacturingRecords.FirstOrDefaultAsync(b =>
                    b.Id == request.BatchManufacturingRecordId
                );
                bmr.Status = BatchManufacturingStatus.TestTaken;
                context.BatchManufacturingRecords.Update(bmr);
            }
        }

        if (request.ProductionActivityStepId.HasValue)
        {
            var step = await context.ProductionActivitySteps.FirstOrDefaultAsync(s =>
                s.Id == request.ProductionActivityStepId
            );
            if (step is null)
                return Error.NotFound(
                    "ProductionActivityStep",
                    $"ProductionActivityStep not found {request.ProductionActivityStepId}"
                );

            var atr = await context.AnalyticalTestRequests.FirstOrDefaultAsync(a =>
                a.ProductionActivityStepId == request.ProductionActivityStepId
                && a.BatchManufacturingRecordId == request.BatchManufacturingRecordId
            );
            if (atr is null)
                return Error.NotFound("ATR", $"ATR not found {request.ProductionActivityStepId}");

            atr.Status = AnalyticalTestStatus.TestTaken;
            context.AnalyticalTestRequests.Update(atr);
        }

        if (request.MaterialSpecificationId.HasValue)
        {
            var materialSpecification = await context.MaterialSpecifications.FirstOrDefaultAsync(
                s => s.Id == request.MaterialSpecificationId
            );
            if (materialSpecification is null)
                return Error.NotFound(
                    "MaterialSpecification.NotFound",
                    "Material specification not found"
                );

            materialSpecification.ResponseId = newResponse.Id;
            context.MaterialSpecifications.Update(materialSpecification);
        }

        if (request.ProductSpecificationId.HasValue)
        {
            var productSpecification = await context.ProductSpecifications.FirstOrDefaultAsync(s =>
                s.Id == request.ProductSpecificationId
            );
            if (productSpecification is null)
                return Error.NotFound(
                    "ProductSpecification.NotFound",
                    "Product specification not found"
                );

            productSpecification.ResponseId = newResponse.Id;
            context.ProductSpecifications.Update(productSpecification);
        }

        if (request.RoutineTrackId.HasValue)
        {
            var track = await context.RoutineTracks.FirstAsync(item =>
                item.Id == request.RoutineTrackId);
            track.FormRevisionId = newResponse.FormRevisionId;
            track.WorksheetFinalizedAt = DateTime.UtcNow;
            track.WorksheetFinalizedById = userId;
        }
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> SubmitFormSectionValue(
        List<SubmitFormSectionValue> requests,
        Guid? materialSpecificationId,
        Guid? productSpecificationId
    )
    {
        var formSections = await context
            .FormSections.Where(s => requests.Select(r => r.FormSectionId).Contains(s.Id))
            .ToDictionaryAsync(k => k.Id, v => v);

        foreach (var request in requests)
        {
            if (!formSections.TryGetValue(request.FormSectionId, out var formSection))
                continue;
            formSection.Value = request.Value;
            formSection.MaterialSpecificationId = materialSpecificationId;
            formSection.ProductSpecificationId = productSpecificationId;
        }

        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateFormSectionValue(
        List<SubmitFormSectionValue> requests,
        Guid? materialSpecificationId = null,
        Guid? productSpecificationId = null
    )
    {
        var sectionIds = requests.Select(r => r.FormSectionId).ToList();

        var query = await context.FormSections.Where(s => sectionIds.Contains(s.Id)).ToListAsync();

        if (materialSpecificationId.HasValue)
        {
            query = query.Where(s => s.MaterialSpecificationId == materialSpecificationId).ToList();
        }
        else if (productSpecificationId.HasValue)
        {
            query = query.Where(s => s.ProductSpecificationId == productSpecificationId).ToList();
        }

        var formSections = query.Select(k => k).ToDictionary(k => k.Id, v => v);

        foreach (var request in requests)
        {
            if (formSections.TryGetValue(request.FormSectionId, out var formSection))
            {
                formSection.Value = request.Value;
            }
        }

        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> SaveFormAssigneeDraft(
        SaveFormAssigneeDraftRequest request,
        Guid userId
    )
    {
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var boundSampleId = sample.Value;
        var formAssignee = await context
            .FormAssignees.Include(r => r.FieldAssignees)
            .FirstOrDefaultAsync(r => r.Id == request.FormAssigneeId);

        if (formAssignee is not null && (formAssignee.FormId != request.FormId ||
            formAssignee.RoutineTrackId != request.RoutineTrackId))
            return Error.Conflict("FormAssignee.Context", "Assignment context cannot be changed.");
        if (request.RoutineTrackId.HasValue && !await context.RoutineTracks.AnyAsync(item =>
            item.Id == request.RoutineTrackId && item.FormId == request.FormId))
            return Error.Validation("FormAssignee.RoutineTrack", "Routine track and form do not match.");
        if (formAssignee is null)
        {
            // Create a new draft if not yet started
            formAssignee = new FormAssignee
            {
                FormId = request.FormId,
                MaterialBatchId = request.MaterialBatchId,
                MaterialSamplingId = boundSampleId,
                BatchManufacturingRecordId = request.BatchManufacturingRecordId,
                ProductionActivityStepId = request.ProductionActivityStepId,
                RoutineTrackId = request.RoutineTrackId,
                CreatedById = userId,
                Stage = request.Stage,
                FieldAssignees = [],
            };
            await context.FormAssignees.AddAsync(formAssignee);
        }

        var formField = await context
            .FormFields.AsSplitQuery()
            .Include(f => f.Question)
            .FirstOrDefaultAsync(f => f.Id == request.FormFieldId);

        if (formField is null)
            return Error.Validation(
                "Response.FormField",
                $"FormField not found {request.FormFieldId}"
            );

        // Update or insert text-based responses
        var existingFieldAssignees = formAssignee.FieldAssignees.FirstOrDefault(fr =>
            fr.FormFieldId == formField.Id
        );

        if (existingFieldAssignees != null)
        {
            if (existingFieldAssignees.AssigneeId != request.AssigneeId)
            {
                // Check if a response exists for this field
                var hasResponse = await context.FormResponses.AnyAsync(fr =>
                    fr.FormFieldId == formField.Id
                    && fr.Response.FormId == formAssignee.FormId
                    && fr.Response.MaterialBatchId == formAssignee.MaterialBatchId
                    && fr.Response.MaterialSamplingId == boundSampleId
                    && fr.Response.BatchManufacturingRecordId
                        == formAssignee.BatchManufacturingRecordId
                    && fr.Response.ProductionActivityStepId == formAssignee.ProductionActivityStepId
                    && fr.Response.RoutineTrackId == formAssignee.RoutineTrackId
                );

                if (hasResponse)
                {
                    return Error.Validation(
                        "FormAssignee.HasResponses",
                        "Cannot reassign user because they have already submitted a response for this field."
                    );
                }
            }
            existingFieldAssignees.AssigneeId = request.AssigneeId;
            context.FormFieldAssignees.Update(existingFieldAssignees);
        }
        else
        {
            formAssignee.FieldAssignees.Add(
                new FormFieldAssignee
                {
                    FormFieldId = formField.Id,
                    AssigneeId = request.AssigneeId,
                }
            );
        }

        await context.SaveChangesAsync();
        return Result.Success(formAssignee.Id);
    }

    public async Task<Result> SubmitFormAssigneeFinal(Guid formAssigneeId)
    {
        var formAssignee = await context
            .FormAssignees.AsSplitQuery()
            .Include(r => r.FieldAssignees)
            .FirstOrDefaultAsync(r => r.Id == formAssigneeId);

        if (formAssignee == null)
            return Error.NotFound("FormAssignee.NotFound", "Form assignee not found");

        // Validate that all required fields are filled
        var formFields = await context
            .FormFields.Where(f => f.FormSection.FormId == formAssignee.FormId)
            .ToListAsync();

        var missingFields = formFields
            .Where(f => f.Required && formAssignee.FieldAssignees.All(r => r.FormFieldId != f.Id))
            .ToList();

        if (missingFields.Count != 0)
        {
            var missingList = string.Join(", ", missingFields.Select(f => f.Id));
            return Error.Validation(
                "Response.MissingFields",
                $"Missing required fields: {missingList}"
            );
        }

        if (formAssignee.MaterialBatchId.HasValue)
        {
            var materialBatch = await context.MaterialBatches.FirstOrDefaultAsync(m =>
                m.Id == formAssignee.MaterialBatchId
            );

            if (materialBatch == null)
                return MaterialErrors.NotFound(formAssignee.MaterialBatchId.Value);

            if (!await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, materialBatch.Id, MaterialRetestStatus.Assigned, null, "Analysts assigned."))
                materialBatch.Status = BatchStatus.TestAssigned;
        }

        if (formAssignee.BatchManufacturingRecordId.HasValue)
        {
            var atr = await context
                .AnalyticalTestRequests.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r =>
                    r.BatchManufacturingRecordId == formAssignee.BatchManufacturingRecordId
                    && r.Stage == formAssignee.Stage
                );

            if (atr == null)
                return Error.NotFound("Atr", "Atr not found for bmr");

            atr.Status = AnalyticalTestStatus.Assigned;
            atr.AssignedAt = DateTime.UtcNow;
        }

        await context.SaveChangesAsync();
        return Result.Success("Form successfully submitted and finalized.");
    }

    public async Task<Result> SubmitFormAssignee(CreateFormAssigneeRequest request, Guid userId)
    {
        if (request.MaterialBatchId.HasValue && request.BatchManufacturingRecordId.HasValue ||
            request.RoutineTrackId.HasValue && (request.MaterialBatchId.HasValue || request.BatchManufacturingRecordId.HasValue))
            return Error.Validation("FormAssignee.Context", "Choose a single test for this assignment.");

        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync() : null;
        var sample = await MaterialSampleBinding.ResolveAsync(
            context, request.MaterialBatchId, request.MaterialSamplingId);
        if (sample.IsFailure) return sample.Errors;
        var boundSampleId = sample.Value;
        if (
            await context.FormAssignees.AnyAsync(f =>
                f.FormId == request.FormId
                && f.MaterialBatchId == request.MaterialBatchId
                && f.MaterialSamplingId == boundSampleId
                && f.BatchManufacturingRecordId == request.BatchManufacturingRecordId
                && f.Stage == request.Stage
                && f.ProductionActivityStepId == request.ProductionActivityStepId
                && f.RoutineTrackId == request.RoutineTrackId
            )
        )
            return Error.Validation(
                "FormAssignee.NotFound",
                $"FormAssignee {request.FormId} for {request.MaterialBatchId} batch already assigned"
            );

        if (request.RoutineTrackId.HasValue && !await context.RoutineTracks.AnyAsync(item =>
            item.Id == request.RoutineTrackId && item.FormId == request.FormId))
            return Error.Validation("FormAssignee.RoutineTrack", "Routine track and form do not match.");
        var formAssignee = new FormAssignee
        {
            FormId = request.FormId,
            MaterialBatchId = request.MaterialBatchId,
            MaterialSamplingId = boundSampleId,
            BatchManufacturingRecordId = request.BatchManufacturingRecordId,
            ProductionActivityStepId = request.ProductionActivityStepId,
            RoutineTrackId = request.RoutineTrackId,
            Stage = request.Stage,
            FieldAssignees = [],
            CreatedById = userId,
        };

        foreach (var fieldAssignee in request.FormFieldAssignees)
        {
            var formField = await context
                .FormFields.AsSplitQuery()
                .Include(f => f.Question)
                .FirstOrDefaultAsync(field => field.Id == fieldAssignee.FormFieldId);

            if (formField == null)
            {
                return Error.Validation(
                    "Response.FormField",
                    $"FormField not found {fieldAssignee.FormFieldId}"
                );
            }

            formAssignee.FieldAssignees.Add(
                new FormFieldAssignee
                {
                    FormFieldId = formField.Id,
                    AssigneeId = fieldAssignee.AssigneeId,
                }
            );
        }

        string analystKey = null;
        string assignKey = null;
        if (request.MaterialBatchId.HasValue)
        {
            var materialBatch = await context.MaterialBatches.Include(m => m.Material).FirstOrDefaultAsync(m =>
                m.Id == request.MaterialBatchId
            );

            if (materialBatch?.Material == null)
                return MaterialErrors.NotFound(request.MaterialBatchId.Value);

            (assignKey, analystKey) = materialBatch.Material.Kind == MaterialKind.Raw
                ? (PermissionKeys.CanAssignRawMaterialTest, PermissionKeys.CanStartRawMaterialTest)
                : (PermissionKeys.CanAssignPackagingMaterialTest, PermissionKeys.CanStartPackagingMaterialTest);
            if (!await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, materialBatch.Id, MaterialRetestStatus.Assigned, userId, "Analysts assigned."))
                materialBatch.Status = BatchStatus.TestAssigned;
            materialBatch.IssueNumber = request.IssueNumber;
            materialBatch.IssuedById = userId;
            materialBatch.IssuedAt = DateTime.UtcNow;
        }

        if (request.BatchManufacturingRecordId.HasValue)
        {
            var atr = await context
                .AnalyticalTestRequests.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r =>
                    r.BatchManufacturingRecordId == request.BatchManufacturingRecordId
                    && r.Stage == request.Stage
                    && !r.DeletedAt.HasValue
                );

            if (atr == null)
                return Error.NotFound("Atr", "Atr not found for bmr");

            assignKey = PermissionKeys.CanAssignProductTest;
            analystKey = PermissionKeys.CanStartProductTest;
            atr.Status = AnalyticalTestStatus.Assigned;
            atr.AssignedAt = DateTime.UtcNow;
            atr.IssueNumber = request.IssueNumber;
            atr.IssuedAt = DateTime.UtcNow;
            atr.IssuedById = userId;

            atr.Assignees = request
                .FormFieldAssignees.Select(f => new AnalyticalTestRequestAssignee
                {
                    AnalyticalTestRequestId = atr.Id,
                    UserId = f.AssigneeId.GetValueOrDefault(),
                })
                .DistinctBy(a => a.UserId)
                .ToList();
        }

        if (analystKey != null)
        {
            // Resolve every proposed analyst against the same live grants used by the directory.
            var ids = formAssignee.FieldAssignees.Select(field => field.AssigneeId.GetValueOrDefault()).Distinct().ToList();
            if (ids.Count == 0 || ids.Contains(Guid.Empty) ||
                await PermissionHolders.Query(context, [analystKey]).CountAsync(user => ids.Contains(user.Id)) != ids.Count)
            {
                context.ChangeTracker.Clear();
                return Error.Validation("FormAssignee.Analyst", "Choose active analysts who can perform this kind of test. Reload the list and try again.");
            }
            var grants = await CurrentPermissionSet.Load(context, userId);
            // The material batch page also permits the tester to assign work for that material kind.
            if (!grants.Contains(assignKey) && !(request.MaterialBatchId.HasValue && grants.Contains(analystKey)))
            {
                context.ChangeTracker.Clear();
                return Error.Forbidden("FormAssignee.Permission", "You do not have permission to assign this test.");
            }
        }
        await context.FormAssignees.AddAsync(formAssignee);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> GenerateCertificateOfAnalysis(
        Guid materialBatchId,
        Guid userId,
        List<CertificateOfAnalysisComplies> complies,
        Guid? expectedResponseId = null
    )
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        await APP.Services.Forms.TestCorrectionGuard.Lock(context, materialBatchId, null, null);
        var response = await context.Responses
            .Where(r => r.MaterialBatchId == materialBatchId)
            .OrderByDescending(r => r.ReworkSequence).ThenByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();
        if (response == null)
            return FormErrors.NotFound(materialBatchId);
        if (expectedResponseId.HasValue && expectedResponseId != response.Id)
            return Error.Conflict("Response.CycleChanged", "The current response differs from the reviewed rework cycle.");

        var batch = await context.MaterialBatches.FirstOrDefaultAsync(b =>
            b.Id == response.MaterialBatchId
        );
        if (batch == null)
            return MaterialErrors.NotFound(materialBatchId);

        var materialKind = await context.MaterialBatches.Where(b => b.Id == materialBatchId).Select(b => b.Material.Kind).SingleAsync();
        var checkKey = materialKind == DOMAIN.Entities.Materials.MaterialKind.Raw
            ? PermissionKeys.CanCheckRawMaterialTestResult : PermissionKeys.CanCheckPackagingMaterialTestResult;
        async Task<bool> CanCheck() => (await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(checkKey);
        if (!await CanCheck()) return Error.Forbidden("MaterialCertificate.Permission", "You cannot generate this material certificate.");

        if (await LegacyFormulaConfigurationReader.Pending(context, response))
            return Error.Conflict("FormulaRepair.RecalculationRequired", "Recalculate repaired formula fields before generating the certificate.");
        var approvalValidation = await ResponseApprovalSubmission.ValidateAsync(context, response.Id);
        if (!approvalValidation.IsSuccess) return approvalValidation.Error;

        response.CheckedAt = DateTime.UtcNow;
        response.CheckedById = userId;
        response.LastUpdatedById = userId;
        context.Responses.Update(response);

        if (!await context.ResponseReworkTasks.AnyAsync(item => item.NewResponseId == response.Id)
            && !await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(context, batch.Id, MaterialRetestStatus.Checked, userId, "Results checked; certificate sent for approval."))
            batch.Status = BatchStatus.Checked;
        context.MaterialBatches.Update(batch);

        if (complies is { Count: > 0 })
        {
            var formResponses = await context
                .FormResponses.AsSplitQuery()
                .IgnoreQueryFilters()
                .Where(f => f.ResponseId == response.Id)
                .Include(formResponse => formResponse.FormField)
                    .ThenInclude(formField => formField.FormSection)
                .ToListAsync();

            foreach (var comply in complies)
            {
                var sectionResponses = formResponses
                    .Where(f => f.FormField.FormSectionId == comply.FormSectionId)
                    .ToList();

                if (sectionResponses.Count == 0)
                {
                    return Error.Validation(
                        "Response.FormSection",
                        $"{comply.FormSectionId} is not a valid forms section id for material batch {materialBatchId}"
                    );
                }

                foreach (var sectionResponse in sectionResponses)
                    sectionResponse.Complies = comply.Complies;
            }
        }

        var microbialLimits = await APP.Services.Forms.Microbial.MicrobialLimitRuntime.Apply(context, response);
        if (microbialLimits.IsFailure) return microbialLimits.Errors;
        var acceptance = await CertificateAcceptance.Apply(context, response, userId,
            (complies ?? []).GroupBy(item => item.FormSectionId).ToDictionary(group => group.Key, group => group.Last().Complies), calculationClient);
        if (acceptance.IsFailure) return acceptance.Errors;
        if (!await CanCheck()) return Error.Forbidden("MaterialCertificate.Permission", "Your current permissions do not allow this certificate.");
        await approvalRepository.CreateInitialApprovalsAsync(nameof(Response), response.Id);
        if (!await CanCheck()) return Error.Forbidden("MaterialCertificate.Permission", "Your current permissions do not allow this certificate.");
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> GenerateCertificateOfAnalysisForProduct(
        Guid batchManufacturingRecordId,
        Guid productionActivityStepId,
        Guid userId,
        List<CertificateOfAnalysisComplies> complies,
        Guid? expectedResponseId = null
    )
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        await APP.Services.Forms.TestCorrectionGuard.Lock(context, null, batchManufacturingRecordId, productionActivityStepId);
        var dateValidation = await ProductCertificateGuard.Validate(context, batchManufacturingRecordId, productionActivityStepId, userId);
        if (dateValidation.IsFailure) return dateValidation.Errors;
        var response = await context.Responses
            .Where(r => r.BatchManufacturingRecordId == batchManufacturingRecordId
                && r.ProductionActivityStepId == productionActivityStepId)
            .OrderByDescending(r => r.ReworkSequence).ThenByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();
        if (response == null)
            return FormErrors.NotFound(batchManufacturingRecordId);
        if (expectedResponseId.HasValue && expectedResponseId != response.Id)
            return Error.Conflict("Response.CycleChanged", "The current response differs from the reviewed rework cycle.");

        var hasForeignFields = await context.FormResponses.AnyAsync(item =>
            item.ResponseId == response.Id
            && item.FormField.FormSection.FormId != response.FormId
        );
        if (hasForeignFields)
            return Error.Conflict(
                "Response.FormMismatch",
                "The response contains fields from another form and cannot generate a COA."
            );

        var hasMatchingAtr = await context.AnalyticalTestRequests.AnyAsync(item =>
            item.BatchManufacturingRecordId == batchManufacturingRecordId
            && item.ProductionActivityStepId == productionActivityStepId
        );
        if (!hasMatchingAtr)
            return Error.Conflict(
                "Response.AtrContextMismatch",
                "The response production step does not belong to this batch ATR."
            );

        var bmr = await context.BatchManufacturingRecords.FirstOrDefaultAsync(b =>
            b.Id == response.BatchManufacturingRecordId
        );
        if (bmr == null)
            return MaterialErrors.NotFound(batchManufacturingRecordId);

        if (await LegacyFormulaConfigurationReader.Pending(context, response))
            return Error.Conflict("FormulaRepair.RecalculationRequired", "Recalculate repaired formula fields before generating the certificate.");
        var approvalValidation = await ResponseApprovalSubmission.ValidateAsync(context, response.Id);
        if (!approvalValidation.IsSuccess) return approvalValidation.Error;

        var reporting = await ProductAssayReportingRuntime.Capture(context, response, userId, calculationClient);
        if (reporting.IsFailure) return reporting.Errors;

        response.CheckedAt = DateTime.UtcNow;
        response.CheckedById = userId;
        response.LastUpdatedById = userId;
        context.Responses.Update(response);

        if (!await context.ResponseReworkTasks.AnyAsync(item => item.NewResponseId == response.Id))
            bmr.Status = BatchManufacturingStatus.Checked;
        context.BatchManufacturingRecords.Update(bmr);

        if (complies is { Count: > 0 })
        {
            var formResponses = await context
                .FormResponses.AsSplitQuery()
                .Where(f => f.ResponseId == response.Id)
                .Include(formResponse => formResponse.FormField)
                    .ThenInclude(formField => formField.FormSection)
                .ToListAsync();

            foreach (var comply in complies)
            {
                var sectionResponses = formResponses
                    .Where(f => f.FormField.FormSectionId == comply.FormSectionId)
                    .ToList();

                if (sectionResponses.Count == 0)
                {
                    return Error.Validation(
                        "Response.FormSection",
                        $"{comply.FormSectionId} is not a valid forms section id"
                    );
                }

                var reportingFields = System.Text.Json.JsonSerializer.Deserialize<DOMAIN.Entities.ProductSpecifications.AssayReportingSnapshot>(response.AssayReportingSnapshotJson).Fields;
                foreach (var sectionResponse in sectionResponses)
                {
                    var reported = reportingFields.SingleOrDefault(field => field.FormFieldId == sectionResponse.FormFieldId);
                    sectionResponse.Complies = reported is not null
                        ? ProductAssayReportingRuntime.EffectiveCompliance(reported, comply.Complies) : comply.Complies;
                }
            }
        }

        var reportedFields = System.Text.Json.JsonSerializer.Deserialize<DOMAIN.Entities.ProductSpecifications.AssayReportingSnapshot>(response.AssayReportingSnapshotJson).Fields;
        if (reportedFields.Count > 0)
        {
            var answerFields = reportedFields.Select(field => field.FormFieldId).ToList();
            var reportedAnswers = await context.FormResponses.Where(answer => answer.ResponseId == response.Id && answerFields.Contains(answer.FormFieldId)).ToListAsync();
            foreach (var answer in reportedAnswers)
            {
                answer.Complies = ProductAssayReportingRuntime.EffectiveCompliance(
                    reportedFields.Single(field => field.FormFieldId == answer.FormFieldId), answer.Complies);
            }
        }

        var microbialLimits = await APP.Services.Forms.Microbial.MicrobialLimitRuntime.Apply(context, response);
        if (microbialLimits.IsFailure) return microbialLimits.Errors;
        var acceptance = await CertificateAcceptance.Apply(context, response, userId,
            (complies ?? []).GroupBy(item => item.FormSectionId).ToDictionary(group => group.Key, group => group.Last().Complies), calculationClient);
        if (acceptance.IsFailure) return acceptance.Errors;
        dateValidation = await ProductCertificateGuard.Validate(context, batchManufacturingRecordId, productionActivityStepId, userId);
        if (dateValidation.IsFailure) return dateValidation.Errors;
        await approvalRepository.CreateInitialApprovalsAsync(nameof(Response), response.Id);
        dateValidation = await ProductCertificateGuard.Validate(context, batchManufacturingRecordId, productionActivityStepId, userId);
        if (dateValidation.IsFailure) return dateValidation.Errors;
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result<ResponseDetailDto>> GetFormResponse(Guid formResponseId)
    {
        var formResponse = await context
            .Responses.AsSplitQuery()
            .Include(fr => fr.BatchManufacturingRecord)
            .Include(fr => fr.MaterialBatch)
            .Include(fr => fr.CheckedBy)
            .Include(fr => fr.Form)
            .Include(fr => fr.CreatedBy)
            .Include(fr => fr.Approvals)
            .Include(fr => fr.FormResponses).ThenInclude(r => r.CreatedBy)
            .Include(fr => fr.FormResponses)
                .ThenInclude(r => r.FormField)
                    .ThenInclude(r => r.Question)
                        .ThenInclude(r => r.Options)
            .FirstOrDefaultAsync(fr => fr.Id == formResponseId);

        if (formResponse == null)
            return FormErrors.NotFound(formResponseId);

        var detail = mapper.Map<ResponseDetailDto>(formResponse);
        if (formResponse.Approved)
        {
            var final = ResponseApprovalRoundManager.Current(formResponse.Approvals)
                .Where(a => a.Required && a.Status == ApprovalStatus.Approved)
                .OrderByDescending(a => a.Order).ThenByDescending(a => a.ApprovalTime).FirstOrDefault();
            if (final?.ApprovedById is { } approvedById)
            {
                var approver = await context.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(u => u.Id == approvedById);
                detail.ApprovedBy = mapper.Map<UserDto>(approver);
                detail.ApprovedAt = final.ApprovalTime;
            }
        }
        var effective = await GetForm(formResponse.FormId, formResponse.Id);
        if (effective.IsFailure) return effective.Errors;
        detail.EffectiveForm = effective.Value;
        detail.CoaHiddenFieldIds = (await APP.Services.Forms.CoaReporting.CoaReportingRuntime.HiddenFields(context, formResponse)).ToList();
        var outputChoices = await APP.Services.Forms.CoaReporting.CoaReportingRuntime.OutputChoices(context, formResponse);
        foreach (var answer in detail.FormResponses)
            if (answer.FormField?.Id is { } fieldId && outputChoices.TryGetValue(fieldId, out var outputChoice)) answer.CoaOutputChoice = outputChoice;
        var reportingTokens = await FormulaResultProjectionService.AttachAsync(
            context, formResponse.FormResponses, detail.FormResponses, calculationClient: calculationClient);
        detail.CoaReportingToken = reportingTokens.GetValueOrDefault(formResponse.Id);
        var open = !formResponse.Approved && !formResponse.Rejected && !await APP.Services.Forms.TestCorrectionGuard.IsReturned(context, formResponse.Id);
        if (formResponse.CheckedAt.HasValue && open)
            detail.CoaSubjectKind = (int?)await APP.Services.Forms.PendingCertificateService.SubjectKind(context, formResponse);
        detail.HasPendingApproval = open
            && ResponseApprovalRoundManager.Current(formResponse.Approvals)
            .Any(item => item.Status == ApprovalStatus.Pending);
        detail.Acceptance = formResponse.CheckedAt.HasValue ? CertificateAcceptance.Recorded(formResponse) : await CertificateAcceptance.Judge(context, formResponse, calculationClient);
        if (formResponse.CheckedAt.HasValue && detail.HasPendingApproval) detail.AcceptanceNow = await CertificateAcceptance.Judge(context, formResponse, calculationClient);
        return detail;
    }

    public async Task<Result<IEnumerable<FormDto>>> GetFormWithResponseByMaterialBatch(
        Guid materialBatchId
    )
    {
        var form = await context
            .Forms.AsSplitQuery()
            .Include(f => f.Sections)
                .ThenInclude(s => s.Fields)
                    .ThenInclude(fld => fld.Question)
                        .ThenInclude(q => q.Options)
            .Include(f => f.Responses)
                .ThenInclude(r => r.CreatedBy)
            .Include(f => f.Responses)
                .ThenInclude(r => r.FormField)
                    .ThenInclude(ff => ff.FormSection)
            .Include(f => f.Responses)
                .ThenInclude(r => r.Response)
                    .ThenInclude(res => res.CheckedBy)
            .FirstOrDefaultAsync(f =>
                f.Responses.Any(r => r.Response.MaterialBatchId == materialBatchId)
            );

        return mapper.Map<List<FormDto>>(
            form,
            opts => opts.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
    }

    public async Task<Result<IEnumerable<FormDto>>> GetFormWithResponseByBmr(
        Guid batchManufacturingRecordId
    )
    {
        var form = await context
            .Forms.AsSplitQuery()
            .Include(f => f.Sections)
                .ThenInclude(s => s.Fields)
                    .ThenInclude(fld => fld.Question)
                        .ThenInclude(q => q.Options)
            .Include(f => f.Responses)
                .ThenInclude(r => r.CreatedBy)
            .Include(f => f.Responses)
                .ThenInclude(r => r.FormField)
                    .ThenInclude(ff => ff.FormSection)
            .Include(f => f.Responses)
                .ThenInclude(r => r.Response)
                    .ThenInclude(res => res.CheckedBy)
            .FirstOrDefaultAsync(f =>
                f.Responses.Any(r =>
                    r.Response.BatchManufacturingRecordId == batchManufacturingRecordId
                )
            );

        return mapper.Map<List<FormDto>>(
            form,
            opts => opts.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
    }

    public async Task<Result<FormAssigneeDto>> GetFormAssignee(Guid formAssigneeId)
    {
        var formAssignee = await context
            .FormAssignees.AsSplitQuery()
            .Include(fa => fa.Form)
                .ThenInclude(f => f.Sections)
                    .ThenInclude(s => s.Fields)
                        .ThenInclude(fld => fld.Question)
                            .ThenInclude(q => q.Options)
            .Include(fa => fa.FieldAssignees)
                .ThenInclude(af => af.FormField)
            .Include(fa => fa.FieldAssignees)
                .ThenInclude(af => af.Assignee)
            .Include(fa => fa.CreatedBy)
            .FirstOrDefaultAsync(fa => fa.Id == formAssigneeId);

        if (formAssignee == null)
            return FormErrors.NotFound(formAssigneeId);

        return mapper.Map<FormAssigneeDto>(formAssignee);
    }

    public async Task<Result<FormAssigneeDto>> GetFormAssigneeByBatch(
        Guid materialBatchId,
        TestStage? stage,
        Guid? productionActivityStepId
    )
    {
        var query = context
            .FormAssignees.AsSplitQuery()
            .Include(fa => fa.Form)
                .ThenInclude(f => f.Sections)
                    .ThenInclude(s => s.Fields)
                        .ThenInclude(fld => fld.Question)
                            .ThenInclude(q => q.Options)
            .Include(fa => fa.FieldAssignees.Where(field => !field.DeletedAt.HasValue))
                .ThenInclude(af => af.FormField)
            .Include(fa => fa.FieldAssignees.Where(field => !field.DeletedAt.HasValue))
                .ThenInclude(af => af.Assignee)
            .Include(fa => fa.CreatedBy)
            .Where(fa => fa.MaterialBatchId == materialBatchId && !fa.DeletedAt.HasValue);

        if (!stage.HasValue && !productionActivityStepId.HasValue)
        {
            var sample = await MaterialSampleBinding.ResolveAsync(context, materialBatchId, null);
            if (sample.IsFailure) return sample.Errors;
            query = query.Where(item => item.MaterialSamplingId == sample.Value);
        }
        if (stage.HasValue)
            query = query.Where(fa => fa.Stage == stage.Value);
        if (productionActivityStepId.HasValue)
            query = query.Where(fa => fa.ProductionActivityStepId == productionActivityStepId.Value);

        var formAssignee = await query
            .OrderByDescending(fa => fa.CreatedAt).ThenByDescending(fa => fa.Id)
            .FirstOrDefaultAsync();

        if (formAssignee == null)
            return FormErrors.NotFound(materialBatchId);

        return mapper.Map<FormAssigneeDto>(formAssignee);
    }

    public async Task<Result<FormAssigneeDto>> GetFormAssigneeByBmr(
        Guid bmrId,
        TestStage? stage,
        Guid? productionActivityStepId
    )
    {
        var query = context
            .FormAssignees.AsSplitQuery()
            .Include(fa => fa.Form)
                .ThenInclude(f => f.Sections)
                    .ThenInclude(s => s.Fields)
                        .ThenInclude(fld => fld.Question)
                            .ThenInclude(q => q.Options)
            .Include(fa => fa.FieldAssignees.Where(field => !field.DeletedAt.HasValue))
                .ThenInclude(af => af.FormField)
            .Include(fa => fa.FieldAssignees.Where(field => !field.DeletedAt.HasValue))
                .ThenInclude(af => af.Assignee)
            .Include(fa => fa.CreatedBy)
            .Where(fa => fa.BatchManufacturingRecordId == bmrId && !fa.DeletedAt.HasValue && fa.RoutineTrackId == null);

        if (stage.HasValue)
            query = query.Where(fa => fa.Stage == stage.Value || (productionActivityStepId.HasValue && fa.Stage == null));
        if (productionActivityStepId.HasValue)
            query = query.Where(fa => fa.ProductionActivityStepId == productionActivityStepId.Value);

        var formAssignee = await query
            .OrderByDescending(fa => !stage.HasValue || fa.Stage == stage)
            .ThenByDescending(fa => fa.CreatedAt).ThenByDescending(fa => fa.Id)
            .FirstOrDefaultAsync();

        if (formAssignee == null)
            return FormErrors.NotFound(bmrId);

        return mapper.Map<FormAssigneeDto>(formAssignee);
    }

    /*public async Task<Result<IEnumerable<FormDto>>> GetFormWithResponseByMaterialSpecification(Guid materialSpecificationId)
    {
        var form = await context.Forms
            .AsSplitQuery()
            .Include(f => f.Sections)
            .ThenInclude(s => s.Fields)
            .ThenInclude(fld => fld.Question)
            .ThenInclude(q => q.Options)
            .Include(f => f.Responses)
            .ThenInclude(r => r.CreatedBy)
            .Include(f => f.Responses)
            .ThenInclude(r => r.FormField)
            .Include(f => f.Responses)
            .ThenInclude(r => r.Response)
            .ThenInclude(res => res.CheckedBy)
            .FirstOrDefaultAsync(f => f.Responses.Any(r => r.Response.MaterialSpecificationId == materialSpecificationId));

        return mapper.Map<List<FormDto>>(form, opts => opts.Items[AppConstants.ModelType]  = nameof(FormResponse));
    }
    
    public async Task<Result<IEnumerable<FormDto>>> GetFormWithResponseByProductSpecification(Guid productSpecificationId)
    {
        var form = await context.Forms
            .AsSplitQuery()
            .Include(f => f.Sections)
            .ThenInclude(s => s.Fields)
            .ThenInclude(fld => fld.Question)
            .ThenInclude(q => q.Options)
            .Include(f => f.Responses)
            .ThenInclude(r => r.CreatedBy)
            .Include(f => f.Responses)
            .ThenInclude(r => r.FormField)
            .Include(f => f.Responses)
            .ThenInclude(r => r.Response)
            .ThenInclude(res => res.CheckedBy)
            .FirstOrDefaultAsync(f => f.Responses.Any(r => r.Response.ProductSpecificationId == productSpecificationId));

        return mapper.Map<List<FormDto>>(form, opts => opts.Items[AppConstants.ModelType]  = nameof(FormResponse));
    }*/

    public async Task<Result<IEnumerable<FormResponseDto>>> GetFormResponseByMaterialBatch(
        Guid materialBatchId
    )
    {
        var formResponse = await context
            .FormResponses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(fr => fr.CreatedBy)
            .Include(fr => fr.Response)
                .ThenInclude(fr => fr.CheckedBy)
            .Include(r => r.FormField)
                .ThenInclude(r => r.Question)
                    .ThenInclude(r => r.Options)
            .Include(r => r.FormField)
                .ThenInclude(f => f.FormSection)
            .Include(f => f.CreatedBy)
            .Where(fr => fr.Response.MaterialBatchId == materialBatchId && !fr.DeletedAt.HasValue)
            .ToListAsync();

        var result = mapper.Map<List<FormResponseDto>>(
            formResponse,
            opts => opts.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
        await FormulaResultProjectionService.AttachAsync(context, formResponse, result, calculationClient: calculationClient);
        return result;
    }

    public async Task<Result<IEnumerable<FormResponseDto>>> GetFormResponseByBmr(
        Guid batchManufacturingRecordId,
        Guid? productionActivityStepId = null
    )
    {
        var query = context
            .FormResponses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(fr => fr.CreatedBy)
            .Include(fr => fr.Response)
                .ThenInclude(fr => fr.CheckedBy)
            .Include(r => r.FormField)
                .ThenInclude(r => r.Question)
                    .ThenInclude(r => r.Options)
            .Include(r => r.FormField)
                .ThenInclude(f => f.FormSection)
            .Where(fr => fr.Response.BatchManufacturingRecordId == batchManufacturingRecordId && !fr.DeletedAt.HasValue);

        if (productionActivityStepId.HasValue)
            query = query.Where(fr =>
                fr.Response.ProductionActivityStepId == productionActivityStepId.Value
            );

        var formResponse = await query.ToListAsync();

        var result = mapper.Map<List<FormResponseDto>>(
            formResponse,
            opt => opt.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
        await FormulaResultProjectionService.AttachAsync(context, formResponse, result, calculationClient: calculationClient);
        return result;
    }

    public async Task<Result<IEnumerable<FormResponseDto>>> GetFormResponseByMaterialSpecification(
        Guid materialSpecificationId
    )
    {
        var materialSpec = await context.MaterialSpecifications.FirstOrDefaultAsync(m =>
            m.Id == materialSpecificationId
        );
        if (materialSpec is null)
            return Error.NotFound("Material.Spec", "Material Specification not found");

        var formResponse = await context
            .FormResponses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(fr => fr.CreatedBy)
            .Include(fr => fr.Response)
                .ThenInclude(fr => fr.CheckedBy)
            .Include(r => r.FormField)
                .ThenInclude(r => r.Question)
                    .ThenInclude(r => r.Options)
            .Include(r => r.FormField)
                .ThenInclude(f => f.FormSection)
            .Include(f => f.CreatedBy)
            .Where(fr => fr.ResponseId == materialSpec.ResponseId && !fr.DeletedAt.HasValue)
            .ToListAsync();

        var result = mapper.Map<List<FormResponseDto>>(
            formResponse,
            opts => opts.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
        await FormulaResultProjectionService.AttachAsync(context, formResponse, result, calculationClient: calculationClient);
        return result;
    }

    public async Task<Result<IEnumerable<FormResponseDto>>> GetFormResponseByProductSpecification(
        Guid productSpecificationId
    )
    {
        var productSpec = await context.ProductSpecifications.FirstOrDefaultAsync(p =>
            p.Id == productSpecificationId
        );
        if (productSpec is null)
            return Error.NotFound("Product.Spec", "Product specification not found");
        var formResponse = await context
            .FormResponses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(fr => fr.CreatedBy)
            .Include(fr => fr.Response)
                .ThenInclude(fr => fr.CheckedBy)
            .Include(r => r.FormField)
                .ThenInclude(r => r.Question)
                    .ThenInclude(r => r.Options)
            .Include(r => r.FormField)
                .ThenInclude(f => f.FormSection)
            .Include(f => f.CreatedBy)
            .Where(fr => fr.ResponseId == productSpec.ResponseId && !fr.DeletedAt.HasValue)
            .ToListAsync();

        var result = mapper.Map<List<FormResponseDto>>(
            formResponse,
            opts => opts.Items[AppConstants.ModelType] = nameof(FormResponse)
        );
        await FormulaResultProjectionService.AttachAsync(context, formResponse, result, calculationClient: calculationClient);
        return result;
    }

    public async Task<Result<Guid>> CreateQuestion(
        CreateQuestionRequest request,
        Guid userId,
        bool allowGovernedFormula = false)
    {
        if (request.Type == QuestionType.Formula && !allowGovernedFormula)
            return FormErrors.FormulaGovernanceRequired;
        var microbialQuestion = APP.Services.Forms.Microbial.MicrobialValues.ValidateQuestion(request.Type, request.Options?.Select(option => option.Name).ToList() ?? []);
        if (microbialQuestion.IsFailure) return microbialQuestion.Errors;

        var question = mapper.Map<Question>(request);
        question.CreatedById = userId;

        await context.Questions.AddAsync(question);
        await context.SaveChangesAsync();
        return question.Id;
    }

    public async Task<Result<QuestionDto>> GetQuestion(Guid questionId)
    {
        return mapper.Map<QuestionDto>(
            await context.Questions.FirstOrDefaultAsync(q => q.Id == questionId)
        );
    }

    public async Task<Result<Paginateable<IEnumerable<QuestionDto>>>> GetQuestions(
        QuestionFilter filter
    )
    {
        var query = context
            .Questions.AsSplitQuery()
            .OrderByDescending(f => f.CreatedAt)
            .AsQueryable();

        if (!string.IsNullOrEmpty(filter.SearchQuery))
        {
            query = query.WhereSearch(
                filter.SearchQuery,
                q => q.Label,
                q => q.CreatedBy.FirstName,
                q => q.CreatedBy.LastName
            );
        }

        if (filter.FormType.HasValue)
        {
            query = filter.FormType.Value switch
            {
                FormType.Default => query.Where(q => q.Type != QuestionType.Specification),
                FormType.Specification => query.Where(q => q.Type == QuestionType.Specification),
                _ => query,
            };
        }

        if (filter.Type.Count != 0)
        {
            var typesToFilter = filter.Type.Where(t => t.HasValue).Select(t => t.Value).ToList();
            query = query.Where(q => typesToFilter.Contains(q.Type));
        }

        var page = await PaginationHelper.GetPaginatedResultAsync(
            query,
            filter,
            mapper.Map<QuestionDto>
        );
        var rows = page.Data.ToList();
        var formulaIds = rows.Where(row => row.Type == QuestionType.Formula)
            .Select(row => row.Id).ToList();
        if (formulaIds.Count > 0)
        {
            var now = DateTime.UtcNow;
            var approved = await context.QuestionFormulaDefinitions.AsNoTracking()
                .Where(link => formulaIds.Contains(link.QuestionId))
                .SelectMany(link => context.FormulaRevisions
                    .Where(revision => revision.FormulaDefinitionId == link.FormulaDefinitionId
                        && revision.Status == FormulaRevisionStatus.Approved
                        && revision.EffectiveAt <= now
                        && revision.AuthoringPayloadJson != null && revision.AuthoringPayloadJson.Trim() != "")
                    .Select(revision => new { link.QuestionId, Payload = revision.AuthoringPayloadJson }))
                .ToDictionaryAsync(row => row.QuestionId, row => row.Payload);
            foreach (var row in rows)
            {
                if (!approved.TryGetValue(row.Id, out var payload)) continue;
                // Project the approved configuration without rewriting the original option or historical forms.
                if (row.Options.Count == 0) row.Options.Add(new QuestionOptionDto());
                row.Options[0].Name = payload;
            }
        }
        page.Data = rows;
        return page;
    }

    public async Task<Result> UpdateQuestion(CreateQuestionRequest request, Guid id, Guid userId)
    {
        var question = await context
            .Questions.Include(question => question.Options)
            .FirstOrDefaultAsync(f => f.Id == id);

        if (question == null)
            return FormErrors.NotFound(id);

        if (question.Type == QuestionType.Formula || request.Type == QuestionType.Formula)
            return FormErrors.FormulaGovernanceRequired;
        var microbialQuestion = APP.Services.Forms.Microbial.MicrobialValues.ValidateQuestion(request.Type, request.Options?.Select(option => option.Name).ToList() ?? []);
        if (microbialQuestion.IsFailure) return microbialQuestion.Errors;
        // Answers already saved in the old type's format would no longer read; a microbial type cannot be switched once used.
        if (question.Type != request.Type && (APP.Services.Forms.Microbial.MicrobialValues.IsMicrobial(question.Type) || APP.Services.Forms.Microbial.MicrobialValues.IsMicrobial(request.Type))
            && await context.FormResponses.AnyAsync(answer => answer.FormField.QuestionId == id))
            return Error.Conflict("Question.MicrobialTypeInUse", "This question already has answers, so its type cannot change to or from a microbial type. Create a new question instead.");

        context.QuestionOptions.RemoveRange(question.Options);
        mapper.Map(request, question);

        question.LastUpdatedById = userId;
        question.UpdatedAt = DateTime.UtcNow;
        context.Questions.Update(question);

        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteQuestion(Guid id, Guid userId)
    {
        var question = await context.Questions.FirstOrDefaultAsync(q => q.Id == id);

        if (question == null)
            return FormErrors.NotFound(id);

        question.LastDeletedById = userId;
        question.DeletedAt = DateTime.UtcNow;
        context.Questions.Update(question);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<IEnumerable<UserDto>>> GetFormAssigneeUsers(Guid formId)
    {
        var users = await context
            .FormFieldAssignees.AsSplitQuery()
            .Include(f => f.Assignee)
            .Where(fa => fa.FormAssignee.FormId == formId && fa.AssigneeId != null)
            .Select(fa => fa.Assignee)
            .Distinct()
            .ToListAsync();

        return mapper.Map<List<UserDto>>(users);
    }

    public async Task<Result> ReassignFormAssignee(ReassignFormAssigneeRequest request)
    {
        var formAssignee = await context
            .FormAssignees.Include(fa => fa.FieldAssignees)
            .FirstOrDefaultAsync(fa => fa.Id == request.FormAssigneeId);

        if (formAssignee == null)
            return FormErrors.NotFound(request.FormAssigneeId);

        var assignmentsToChange = formAssignee
            .FieldAssignees.Where(fa => fa.AssigneeId == request.OldAssigneeId)
            .ToList();

        if (assignmentsToChange.Count == 0)
            return Error.Validation(
                "FormAssignee.NoAssignments",
                "User is not assigned to any fields in this form."
            );

        // Check if ANY of these fields have responses
        var existingResponse = await context.Responses.FirstOrDefaultAsync(r =>
            r.FormId == formAssignee.FormId
            && r.MaterialBatchId == formAssignee.MaterialBatchId
            && r.BatchManufacturingRecordId == formAssignee.BatchManufacturingRecordId
            && r.ProductionActivityStepId == formAssignee.ProductionActivityStepId
        );

        if (existingResponse != null)
        {
            var fieldIdsWithResponses = await context
                .FormResponses.Where(fr => fr.ResponseId == existingResponse.Id)
                .Select(fr => fr.FormFieldId)
                .ToListAsync();

            var blockedFields = assignmentsToChange
                .Where(fa => fieldIdsWithResponses.Contains(fa.FormFieldId))
                .ToList();

            if (blockedFields.Count > 0)
            {
                return Error.Validation(
                    "FormAssignee.HasResponses",
                    "Cannot reassign user because they have already submitted responses for some fields."
                );
            }
        }

        foreach (var assignment in assignmentsToChange)
        {
            if (request.NewAssigneeId.HasValue)
            {
                assignment.AssigneeId = request.NewAssigneeId.Value;
            }
            else
            {
                context.FormFieldAssignees.Remove(assignment);
            }
        }

        await context.SaveChangesAsync();
        return Result.Success();
    }
}

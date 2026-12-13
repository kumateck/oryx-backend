using APP.Services.Rnd;
using APP.Utils;
using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Showing that a method is fit for its purpose. The requirements are fixed first, evidence is recorded against each one,
/// and someone who recorded none of it signs the method as validated.
/// </summary>
public partial class RndAnalyticalMethodRepository
{
    private static List<RndMethodRequirement> Requirements(CreateRndAnalyticalMethodRequest request) => request.Requirements.Select((item, index) => new RndMethodRequirement
    {
        Id = Guid.NewGuid(), Number = index + 1, Name = item.Name.Trim(), Criterion = item.Criterion.Trim(), Lower = item.Lower, Upper = item.Upper, Unit = item.Unit?.Trim(),
    }).ToList();

    private static Error RequirementProblem(CreateRndAnalyticalMethodRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.MethodName)) return Error.Validation("RndAnalyticalMethod.Name", "Give the method a name.");
        if (request.Requirements.Any(item => string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Criterion)))
            return Error.Validation("RndAnalyticalMethod.Requirement", "Every requirement needs a name and a criterion.");
        return request.Requirements.Any(item => item.Lower > item.Upper)
            ? Error.Validation("RndAnalyticalMethod.Limits", "A lower limit is above its upper limit.") : null;
    }

    private async Task<Result<T>> Change<T>(Guid id, Guid userId, string permission, Func<RndWork, RndAnalyticalMethod, Task<Result<T>>> change)
    {
        var project = await context.RndAnalyticalMethods.Where(item => item.Id == id).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run<T>(context, project, userId, permission, async work =>
        {
            if (work.Inactive() is { } inactive) return inactive;
            return await change(work, await context.RndAnalyticalMethods.Include(item => item.Requirements).ThenInclude(item => item.Results).SingleAsync(item => item.Id == id));
        });
    }

    private static Result Plain(Result<bool> result) => result.IsFailure ? Result.Failure(result.Errors) : Result.Success();

    private static Task<Result<bool>> No(string code, string message) => Task.FromResult<Result<bool>>(Error.Conflict($"RndAnalyticalMethod.{code}", message));

    public async Task<Result> UpdateStatus(Guid id, UpdateRndAnalyticalMethodStatusRequest request, Guid userId) =>
        Plain(await Change<bool>(id, userId, PermissionKeys.CanEditRndAnalyticalMethod, (work, method) =>
        {
            if ((method.Status, request.Status) is not ((RndAnalyticalMethodStatus.Draft, RndAnalyticalMethodStatus.UnderValidation) or (RndAnalyticalMethodStatus.UnderValidation, RndAnalyticalMethodStatus.Draft)))
                return No("InvalidStatus", "Only a draft can be sent for validation, and only a method under validation can go back to draft.");
            if (request.Status == RndAnalyticalMethodStatus.UnderValidation && (method.Requirements.Count == 0 || string.IsNullOrWhiteSpace(method.Purpose)))
                return No("NoRequirements", "Write what the method is for and what it must achieve before validation starts.");
            (method.Status, method.LastUpdatedById) = (request.Status, userId);
            work.Log(RndAction.MethodChanged, RndSubject.Method, id, request.Status == RndAnalyticalMethodStatus.Draft
                ? $"Took {method.MethodName} back to draft." : $"Started the validation of {method.MethodName}.");
            return Task.FromResult<Result<bool>>(true);
        }));

    public Task<Result<Guid>> RecordResult(Guid id, Guid requirementId, RecordRndMethodResultRequest request, Guid userId) =>
        Change<Guid>(id, userId, PermissionKeys.CanRecordRndMethodResult, (work, method) => Task.FromResult(Record(work, method, requirementId, request)));

    private Result<Guid> Record(RndWork work, RndAnalyticalMethod method, Guid requirementId, RecordRndMethodResultRequest request)
    {
        if (method.Status != RndAnalyticalMethodStatus.UnderValidation) return Error.Conflict("RndAnalyticalMethod.Status", "Results are recorded while the method is under validation.");
        var requirement = method.Requirements.SingleOrDefault(item => item.Id == requirementId);
        if (requirement is null) return RndErrors.NotFound;
        if (string.IsNullOrWhiteSpace(request.RawDataReference)) return Error.Validation("RndAnalyticalMethod.RawData", "Say where the raw data is.");
        if (requirement.Results.Count > 0 && string.IsNullOrWhiteSpace(request.CorrectionReason))
            return Error.Validation("RndAnalyticalMethod.Correction", "Say why this replaces the earlier result.");
        bool passed;
        if (requirement.Lower is null && requirement.Upper is null)
        {
            if (string.IsNullOrWhiteSpace(request.Observation) || request.Passed is not { } judged)
                return Error.Validation("RndAnalyticalMethod.Observation", "Describe the result and say whether it meets the criterion.");
            passed = judged;
        }
        else
        {
            if (request.Value is not { } value) return Error.Validation("RndAnalyticalMethod.Value", "Enter the value.");
            passed = RndStageRules.Within(value, requirement.Lower, requirement.Upper) == true;
        }
        var row = new RndMethodResult
        {
            Id = Guid.NewGuid(), RndMethodRequirementId = requirement.Id, EntryNumber = requirement.Results.Count + 1, Value = request.Value, Observation = request.Observation?.Trim(),
            Passed = passed, RawDataReference = request.RawDataReference.Trim(), CorrectionReason = request.CorrectionReason?.Trim(),
            RecordedById = work.Actor.Id, RecordedByName = RndPeople.Name(work.Actor), RecordedAt = work.Now,
        };
        context.RndMethodResults.Add(row);
        work.Log(RndAction.MethodResultRecorded, RndSubject.Method, method.Id, $"Recorded {requirement.Name} for {method.MethodName}: {(passed ? "meets" : "does not meet")} the criterion.", row.CorrectionReason);
        return row.Id;
    }

    public async Task<Result> Validate(Guid id, ValidateRndAnalyticalMethodRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return Plain(await Change<bool>(id, userId, PermissionKeys.CanValidateRndAnalyticalMethod, (work, method) =>
        {
            if (method.Status != RndAnalyticalMethodStatus.UnderValidation) return No("Status", "Only a method under validation can be signed as validated.");
            var latest = method.Requirements.OrderBy(item => item.Number).Select(item => (Requirement: item, Result: item.Results.MaxBy(result => result.EntryNumber))).ToList();
            if (latest.Where(item => item.Result is not { Passed: true }).Select(item => item.Requirement.Name).ToList() is { Count: > 0 } open)
                return No("Open", $"These requirements are not met yet: {string.Join(", ", open)}.");
            if (method.Requirements.SelectMany(item => item.Results).Any(item => item.RecordedById == userId))
                return No("ValidateOwn", "You recorded results for this method, so someone else must validate it.");
            (method.Status, method.ValidatedAt, method.ValidatedById, method.LastUpdatedById) = (RndAnalyticalMethodStatus.Validated, work.Now, userId, userId);
            work.Log(RndAction.MethodValidated, RndSubject.Method, id, $"Validated {method.MethodName}.", request.Comment?.Trim());
            work.Sign(RndSignatureMeaning.MethodValidated, RndSubject.Method, id, method.MethodName, new
            {
                method.Purpose, method.Technique, Comment = request.Comment?.Trim(), Requirements = latest.Select(item => new { item.Requirement.Name, item.Requirement.Criterion,
                    item.Requirement.Lower, item.Requirement.Upper, item.Requirement.Unit, item.Result.Value, item.Result.Observation, item.Result.RawDataReference, item.Result.RecordedByName, item.Result.RecordedAt }),
            });
            return Task.FromResult<Result<bool>>(true);
        }));
    }
}

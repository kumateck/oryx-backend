using SHARED;

namespace APP.Services.Rnd;

/// <summary>Refusals shown to R&amp;D and QC staff. Each says what is wrong and, where it helps, what to do next.</summary>
internal static class RndTrialErrors
{
    internal static readonly Error TrialNotFound = Error.NotFound("RndTrial.NotFound", "Trial not found.");
    internal static readonly Error StageNotFound = Error.NotFound("RndTrial.StageNotFound", "Stage not found on this trial.");
    internal static readonly Error TestRequestNotFound = Error.NotFound("RndTest.NotFound", "Test request not found.");
    internal static readonly Error NotAllowed = Error.Forbidden("RndTrial.Permission", "Your current permissions do not allow this.");

    internal static Error Invalid(string code, string message) => Error.Validation($"RndTrial.{code}", message);
    internal static Error State(string code, string message) => Error.Conflict($"RndTrial.{code}", message);
    internal static Error TestInvalid(string code, string message) => Error.Validation($"RndTest.{code}", message);
    internal static Error TestState(string code, string message) => Error.Conflict($"RndTest.{code}", message);
}

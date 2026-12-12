using Microsoft.AspNetCore.Http;

namespace APP.Services.ErrorLogging;

/// <summary>
/// What the activity log keeps of a request. The entry always says who did what, where and with which result. Pay and
/// personnel bodies are never kept, secrets and identity numbers are masked, and sign-in headers are dropped.
/// </summary>
public static class ActivityLogContent
{
    public const string PrivateBody = "[not stored: personnel or pay record]";
    public const string NonTextBody = "[not stored: not text]";

    private static readonly string[] PrivateSegments = ["payroll", "employee", "onboarding"];

    public static bool IsPrivate(PathString path) =>
        (path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => PrivateSegments.Any(name => segment.StartsWith(name, StringComparison.OrdinalIgnoreCase)));

    public static string Body(PathString path, string contentType, string body)
    {
        if (string.IsNullOrEmpty(body)) return body;
        if (IsPrivate(path)) return PrivateBody;
        if (!ErrorLogRequestSnapshot.IsText(contentType)) return NonTextBody;
        return contentType.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? ErrorLogRequestSnapshot.RedactPairs(body)
            : ErrorLogRequestSnapshot.RedactJson(body);
    }

    public static string Query(QueryString query) =>
        query.HasValue ? "?" + ErrorLogRequestSnapshot.RedactPairs(query.Value!.TrimStart('?')) : string.Empty;
}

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
    public const string BankBody = "[not stored: bank details]";
    public const string EhsBody = "[not stored: health and safety record]";

    private static readonly string[] PrivateSegments = ["payroll", "employee", "onboarding"];

    public static bool IsPrivate(PathString path) =>
        (path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => PrivateSegments.Any(name => segment.StartsWith(name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Finance addresses with a part that starts with "bank-" carry account numbers, payment files or statements. Neither log keeps
    /// their bodies: hiding fields by name is not enough, because a file is one long text and a body that was cut off cannot be read.
    /// </summary>
    public static bool IsBank(PathString path)
    {
        var parts = (path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Contains("finance-ledger", StringComparer.OrdinalIgnoreCase) && parts.Any(part => part.StartsWith("bank-", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// EHS records can say who was hurt and how, in any text field, so neither log keeps their bodies. Only the lists and rules,
    /// which name nobody, are kept: their entries show who changed what.
    /// </summary>
    public static bool IsEhs(PathString path)
    {
        var parts = (path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        var at = Array.FindIndex(parts, part => part.Equals("ehs", StringComparison.OrdinalIgnoreCase));
        return at >= 0 && !(at + 1 < parts.Length && (parts[at + 1].Equals("lists", StringComparison.OrdinalIgnoreCase) || parts[at + 1].Equals("rules", StringComparison.OrdinalIgnoreCase)));
    }

    public static string Body(PathString path, string contentType, string body)
    {
        if (string.IsNullOrEmpty(body)) return body;
        if (IsBank(path)) return BankBody;
        if (IsPrivate(path)) return PrivateBody;
        if (IsEhs(path)) return EhsBody;
        if (!ErrorLogRequestSnapshot.IsText(contentType)) return NonTextBody;
        return contentType.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? ErrorLogRequestSnapshot.RedactPairs(body)
            : ErrorLogRequestSnapshot.RedactJson(body);
    }

    public static string Query(QueryString query) =>
        query.HasValue ? "?" + ErrorLogRequestSnapshot.RedactPairs(query.Value!.TrimStart('?')) : string.Empty;
}

using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The tax codes of a company and their dated rates. They come from the country pack or from a person, and count only after another
/// person approved them. A new country needs a new pack and no code. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceTaxCodes(ApplicationDbContext db)
{
    public const string Notice = "Preview, not checked by a tax adviser";

    public async Task<Result<List<FinanceTaxCodeDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var codes = await db.FinanceTaxCodes.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId).ToListAsync();
        return codes.OrderBy(item => item.Kind).ThenBy(item => item.Code, StringComparer.Ordinal).ThenByDescending(item => item.Version).Select(item => new FinanceTaxCodeDto
        {
            Id = item.Id, Code = item.Code, Version = item.Version, Name = item.Name, Kind = item.Kind, Treatment = item.Treatment, Recovery = item.Recovery, Parts = item.Parts,
            Return = item.Return, YearlyThreshold = item.YearlyThreshold, FromDate = item.FromDate, ToDate = item.ToDate, Source = item.Source, SourceDate = item.SourceDate,
            Note = item.Note, Pack = item.Pack, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}",
            DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecisionReason = item.DecisionReason,
        }).ToList();
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceTaxCodeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceTaxCode, actor, companyId, async () =>
        {
            var code = request.Code?.Trim().ToUpperInvariant();
            var made = new FinanceTaxCode
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Code = code, Name = request.Name?.Trim(), Kind = request.Kind, Treatment = request.Treatment, Recovery = request.Recovery,
                Parts = request.Parts ?? [], Return = Text(request.Return), YearlyThreshold = request.YearlyThreshold, FromDate = request.FromDate, ToDate = request.ToDate,
                Source = request.Source?.Trim(), SourceDate = request.SourceDate, Note = Text(request.Note), CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            if (Wrong(made) is { } wrong) return Error.Validation("FinanceLedger.TaxCode", wrong);
            var versions = await db.FinanceTaxCodes.AsNoTracking().Where(item => item.CompanyId == companyId && item.Code == code).ToListAsync();
            if (versions.Any(item => item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.TaxCodeWaiting", "A version of this tax code is already waiting for approval. Decide it first.");
            if (versions.Any(item => item.Status == FinanceDecision.Approved && item.Kind != made.Kind))
                return Error.Conflict("FinanceLedger.TaxCode", "This code is already used for another kind of tax. Choose another code.");
            var returns = (await Pack(db, companyId))?.Returns.Select(item => item.Key).ToList() ?? [];
            if (made.Return is not null && !returns.Contains(made.Return)) return Error.Validation("FinanceLedger.TaxReturn", "Choose a return from the country pack, or none.");
            made.Version = versions.Select(item => item.Version).DefaultIfEmpty(0).Max() + 1;
            db.FinanceTaxCodes.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceTaxCode : PermissionKeys.CanRejectFinanceTaxCode, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var code = await db.FinanceTaxCodes.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (code is null) return Error.NotFound("FinanceLedger.TaxCode", "The tax code was not found.");
            if (code.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This tax code is already decided.");
            if (decision == FinanceDecision.Approved && code.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a tax code you entered.");
            // A filed month must keep the rate it was filed with.
            if (decision == FinanceDecision.Approved && code.Return is not null && await db.FinanceTaxReturns.AnyAsync(item => item.CompanyId == companyId && item.Return == code.Return
                    && item.Status == FinanceDecision.Approved && item.ToDate >= code.FromDate && db.FinanceTaxLines.Any(line => line.Code.CompanyId == companyId && line.Code.Code == code.Code)))
                return Error.Conflict("FinanceLedger.TaxFiled", "It starts inside a period whose return is approved. Enter it from a later day.");
            (code.Status, code.DecidedAt, code.DecidedById, code.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            if (decision == FinanceDecision.Approved) await FinanceEvents.TryWaitingNow(db, companyId);
            return code.Id;
        });

    /// <summary>Why a code can never work, or null when it can.</summary>
    public static string Wrong(FinanceTaxCode code)
    {
        if (string.IsNullOrEmpty(code.Code) || code.Code.Length > 40 || !code.Code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-')) return "Enter a code of up to 40 letters, digits or dashes.";
        if (string.IsNullOrEmpty(code.Name) || code.Name.Length > 120) return "Enter a name, within 120 characters.";
        if (!Enum.IsDefined(code.Kind) || !Enum.IsDefined(code.Treatment) || !Enum.IsDefined(code.Recovery)) return "Choose what the code is for.";
        if (string.IsNullOrEmpty(code.Source) || code.Source.Length > 500) return "Name the law or notice it comes from, within 500 characters.";
        if (code.Note?.Length > 500) return "Keep the note within 500 characters.";
        if (code.FromDate.Year is < 2000 or > 2100 || code.SourceDate.Year is < 2000 or > 2100) return "Choose the day it starts and the day the source was read.";
        if (code.ToDate < code.FromDate) return "Its last day cannot be before its first day.";
        if (code.YearlyThreshold is < 0 || code.YearlyThreshold is not null && code.Kind != FinanceTaxKind.WithheldFromSupplier) return "Only tax kept back from suppliers has a yearly threshold.";
        if (code.Parts.Count is < 1 or > 12) return "A code has from 1 to 12 taxes or levies.";
        var seen = new HashSet<string>();
        foreach (var part in code.Parts)
        {
            if (string.IsNullOrWhiteSpace(part.Name) || part.Name.Length > 60 || seen.Contains(part.Name)) return "Give every tax or levy its own name, within 60 characters.";
            if (part.Rate is < 0 or > 100 || part.Rate is { } rate && decimal.Round(rate, 4) != rate) return $"Enter a rate for {part.Name} from 0 to 100, with at most 4 decimals.";
            if (part.Rate is null && code.Kind != FinanceTaxKind.Import) return $"Enter the rate of {part.Name}. Only a tax on imports can come from an assessment alone.";
            if (code.Treatment != FinanceTaxTreatment.Taxable && part.Rate != 0) return "An exempt or zero-rated code has a rate of 0.";
            if (code.Kind == FinanceTaxKind.Profit && (part.On ?? []).Count > 0) return "A tax on profit is not added on top of another one.";
            if ((part.On ?? []).Any(name => !seen.Contains(name))) return $"{part.Name} can only be worked out on taxes listed before it.";
            seen.Add(part.Name);
        }
        return null;
    }

    /// <summary>The version approved for a day, or why there is none.</summary>
    internal static async Task<Result<FinanceTaxCode>> On(ApplicationDbContext db, Guid companyId, string code, DateOnly date)
    {
        var found = await db.FinanceTaxCodes.AsNoTracking().Where(item => item.CompanyId == companyId && item.Code == code && item.Status == FinanceDecision.Approved && item.FromDate <= date)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefaultAsync();
        if (found is null) return Error.Conflict("FinanceLedger.TaxCode", $"There is no approved tax code {code} for {date:d MMMM yyyy}.");
        return found.ToDate < date ? Error.Conflict("FinanceLedger.TaxCode", $"Tax code {code} ended on {found.ToDate:d MMMM yyyy}. Enter a new version if the law was extended.") : found;
    }

    /// <summary>The tax rules of the country pack a company uses.</summary>
    internal static async Task<FinancePackTaxDto> Pack(ApplicationDbContext db, Guid companyId)
    {
        var used = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new { item.CountryPack, item.CountryPackVersion }).SingleAsync();
        return FinancePacks.Find(used.CountryPack, used.CountryPackVersion)?.Tax;
    }

    /// <summary>Codes of a pack that the company does not have, or whose version from an earlier pack changed. They wait for approval, also in a practice company.</summary>
    internal static async Task<List<FinanceTaxCode>> FromPack(ApplicationDbContext db, Guid companyId, FinancePackDto pack, Guid actor)
    {
        var known = (await db.FinanceTaxCodes.AsNoTracking().Where(item => item.CompanyId == companyId).ToListAsync()).GroupBy(item => item.Code).ToDictionary(group => group.Key, group => group.ToList());
        var added = new List<FinanceTaxCode>();
        foreach (var item in pack.Tax?.Codes ?? [])
        {
            var made = Made(companyId, pack, item, actor);
            if (known.TryGetValue(item.Code, out var versions))
            {
                // One a person entered, or one that waits, stays as it is.
                var last = versions.MaxBy(version => version.Version);
                if (last.Status == FinanceDecision.AwaitingApproval || last.Pack is null || last.Pack == made.Pack || Same(last, made)) continue;
                made.Version = last.Version + 1;
            }
            added.Add(made);
        }
        return added;
    }

    internal static FinanceTaxCode Made(Guid companyId, FinancePackDto pack, FinancePackTaxCodeDto item, Guid actor) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, Code = item.Code, Version = 1, Name = item.Name, Kind = item.Kind, Treatment = item.Treatment, Recovery = item.Recovery, Parts = item.Parts,
        Return = item.Return, YearlyThreshold = item.YearlyThreshold, FromDate = item.From, ToDate = item.To, Source = item.Source, SourceDate = item.Checked, Note = item.Note,
        Pack = $"{pack.Key}-v{pack.Version}", CreatedAt = DateTime.UtcNow, CreatedById = actor,
    };

    private static bool Same(FinanceTaxCode left, FinanceTaxCode right) =>
        System.Text.Json.JsonSerializer.Serialize(left.Parts) == System.Text.Json.JsonSerializer.Serialize(right.Parts)
        && (left.Name, left.Kind, left.Treatment, left.Recovery, left.Return, left.YearlyThreshold, left.FromDate, left.ToDate, left.Source, left.Note)
        == (right.Name, right.Kind, right.Treatment, right.Recovery, right.Return, right.YearlyThreshold, right.FromDate, right.ToDate, right.Source, right.Note);

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

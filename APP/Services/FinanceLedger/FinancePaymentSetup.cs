using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What a company chooses about its payments: the safeguards, and the file each bank reads. Every change is a new version that
/// takes two people; the one in use stays until then. See docs/finance-ledger.md.
/// </summary>
public sealed class FinancePaymentSetup(ApplicationDbContext db)
{
    private static readonly Error NoVersion = Error.NotFound("FinanceLedger.Setup", "This change was not found.");
    private static readonly Error Waiting = Error.Conflict("FinanceLedger.SetupWaiting", "Another change already waits for approval. Decide that one first.");

    /// <summary>What counts for a company now.</summary>
    internal static async Task<FinancePaymentSettings> Settings(ApplicationDbContext db, Guid companyId) =>
        await db.FinancePaymentSettings.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.DecidedAt).FirstOrDefaultAsync() ?? new FinancePaymentSettings();

    /// <summary>The file set-up of a bank account in use, or null for the standard files.</summary>
    internal static Task<FinancePaymentFileSetup> File(ApplicationDbContext db, Guid bankAccountId) =>
        db.FinancePaymentFileSetups.AsNoTracking().Where(item => item.BankAccountId == bankAccountId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.DecidedAt).FirstOrDefaultAsync();

    public async Task<Result<FinancePaymentSettingsDto>> Read(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var now = await Settings(db, companyId);
        var versions = await db.FinancePaymentSettings.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(50).ToListAsync();
        var approved = await db.FinancePaymentSettings.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.DecidedAt).ToListAsync();
        FinancePaymentSettings Before(FinancePaymentSettings version) => approved.FirstOrDefault(item => item.Id != version.Id && (version.DecidedAt is null || item.DecidedAt < version.DecidedAt)) ?? new();
        return Chosen(now, new FinancePaymentSettingsDto
        {
            Versions = versions.Select(item => Chosen(item, new FinancePaymentSettingsVersionDto
            {
                Id = item.Id, Status = item.Status, IsInUse = item.Id == now.Id, CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", CreatedAt = item.CreatedAt,
                DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason, Before = Chosen(Before(item), new FinancePaymentChoicesDto()),
            })).ToList(),
        });
    }

    private static T Chosen<T>(IFinancePaymentChoices from, T to) where T : IFinancePaymentChoices
    {
        to.NewBankDetailDays = from.NewBankDetailDays;
        to.NewBankDetailWarningDays = from.NewBankDetailWarningDays;
        to.RateDifferencePercent = from.RateDifferencePercent;
        to.MatchDaysBefore = from.MatchDaysBefore;
        to.MatchDaysAfter = from.MatchDaysAfter;
        to.ForecastWeeks = from.ForecastWeeks;
        to.ReconciledWithinDays = from.ReconciledWithinDays;
        (to.ReceiptsNeedApproval, to.TransfersNeedApproval, to.ApproverMayConfirm) = (from.ReceiptsNeedApproval, from.TransfersNeedApproval, from.ApproverMayConfirm);
        return to;
    }

    private static bool Same(IFinancePaymentChoices one, IFinancePaymentChoices other) => FinancePaymentSettings.Limits.All(item => item.Value(one) == item.Value(other))
        && (one.ReceiptsNeedApproval, one.TransfersNeedApproval, one.ApproverMayConfirm) == (other.ReceiptsNeedApproval, other.TransfersNeedApproval, other.ApproverMayConfirm);

    public Task<Result<Guid>> Ask(Guid companyId, AskFinancePaymentSettingsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinancePaymentSettings, actor, companyId, async () =>
        {
            foreach (var limit in FinancePaymentSettings.Limits)
                if (limit.Value(request) < limit.Least || limit.Value(request) > limit.Most) return Error.Validation("FinanceLedger.SettingRange", $"{limit.Words}: choose from {limit.Least} to {limit.Most}.");
            if (await db.FinancePaymentSettings.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval)) return Waiting;
            if (Same(await Settings(db, companyId), request)) return Error.Validation("FinanceLedger.Setup", "Nothing is different from what counts now.");
            var asked = Chosen(request, new FinancePaymentSettings { Id = Guid.NewGuid(), CompanyId = companyId, CreatedAt = DateTime.UtcNow, CreatedById = actor });
            db.FinancePaymentSettings.Add(asked);
            await db.SaveChangesAsync();
            return asked.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinancePaymentSettings : PermissionKeys.CanRejectFinancePaymentSettings, actor, companyId, async () =>
        {
            var asked = await db.FinancePaymentSettings.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (asked is null) return NoVersion;
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (Undecidable(asked.Status, asked.CreatedById, decision, reason, actor) is { } refused) return refused;
            (asked.Status, asked.DecidedAt, asked.DecidedById, asked.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Why a waiting record cannot be decided this way by this person, or null when it can.</summary>
    internal static Error Undecidable(FinanceDecision status, Guid createdBy, FinanceDecision decision, string reason, Guid actor)
    {
        if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
        if (status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This is already decided.");
        return decision == FinanceDecision.Approved && createdBy == actor ? Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve what you entered.") : null;
    }

    /// <summary>The file set-ups of one bank account, newest first.</summary>
    public async Task<Result<List<FinancePaymentFileSetupDto>>> Files(Guid companyId, Guid bankAccountId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (!await db.FinanceBankAccounts.AnyAsync(item => item.Id == bankAccountId && item.CompanyId == companyId)) return FinanceBankAccounts.NoBank;
        var now = await File(db, bankAccountId);
        var setups = await db.FinancePaymentFileSetups.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.BankAccountId == bankAccountId).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(50).ToListAsync();
        return setups.Select(item => new FinancePaymentFileSetupDto
        {
            Id = item.Id, Format = item.Format, Columns = item.Columns, Separator = item.Separator, DateFormat = item.DateFormat, HasHeadings = item.HasHeadings, MessageVersion = item.MessageVersion, Example = FinancePaymentFiles.Example(item), Status = item.Status, IsInUse = item.Id == now?.Id,
            CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", CreatedAt = item.CreatedAt, DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
        }).ToList();
    }

    public Task<Result<Guid>> AskFile(Guid companyId, Guid bankAccountId, AskFinancePaymentFileSetupRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinancePaymentFileSetup, actor, companyId, async () =>
        {
            var bank = await FinanceBankAccounts.InUse(db, companyId, bankAccountId);
            if (bank.IsFailure) return bank.Error;
            if (FinancePaymentFiles.Wrong(request) is { } wrong) return wrong;
            if (await db.FinancePaymentFileSetups.AnyAsync(item => item.BankAccountId == bankAccountId && item.Status == FinanceDecision.AwaitingApproval)) return Waiting;
            var csv = request.Format == FinancePaymentFileFormat.Csv;
            var asked = new FinancePaymentFileSetup
            {
                Id = Guid.NewGuid(), CompanyId = companyId, BankAccountId = bankAccountId, Format = request.Format, Columns = csv ? request.Columns.Select(item => new FinancePaymentFileColumn { Field = item.Field, Heading = item.Heading.Trim() }).ToList() : [],
                Separator = csv ? request.Separator : null, DateFormat = csv ? request.DateFormat : null, HasHeadings = csv && request.HasHeadings, MessageVersion = csv ? null : request.MessageVersion, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinancePaymentFileSetups.Add(asked);
            await db.SaveChangesAsync();
            return asked.Id;
        });

    public Task<Result<Guid>> DecideFile(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinancePaymentFileSetup : PermissionKeys.CanRejectFinancePaymentFileSetup, actor, companyId, async () =>
        {
            var asked = await db.FinancePaymentFileSetups.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (asked is null) return NoVersion;
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (Undecidable(asked.Status, asked.CreatedById, decision, reason, actor) is { } refused) return refused;
            (asked.Status, asked.DecidedAt, asked.DecidedById, asked.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });
}

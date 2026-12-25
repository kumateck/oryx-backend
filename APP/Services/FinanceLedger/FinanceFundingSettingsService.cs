using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>What a company sets for itself about loans and trade credit. One person prepares a version, another approves it.</summary>
public sealed class FinanceFundingSettingsService(ApplicationDbContext db)
{
    /// <summary>The newest approved version, or the safe defaults.</summary>
    internal static async Task<FinanceFundingSetting> Current(ApplicationDbContext db, Guid companyId) =>
        await db.FinanceFundingSettings.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.Version).FirstOrDefaultAsync() ?? FinanceFundingSetting.Default;

    public async Task<Result<FinanceFundingSettingsDto>> Read(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var now = await Current(db, companyId);
        return new FinanceFundingSettingsDto
        {
            DueSoonDays = now.DueSoonDays, InterestCheckPercent = now.InterestCheckPercent, RateCheckPercent = now.RateCheckPercent,
            Versions = await db.FinanceFundingSettings.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.Version).Select(item => new FinanceFundingSettingDto
            {
                Id = item.Id, Version = item.Version, DueSoonDays = item.DueSoonDays, InterestCheckPercent = item.InterestCheckPercent, RateCheckPercent = item.RateCheckPercent, Reason = item.Reason, Status = item.Status,
                CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
            }).ToListAsync(),
        };
    }

    public Task<Result<Guid>> Prepare(Guid companyId, FinanceFundingSettingRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceFundingSettings, actor, companyId, async () =>
        {
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (request.DueSoonDays is < 1 or > 366) return Error.Validation("FinanceLedger.FundingSettings", "Show dates from 1 to 366 days ahead.");
            if (request.InterestCheckPercent is < 0 or > 100 || request.RateCheckPercent is < 0 or > 100 || decimal.Round(request.InterestCheckPercent, 4) != request.InterestCheckPercent || decimal.Round(request.RateCheckPercent, 4) != request.RateCheckPercent)
                return Error.Validation("FinanceLedger.FundingSettings", "Enter percentages from 0 to 100 with at most 4 decimals.");
            if (await db.FinanceFundingSettings.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.FundingSettings", "New settings already wait for approval. Decide them first.");
            var made = new FinanceFundingSetting
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Version = (await db.FinanceFundingSettings.Where(item => item.CompanyId == companyId).MaxAsync(item => (int?)item.Version) ?? 0) + 1, DueSoonDays = request.DueSoonDays,
                InterestCheckPercent = request.InterestCheckPercent, RateCheckPercent = request.RateCheckPercent, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceFundingSettings.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceFundingSettings : PermissionKeys.CanRejectFinanceFundingSettings, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var setting = await db.FinanceFundingSettings.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (setting is null) return Error.NotFound("FinanceLedger.FundingSettings", "The settings were not found.");
            if (setting.Status != FinanceDecision.AwaitingApproval) return Decided;
            // Settings are a safeguard, so changing them always needs two people.
            if (decision == FinanceDecision.Approved && setting.CreatedById == actor) return OwnWork;
            (setting.Status, setting.DecidedAt, setting.DecidedById, setting.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return setting.Id;
        });
}

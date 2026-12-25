using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The accounts of the combined statements, what the companies' accounts are matched to, and the entries of the group's own book.</summary>
public sealed class FinanceGroupAccounts(ApplicationDbContext db)
{
    public async Task<Result<List<FinanceGroupAccountDto>>> List(Guid groupId, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        return await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == groupId).OrderBy(item => item.Number)
            .Select(item => new FinanceGroupAccountDto { Id = item.Id, Number = item.Number, Name = item.Name, Type = item.Type, Place = item.Place, Version = item.Version }).ToListAsync();
    }

    public Task<Result<Guid>> Create(Guid groupId, CreateFinanceGroupAccountRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanCreateFinanceGroupAccount, actor, groupId, async () =>
        {
            string number = request.Number?.Trim(), name = request.Name?.Trim();
            if (string.IsNullOrEmpty(number) || number.Length > 20 || !number.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.'))
                return Error.Validation("FinanceLedger.AccountNumber", "Enter an account number of up to 20 letters, digits, dots or dashes.");
            if (string.IsNullOrEmpty(name) || name.Length > 200) return NameNeeded;
            if (!Enum.IsDefined(request.Type)) return Error.Validation("FinanceLedger.AccountType", "Choose the account type.");
            if (FinanceStatementGroups.Refused(request.Type, request.Place) is { } refused) return refused;
            if (await db.FinanceGroupAccounts.AnyAsync(item => item.GroupId == groupId && item.Number == number)) return Error.Conflict("FinanceLedger.AccountNumber", $"Account {number} already exists.");
            var account = new FinanceGroupAccount { Id = Guid.NewGuid(), GroupId = groupId, Number = number, Name = name, Type = request.Type, Place = request.Place, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceGroupAccounts.Add(account);
            await db.SaveChangesAsync();
            return account.Id;
        });

    public Task<Result<Guid>> Edit(Guid groupId, Guid id, EditFinanceGroupAccountRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanEditFinanceGroupAccount, actor, groupId, async () =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 200) return NameNeeded;
            var account = await db.FinanceGroupAccounts.FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId);
            if (account is null) return FinanceLedgerSetupService.NoAccount;
            if (account.Version != request.Version) return FinanceGroupAccess.Changed;
            if (FinanceStatementGroups.Refused(account.Type, request.Place) is { } refused) return refused;
            (account.Name, account.Place, account.UpdatedAt, account.UpdatedById) = (name, request.Place, DateTime.UtcNow, actor);
            account.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    private static readonly Error NameNeeded = Error.Validation("FinanceLedger.AccountName", "Enter the account name, within 200 characters.");

    public async Task<Result<List<FinanceGroupAccountMatchDto>>> Matches(Guid groupId, Guid companyId, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        if (await FinanceGroupAccess.GroupOf(db, companyId) != groupId || !await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var targets = await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == groupId).ToDictionaryAsync(item => (item.Number, item.Type), item => (Guid?)item.Id);
        var matched = await db.FinanceGroupAccountMatches.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.AccountId, item => (Guid?)item.GroupAccountId);
        // A closed account still has its history in the figures.
        return (await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Number).ToListAsync()).Select(item => new FinanceGroupAccountMatchDto
        {
            AccountId = item.Id, Number = item.Number, Name = item.Name, Type = item.Type, GroupAccountId = matched.GetValueOrDefault(item.Id),
            SuggestedId = matched.ContainsKey(item.Id) ? null : targets.GetValueOrDefault((item.Number, item.Type)),
        }).ToList();
    }

    public Task<Result<int>> SetMatches(Guid groupId, Guid companyId, SetFinanceGroupAccountMatchesRequest request, Guid actor) =>
        FinanceGroupAccess.Write<int>(db, PermissionKeys.CanEditFinanceGroupAccountMatches, actor, groupId, async () =>
        {
            if (await FinanceGroupAccess.GroupOf(db, companyId) != groupId || !await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
            var wanted = request.Matches ?? [];
            if (wanted.Count == 0 || wanted.DistinctBy(item => item.AccountId).Count() != wanted.Count) return Error.Validation("FinanceLedger.Match", "Choose one group account for each account.");
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Id);
            var targets = await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == groupId).ToDictionaryAsync(item => item.Id);
            var known = await db.FinanceGroupAccountMatches.Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.AccountId);
            foreach (var item in wanted)
            {
                if (!accounts.TryGetValue(item.AccountId, out var account) || !targets.TryGetValue(item.GroupAccountId, out var target)) return Error.Validation("FinanceLedger.Match", "Choose accounts from the lists.");
                if (account.Type != target.Type) return Error.Validation("FinanceLedger.Match", $"{account.Number} {account.Name} and {target.Number} {target.Name} are not of the same type.");
                if (!known.TryGetValue(account.Id, out var match)) db.FinanceGroupAccountMatches.Add(match = new() { Id = Guid.NewGuid(), GroupId = groupId, CompanyId = companyId, AccountId = account.Id });
                (match.GroupAccountId, match.UpdatedAt, match.UpdatedById) = (target.Id, DateTime.UtcNow, actor);
            }
            await db.SaveChangesAsync();
            return wanted.Count;
        });

    // ---- The group's own book ----

    public static string Label(FinanceGroupLine line) => line switch
    {
        FinanceGroupLine.Goodwill => "Goodwill", FinanceGroupLine.EarlierResults => "Results of earlier periods", FinanceGroupLine.OwnershipChanges => "Changes in ownership",
        FinanceGroupLine.TranslationReserve => "Translation reserve", FinanceGroupLine.OutsideOwners => "Share of outside owners", FinanceGroupLine.OutsideShareOfProfit => "Outside owners",
        FinanceGroupLine.ExchangeBetweenCompanies => "Exchange differences between group companies", _ => "Gain on buying a company below its net assets",
    };

    public async Task<Result<Paginateable<List<FinanceGroupEntryDto>>>> Entries(Guid groupId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var rows = await FinanceLedgerPages.Of(db.FinanceGroupEntries.AsNoTracking().Include(item => item.Company).Include(item => item.CreatedBy).Include(item => item.DecidedBy)
            .Where(item => item.GroupId == groupId && (status == null || item.Status == status)).OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var accounts = await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == groupId).ToDictionaryAsync(item => item.Id);
        var open = await FinanceGroupAccess.Companies(db, actor);
        return new Paginateable<List<FinanceGroupEntryDto>>
        {
            PageIndex = rows.PageIndex, PageCount = rows.PageCount, TotalRecordCount = rows.TotalRecordCount, NumberOfPagesToShow = rows.NumberOfPagesToShow, StartPageIndex = rows.StartPageIndex, StopPageIndex = rows.StopPageIndex,
            Data = rows.Data.Select(item => new FinanceGroupEntryDto
            {
                Id = item.Id, Number = item.Number, Date = item.Date, Reason = item.Reason, Status = item.Status, Total = item.Lines.Sum(line => line.Debit), CreatedById = item.CreatedById,
                Company = item.CompanyId is not { } company ? null : open.Contains(company) ? item.Company.LegalName : FinanceGroupAccess.Hidden,
                CreatedBy = FinanceGroupAccess.Name(item.CreatedBy), DecidedBy = FinanceGroupAccess.Name(item.DecidedBy), DecisionReason = item.DecisionReason,
                Lines = item.Lines.Select(line => new FinanceGroupEntryLineDto
                {
                    Number = line.GroupAccountId is { } id ? accounts[id].Number : null, Label = line.GroupAccountId is { } account ? accounts[account].Name : Label(line.Line!.Value), Debit = line.Debit, Credit = line.Credit,
                }).ToList(),
            }).ToList(),
        };
    }

    public Task<Result<Guid>> CreateEntry(Guid groupId, CreateFinanceGroupEntryRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanCreateFinanceGroupEntry, actor, groupId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceGroupEntries.Where(item => item.GroupId == groupId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var lines = request.Lines ?? [];
            var decimals = await db.FinanceGroups.Where(item => item.Id == groupId).Select(item => item.Decimals).SingleAsync();
            if (lines.Count is < 2 or > 100) return Error.Validation("FinanceLedger.Lines", "A group entry has from 2 to 100 lines.");
            if (lines.Any(line => line.Debit < 0 || line.Credit < 0 || line.Debit > 0 == line.Credit > 0 || line.Debit + line.Credit > 1_000_000_000_000_000m || decimal.Round(line.Debit + line.Credit, decimals) != line.Debit + line.Credit))
                return Error.Validation("FinanceLedger.Amount", $"Every line needs one amount above zero with at most {decimals} decimals, on the debit or the credit side.");
            if (lines.Any(line => line.GroupAccountId is null == line.Line is null || line.Line is { } own && own is not (FinanceGroupLine.Goodwill or FinanceGroupLine.EarlierResults or FinanceGroupLine.OutsideOwners or FinanceGroupLine.TranslationReserve)))
                return Error.Validation("FinanceLedger.Account", "Choose a group account, goodwill, results of earlier periods, the translation reserve or the outside owners on every line.");
            var ids = lines.Select(line => line.GroupAccountId).OfType<Guid>().Distinct().ToList();
            if (await db.FinanceGroupAccounts.CountAsync(item => item.GroupId == groupId && ids.Contains(item.Id)) != ids.Count) return Error.Validation("FinanceLedger.Account", "Choose accounts of this group.");
            if (lines.Sum(line => line.Debit) != lines.Sum(line => line.Credit)) return Error.Validation("FinanceLedger.Balance", "The entry does not balance.");
            if (request.CompanyId is { } company && !(await FinanceGroupAccess.GroupOf(db, company) == groupId && await FinanceLedgerWork.IsMember(db, company, actor))) return FinanceLedgerWork.NoCompany;
            if (request.Date.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.Date", "Choose the date.");
            var entry = new FinanceGroupEntry { Id = Guid.NewGuid(), GroupId = groupId, RequestId = request.RequestId, Date = request.Date, Reason = reason, CompanyId = request.CompanyId, Lines = lines, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceGroupEntries.Add(entry);
            await db.SaveChangesAsync();
            return entry.Id;
        });

    public Task<Result<Guid>> DecideEntry(Guid groupId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceGroupEntry : PermissionKeys.CanRejectFinanceGroupEntry, actor, groupId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var entry = await db.FinanceGroupEntries.FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId);
            if (entry is null) return Error.NotFound("FinanceLedger.Entry", "The entry was not found.");
            if (entry.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This entry is already decided.");
            if (decision == FinanceDecision.Approved && entry.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve an entry you prepared.");
            if (decision == FinanceDecision.Approved)
            {
                var group = await db.FinanceGroups.SingleAsync(item => item.Id == groupId);
                entry.Number = ++group.LastEntryNumber;
            }
            (entry.Status, entry.DecidedAt, entry.DecidedById, entry.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return entry.Id;
        });
}

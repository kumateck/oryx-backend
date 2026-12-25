using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Groups, their companies, the shares owned, the people who see combined figures, and the group's rates. See docs/finance-ledger.md.</summary>
public sealed class FinanceGroups(ApplicationDbContext db, FinanceEvents events)
{
    private static readonly Error NoChange = Error.NotFound("FinanceLedger.Ownership", "The change in ownership was not found.");

    public async Task<List<FinanceGroupDto>> List(Guid actor)
    {
        var groups = await db.FinanceGroups.AsNoTracking().Include(item => item.Currency).Where(item => db.FinanceGroupMembers.Any(member => member.GroupId == item.Id && member.UserId == actor)).OrderBy(item => item.Name).ToListAsync();
        var ids = groups.Select(item => item.Id).ToList();
        var links = await db.FinanceGroupCompanies.AsNoTracking().Include(item => item.Company).ThenInclude(item => item.LedgerCurrency).Where(item => ids.Contains(item.GroupId)).ToListAsync();
        var changes = await db.FinanceOwnershipChanges.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => ids.Contains(item.GroupId)).OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).ToListAsync();
        var companies = links.Select(item => item.CompanyId).ToList();
        var unmatched = await db.FinanceAccounts.Where(item => companies.Contains(item.CompanyId) && item.ClosedAt == null && !db.FinanceGroupAccountMatches.Any(match => match.AccountId == item.Id))
            .GroupBy(item => item.CompanyId).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(item => item.Key, item => item.Count);
        var open = await FinanceGroupAccess.Companies(db, actor);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return groups.Select(group => new FinanceGroupDto
        {
            Id = group.Id, Name = group.Name, Currency = FinanceGroupAccess.Option(group.Currency), Version = group.Version,
            Practice = links.Where(item => item.GroupId == group.Id).All(item => item.Company.Kind == FinanceCompanyKind.Practice),
            Companies = links.Where(item => item.GroupId == group.Id).OrderByDescending(item => item.CompanyId == group.ParentCompanyId).ThenBy(item => item.Company.LegalName).Select(item =>
            {
                var own = changes.Where(change => change.CompanyId == item.CompanyId).ToList();
                return !open.Contains(item.CompanyId) ? new FinanceGroupCompanyDto { Name = FinanceGroupAccess.Hidden, IsParent = item.CompanyId == group.ParentCompanyId } : new FinanceGroupCompanyDto
                {
                    CompanyId = item.CompanyId, Name = item.Company.LegalName, IsParent = item.CompanyId == group.ParentCompanyId, LedgerCurrency = FinanceGroupAccess.Option(item.Company.LedgerCurrency),
                    UnmatchedAccounts = unmatched.GetValueOrDefault(item.CompanyId), Share = own.Any(change => change.Status == FinanceDecision.Approved) ? FinanceGroupAccess.ShareOn(own, today) : null,
                    Changes = own.Select(change => new FinanceOwnershipChangeDto
                    {
                        Id = change.Id, Date = change.Date, Share = change.Share, Price = change.Price, Cost = change.Cost, PostInBooks = change.PostInBooks, Reason = change.Reason, Status = change.Status,
                        CreatedById = change.CreatedById, CreatedBy = FinanceGroupAccess.Name(change.CreatedBy), DecidedBy = FinanceGroupAccess.Name(change.DecidedBy), DecisionReason = change.DecisionReason,
                    }).ToList(),
                };
            }).ToList(),
        }).ToList();
    }

    /// <summary>A group starts with its parent and the parent's accounts, so a new user has nothing to type in twice.</summary>
    public Task<Result<Guid>> Create(CreateFinanceGroupRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceGroup, actor, null, async () =>
        {
            var name = request.Name?.Trim();
            if (NameRefused(name) is { } refused) return refused;
            if (await db.FinanceGroups.AnyAsync(item => item.Name == name)) return Error.Conflict("FinanceLedger.GroupName", "A group with this name already exists.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the combined statements.");
            if (!await FinanceLedgerWork.IsMember(db, request.ParentCompanyId, actor)) return FinanceLedgerWork.NoCompany;
            if (await FinanceGroupAccess.GroupOf(db, request.ParentCompanyId) is not null) return Taken;
            if (await BooksRefused(request.ParentCompanyId, request.Date) is { } outside) return outside;
            var now = DateTime.UtcNow;
            var group = new FinanceGroup { Id = Guid.NewGuid(), Name = name, CurrencyId = request.CurrencyId, ParentCompanyId = request.ParentCompanyId, CreatedAt = now, CreatedById = actor };
            db.FinanceGroups.Add(group);
            db.FinanceGroupMembers.Add(new() { Id = Guid.NewGuid(), GroupId = group.Id, UserId = actor, CreatedAt = now, CreatedById = actor });
            db.FinanceGroupCompanies.Add(new() { Id = Guid.NewGuid(), GroupId = group.Id, CompanyId = request.ParentCompanyId, CreatedAt = now, CreatedById = actor });
            await db.SaveChangesAsync();
            db.FinanceOwnershipChanges.Add(new()
            {
                Id = Guid.NewGuid(), GroupId = group.Id, CompanyId = request.ParentCompanyId, Date = request.Date, Share = 100, Reason = "The parent of the group", Status = FinanceDecision.Approved,
                CreatedAt = now, CreatedById = actor, DecidedAt = now,
            });
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == request.ParentCompanyId && item.ClosedAt == null && (item.Group != null || item.Type == FinanceAccountType.Equity)).ToListAsync();
            foreach (var account in accounts)
            {
                var place = account.Type == FinanceAccountType.Equity ? FinanceStatementGroup.Equity : account.Group!.Value;
                if (!FinanceStatementGroups.Fits(account.Type, place)) continue;
                db.FinanceGroupAccounts.Add(new() { Id = Guid.NewGuid(), GroupId = group.Id, Number = account.Number, Name = account.Name, Type = account.Type, Place = place, CreatedAt = now, CreatedById = actor });
            }
            await db.SaveChangesAsync();
            await MatchSame(group.Id, request.ParentCompanyId, actor);
            return group.Id;
        });

    public Task<Result<Guid>> Edit(Guid groupId, EditFinanceGroupRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanEditFinanceGroupSettings, actor, groupId, async () =>
        {
            var name = request.Name?.Trim();
            if (NameRefused(name) is { } refused) return refused;
            var group = await db.FinanceGroups.SingleAsync(item => item.Id == groupId);
            if (group.Version != request.Version) return FinanceGroupAccess.Changed;
            if (await db.FinanceGroups.AnyAsync(item => item.Id != groupId && item.Name == name)) return Error.Conflict("FinanceLedger.GroupName", "A group with this name already exists.");
            (group.Name, group.Version) = (name, group.Version + 1);
            await db.SaveChangesAsync();
            return groupId;
        });

    public async Task<Result<List<FinanceMemberDto>>> People(Guid groupId, string searchQuery, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var search = searchQuery?.Trim().ToLower() ?? "";
        return await db.Users.AsNoTracking().Select(user => new { user.Id, user.FirstName, user.LastName, user.IsDisabled, IsMember = db.FinanceGroupMembers.Any(member => member.GroupId == groupId && member.UserId == user.Id) })
            .Where(user => user.IsMember || !user.IsDisabled && (user.FirstName + " " + user.LastName).ToLower().Contains(search))
            .OrderByDescending(user => user.IsMember).ThenBy(user => user.FirstName).ThenBy(user => user.LastName).Take(200)
            .Select(user => new FinanceMemberDto { UserId = user.Id, Name = user.FirstName + " " + user.LastName, IsMember = user.IsMember }).ToListAsync();
    }

    public Task<Result<int>> SetPeople(Guid groupId, SetFinanceMembersRequest request, Guid actor) =>
        FinanceGroupAccess.Write<int>(db, PermissionKeys.CanAssignFinanceGroupAccess, actor, groupId, async () =>
        {
            var wanted = (request.UserIds ?? []).ToHashSet();
            if (!wanted.Contains(actor)) return Error.Validation("FinanceLedger.Members", "You cannot remove your own access. Ask another person who may assign access.");
            var current = await db.FinanceGroupMembers.Where(item => item.GroupId == groupId).ToListAsync();
            var added = wanted.Except(current.Select(item => item.UserId)).ToList();
            if (await db.Users.CountAsync(user => added.Contains(user.Id) && !user.IsDisabled) != added.Count) return Error.Validation("FinanceLedger.Members", "A chosen person no longer has an active account.");
            db.FinanceGroupMembers.RemoveRange(current.Where(item => !wanted.Contains(item.UserId)));
            db.FinanceGroupMembers.AddRange(added.Select(user => new FinanceGroupMember { Id = Guid.NewGuid(), GroupId = groupId, UserId = user, CreatedAt = DateTime.UtcNow, CreatedById = actor }));
            await db.SaveChangesAsync();
            return wanted.Count;
        });

    /// <summary>Brings a company into the group and matches the accounts that have the same number and type. It has no share yet, so no figure changes.</summary>
    public Task<Result<Guid>> AddCompany(Guid groupId, AddFinanceGroupCompanyRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanAddFinanceGroupCompany, actor, groupId, async () =>
        {
            if (!await FinanceLedgerWork.IsMember(db, request.CompanyId, actor)) return FinanceLedgerWork.NoCompany;
            if (await FinanceGroupAccess.GroupOf(db, request.CompanyId) is not null) return Taken;
            db.FinanceGroupCompanies.Add(new() { Id = Guid.NewGuid(), GroupId = groupId, CompanyId = request.CompanyId, CreatedAt = DateTime.UtcNow, CreatedById = actor });
            await db.SaveChangesAsync();
            await MatchSame(groupId, request.CompanyId, actor);
            return request.CompanyId;
        });

    private async Task MatchSame(Guid groupId, Guid companyId, Guid actor)
    {
        var targets = await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == groupId).ToDictionaryAsync(item => (item.Number, item.Type), item => item.Id);
        foreach (var account in await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && !db.FinanceGroupAccountMatches.Any(match => match.AccountId == item.Id)).ToListAsync())
            if (targets.TryGetValue((account.Number, account.Type), out var target))
                db.FinanceGroupAccountMatches.Add(new() { Id = Guid.NewGuid(), GroupId = groupId, CompanyId = companyId, AccountId = account.Id, GroupAccountId = target, UpdatedAt = DateTime.UtcNow, UpdatedById = actor });
        await db.SaveChangesAsync();
    }

    // ---- Ownership ----

    public Task<Result<Guid>> CreateChange(Guid groupId, CreateFinanceOwnershipChangeRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanCreateFinanceGroupOwnership, actor, groupId, async () =>
        {
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var change = new FinanceOwnershipChange
            {
                Id = Guid.NewGuid(), GroupId = groupId, CompanyId = request.CompanyId, Date = request.Date, Share = request.Share, Price = request.Price, PostInBooks = request.PostInBooks, Reason = reason,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            if (await ChangeRefused(change, actor) is { } wrong) return wrong;
            if (await db.FinanceOwnershipChanges.AnyAsync(item => item.CompanyId == change.CompanyId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.OwnershipWaiting", "Another change for this company waits for approval. Decide it first.");
            db.FinanceOwnershipChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    public Task<Result<Guid>> DecideChange(Guid groupId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceGroupOwnership : PermissionKeys.CanRejectFinanceGroupOwnership, actor, groupId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var change = await db.FinanceOwnershipChanges.FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId);
            if (change is null || !await FinanceLedgerWork.IsMember(db, change.CompanyId, actor)) return NoChange;
            if (change.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This change is already decided.");
            if (decision == FinanceDecision.Approved)
            {
                if (change.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a change you entered.");
                if (await ChangeRefused(change, actor) is { } wrong) return wrong;
                var parent = await db.FinanceGroups.Where(item => item.Id == groupId).Select(item => item.ParentCompany).SingleAsync();
                var earlier = await Approved(change.CompanyId);
                var (before, cost) = (FinanceGroupAccess.ShareOn(earlier, change.Date), earlier.Sum(item => item.Cost));
                // A smaller share takes its part of the cost out of the parent's books; the last one takes all that is left.
                cost = change.Share >= before ? change.Price : change.Share == 0 ? -cost : -Math.Round(cost * (before - change.Share) / before, parent.LedgerDecimals, MidpointRounding.AwayFromZero);
                Guid? entry = null;
                if (change.PostInBooks && (change.Price != 0 || cost != 0))
                {
                    await FinanceGroupAccess.Lock(db, parent.Id);
                    var posted = await PostChange(change, cost, parent, change.Share < before, change.CreatedById);
                    if (posted.IsFailure) return posted.Error;
                    entry = posted.Value;
                }
                // Posting saves too, and the database takes the whole decision in one step only.
                (change.Cost, change.EntryId) = (cost, entry);
            }
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return change.Id;
        });

    private Task<List<FinanceOwnershipChange>> Approved(Guid companyId) =>
        db.FinanceOwnershipChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderBy(item => item.Date).ToListAsync();

    private async Task<Error> ChangeRefused(FinanceOwnershipChange change, Guid actor)
    {
        var group = await db.FinanceGroups.AsNoTracking().Include(item => item.ParentCompany).SingleAsync(item => item.Id == change.GroupId);
        if (!await db.FinanceGroupCompanies.AnyAsync(item => item.GroupId == change.GroupId && item.CompanyId == change.CompanyId) || !await FinanceLedgerWork.IsMember(db, change.CompanyId, actor)) return FinanceLedgerWork.NoCompany;
        if (change.CompanyId == group.ParentCompanyId) return Error.Validation("FinanceLedger.Share", "The share of the parent is always 100%.");
        if (change.PostInBooks && !await FinanceLedgerWork.IsMember(db, group.ParentCompanyId, actor)) return Error.Forbidden("FinanceLedger.Permission", "Posting it in the books of the parent needs access to the parent.");
        if (change.Share is < 0 or > 100 || decimal.Round(change.Share, 4) != change.Share) return Error.Validation("FinanceLedger.Share", "Enter the share the group owns, from 0 to 100 percent with at most 4 decimals.");
        // Without control a company is an associate, whose figures are not added line by line. ORYX does not combine those yet.
        if (change.Share is > 0 and <= 50) return Error.Validation("FinanceLedger.Share", "ORYX combines companies the group controls, so the share must be more than 50 percent, or 0 for a sale.");
        if (change.Price < 0 || change.Price > 1_000_000_000_000_000m || decimal.Round(change.Price, group.ParentCompany.LedgerDecimals) != change.Price)
            return Error.Validation("FinanceLedger.Price", $"Enter what was paid or received, zero or more with at most {group.ParentCompany.LedgerDecimals} decimals.");
        if (await BooksRefused(change.CompanyId, change.Date) is { } outside) return outside;
        var earlier = await Approved(change.CompanyId);
        var start = await db.FinanceOwnershipChanges.Where(item => item.CompanyId == group.ParentCompanyId && item.GroupId == group.Id).MinAsync(item => item.Date);
        if (change.Date < start) return Error.Validation("FinanceLedger.OwnershipDate", $"The group starts on {start:d MMMM yyyy}.");
        if (earlier.Count == 0) return change.Share > 0 ? null : Error.Validation("FinanceLedger.Share", "The first share must be above zero.");
        var last = earlier[^1];
        if (change.Date <= last.Date) return Error.Validation("FinanceLedger.OwnershipDate", $"The share already changed on {last.Date:d MMMM yyyy}. Choose a later day, so earlier reports stay the same.");
        if (last.Share == 0) return Error.Conflict("FinanceLedger.Share", "This company was sold. ORYX cannot take it back into the group yet.");
        if (last.Share == change.Share && change.Price == 0) return Error.Validation("FinanceLedger.Share", "Enter another share, or the capital the parent paid in for the same share.");
        // The result the parent recorded on a sale is taken out of the group's profit, so ORYX must know the entry.
        if (change.Share < last.Share && !change.PostInBooks) return Error.Validation("FinanceLedger.Share", "Let ORYX post a smaller share in the books of the parent, so the group can work out its own result.");
        // Dealings after a sale would no longer be inside the group.
        if (change.Share == 0 && await db.FinanceDealings.AnyAsync(item => (item.ClaimCompanyId == change.CompanyId || item.DebtCompanyId == change.CompanyId) && item.Date >= change.Date
                && item.Kind != FinanceDealingKind.Payment && item.Kind != FinanceDealingKind.SetOff && item.Status != FinanceDealingStatus.Withdrawn && item.Status != FinanceDealingStatus.Cancelled))
            return Error.Conflict("FinanceLedger.OwnershipDate", "There are dealings with this company on or after that day. Cancel them first, or choose a later day.");
        return null;
    }

    private async Task<Result<Guid>> PostChange(FinanceOwnershipChange change, decimal cost, FinanceCompany parent, bool sold, Guid maker)
    {
        var name = await db.FinanceCompanies.Where(item => item.Id == change.CompanyId).Select(item => item.LegalName).SingleAsync();
        FinanceEventAmount Amount(string what, decimal value) => new() { Name = what, Amount = value, CurrencyId = parent.LedgerCurrencyId };
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = parent.Id, Type = sold ? FinanceEventType.GroupCompanySold : FinanceEventType.GroupCompanyBought, SourceKey = $"ownership:{change.Id}", EffectKey = $"ownership:{change.Id}",
            Date = change.Date, Description = $"{(sold ? "Sold a share in" : "Bought or paid into")} {name}", CreatedById = maker,
            Amounts = sold ? [Amount("received", change.Price), Amount("cost", -cost)] : [Amount("value", change.Price)],
        };
        return await Post(db, events, fact, parent.LegalName);
    }

    /// <summary>Saves a fact and posts it at once in the same transaction. The caller holds the company's lock.</summary>
    internal static async Task<Result<Guid>> Post(ApplicationDbContext db, FinanceEvents events, FinanceEvent fact, string company)
    {
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Off", "The finance ledger is not switched on, or this is already posted.");
        var posted = await events.Post(fact.CompanyId, fact.Id);
        if (posted.IsFailure) return Error.Conflict("FinanceLedger.NotPosted", $"In the books of {company}: {posted.Errors[0].Description}");
        return await db.FinanceEntries.Where(item => item.EventId == fact.Id).Select(item => item.Id).SingleAsync();
    }

    // ---- Rates ----

    public async Task<Result<Paginateable<List<FinanceGroupRateDto>>>> Rates(Guid groupId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        return await FinanceLedgerPages.Of(db.FinanceGroupRates.AsNoTracking().Where(item => item.GroupId == groupId && (status == null || item.Status == status))
            .OrderByDescending(item => item.Date).ThenBy(item => item.Kind).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceGroupRateDto
            {
                Id = item.Id, Kind = item.Kind, Date = item.Date, Rate = item.Rate, Source = item.Source, Status = item.Status, CreatedById = item.CreatedById, DecisionReason = item.DecisionReason,
                BaseCurrency = new() { Id = item.BaseCurrency.Id, Name = item.BaseCurrency.Name, Symbol = item.BaseCurrency.Symbol }, QuoteCurrency = new() { Id = item.QuoteCurrency.Id, Name = item.QuoteCurrency.Name, Symbol = item.QuoteCurrency.Symbol },
                CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
            }), page, pageSize);
    }

    public Task<Result<Guid>> CreateRate(Guid groupId, CreateFinanceGroupRateRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanCreateFinanceGroupRate, actor, groupId, async () =>
        {
            var source = request.Source?.Trim();
            if (string.IsNullOrEmpty(source) || source.Length > 200) return Error.Validation("FinanceLedger.RateSource", "Say where the rate comes from, within 200 characters.");
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.RateKind", "Choose the rate of a day or the average of a month.");
            if (request.Date.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.RateDate", "Choose the day or the month of the rate.");
            if (request.Rate <= 0 || request.Rate > 1_000_000_000 || decimal.Round(request.Rate, 10) != request.Rate) return Error.Validation("FinanceLedger.Rate", "Enter a rate above zero with at most 10 decimals.");
            var currency = await db.FinanceGroups.Where(item => item.Id == groupId).Select(item => item.CurrencyId).SingleAsync();
            var (left, right) = (request.BaseCurrencyId, request.QuoteCurrencyId);
            if (left == right || left != currency && right != currency || await db.Currencies.CountAsync(item => item.Id == left || item.Id == right) != 2)
                return Error.Validation("FinanceLedger.RateCurrencies", "A group rate is between the group's currency and one other currency.");
            var date = request.Kind == FinanceGroupRateKind.MonthAverage ? new DateOnly(request.Date.Year, request.Date.Month, 1) : request.Date;
            if (await db.FinanceGroupRates.AnyAsync(item => item.GroupId == groupId && item.Kind == request.Kind && item.Date == date && item.Status != FinanceDecision.Rejected
                    && (item.BaseCurrencyId == left && item.QuoteCurrencyId == right || item.BaseCurrencyId == right && item.QuoteCurrencyId == left)))
                return Error.Conflict("FinanceLedger.RateDay", "There is already a rate for these currencies then.");
            var rate = new FinanceGroupRate { Id = Guid.NewGuid(), GroupId = groupId, Kind = request.Kind, Date = date, BaseCurrencyId = left, QuoteCurrencyId = right, Rate = request.Rate, Source = source, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceGroupRates.Add(rate);
            await db.SaveChangesAsync();
            return rate.Id;
        });

    public Task<Result<Guid>> DecideRate(Guid groupId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceGroupRate : PermissionKeys.CanRejectFinanceGroupRate, actor, groupId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var rate = await db.FinanceGroupRates.FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId);
            if (rate is null) return Error.NotFound("FinanceLedger.Rate", "The rate was not found.");
            if (rate.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This rate is already decided.");
            if (decision == FinanceDecision.Approved && rate.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a rate you entered.");
            (rate.Status, rate.DecidedAt, rate.DecidedById, rate.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return rate.Id;
        });

    public async Task<Result<List<FinanceGroupInflationDto>>> Inflation(Guid groupId, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        return await db.FinanceGroupInflations.AsNoTracking().Where(item => item.GroupId == groupId).OrderByDescending(item => item.Year).ThenBy(item => item.Currency.Name).Select(item => new FinanceGroupInflationDto
        {
            Currency = new() { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, Year = item.Year, VeryHigh = item.VeryHigh, Reason = item.Reason,
            DecidedBy = item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt,
        }).ToListAsync();
    }

    public Task<Result<Guid>> SetInflation(Guid groupId, SetFinanceGroupInflationRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanDecideFinanceGroupInflation, actor, groupId, async () =>
        {
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (request.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.Year", "Choose the year.");
            var currency = await db.FinanceGroups.Where(item => item.Id == groupId).Select(item => item.CurrencyId).SingleAsync();
            if (request.CurrencyId == currency || !await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose a currency other than the group's.");
            var answer = await db.FinanceGroupInflations.FirstOrDefaultAsync(item => item.GroupId == groupId && item.CurrencyId == request.CurrencyId && item.Year == request.Year);
            if (answer is null) db.FinanceGroupInflations.Add(answer = new() { Id = Guid.NewGuid(), GroupId = groupId, CurrencyId = request.CurrencyId, Year = request.Year });
            (answer.VeryHigh, answer.Reason, answer.DecidedAt, answer.DecidedById) = (request.VeryHigh, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return answer.Id;
        });

    /// <summary>
    /// Removes a practice group with its dealings, shares, rates, entries and reports. The entries in the companies stay until each
    /// company is reset. The database allows it only for this one group and only while all its companies are practice companies.
    /// </summary>
    public Task<Result<Guid>> Delete(Guid groupId, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanDeleteFinancePracticeGroup, actor, groupId, async () =>
        {
            if (await db.FinanceGroupCompanies.AnyAsync(item => item.GroupId == groupId && item.Company.Kind != FinanceCompanyKind.Practice))
                return Error.Conflict("FinanceLedger.NotPractice", "Only a group of practice companies can be removed.");
            var id = groupId.ToString();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('oryx.finance_group_reset', {id}, true)");
            await db.FinanceDealingPostings.Where(item => item.Dealing.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceDealingParts.Where(item => item.Dealing.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceDealings.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupReports.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupEntries.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupAccountMatches.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupAccounts.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupRates.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupInflations.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceOwnershipChanges.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupMembers.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroupCompanies.Where(item => item.GroupId == groupId).ExecuteDeleteAsync();
            await db.FinanceGroups.Where(item => item.Id == groupId).ExecuteDeleteAsync();
            return groupId;
        });

    private static readonly Error Taken = Error.Conflict("FinanceLedger.InGroup", "This company already belongs to a group.");

    private static Error NameRefused(string name) => string.IsNullOrEmpty(name) || name.Length > 200 ? Error.Validation("FinanceLedger.GroupName", "Enter the name of the group, within 200 characters.") : null;

    private async Task<Error> BooksRefused(Guid companyId, DateOnly date) =>
        await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= date && item.EndDate >= date) ? null
            : Error.Validation("FinanceLedger.Period", $"{date:d MMMM yyyy} is outside this company's financial periods.");
}

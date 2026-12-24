using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Dealings between two companies of a group. One company prepares and approves a dealing, the other accepts it, and only then
/// ORYX posts both sides in one transaction. Each company sees its own entries only. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceDealings(ApplicationDbContext db, FinanceEvents events, FinanceLedgerService ledger)
{
    private static readonly Error NoDealing = Error.NotFound("FinanceLedger.Dealing", "The dealing was not found.");

    /// <summary>These settle other dealings and are never settled themselves.</summary>
    internal static bool Settles(FinanceDealingKind kind) => kind is FinanceDealingKind.Payment or FinanceDealingKind.SetOff;

    /// <summary>The reference both books show.</summary>
    internal static string Reference(int number) => $"IC-{number:0000}";

    /// <summary>The key of a batch in the buyer's books. One batch of the seller stays one batch of the buyer.</summary>
    internal static string BuyerKey(Guid sellerLot) => $"group:{sellerLot}";

    // ---- Reading ----

    public async Task<Result<Paginateable<List<FinanceDealingSummaryDto>>>> List(Guid companyId, FinanceDealingStatus? status, FinanceDealingKind? kind, string searchQuery, int page, int pageSize, Guid actor, bool open = false, Guid? otherCompanyId = null)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        // What the other company still prepares is its own business until it is approved.
        var dealings = Seen(companyId).Where(item => (status == null || item.Status == status) && (kind == null || item.Kind == kind));
        if (otherCompanyId is { } other) dealings = dealings.Where(item => item.ClaimCompanyId == other || item.DebtCompanyId == other);
        // What a payment or a set-off could still settle.
        if (open)
            dealings = dealings.Where(item => item.Status == FinanceDealingStatus.Accepted && item.CancelCompanyId == null && item.Kind != FinanceDealingKind.Payment && item.Kind != FinanceDealingKind.SetOff
                && item.Amount > db.FinanceDealingParts.Where(part => part.SettlesId == item.Id && part.Dealing.Status == FinanceDealingStatus.Accepted).Sum(part => part.Amount));
        if (searchQuery?.Trim().ToLower() is { Length: > 0 } search)
        {
            var number = int.TryParse(search.StartsWith("ic-") ? search[3..] : search, out var given) ? given : (int?)null;
            dealings = dealings.Where(item => item.Description.ToLower().Contains(search) || item.Document != null && item.Document.ToLower().Contains(search)
                || item.ClaimCompany.LegalName.ToLower().Contains(search) || item.DebtCompany.LegalName.ToLower().Contains(search) || number != null && item.Number == number);
        }
        var rows = await FinanceLedgerPages.Of(dealings.Include(item => item.ClaimCompany).Include(item => item.DebtCompany).Include(item => item.Currency).OrderByDescending(item => item.Number), page, pageSize);
        var taken = await Taken(rows.Data.Select(item => item.Id).ToList(), accepted: true);
        return new Paginateable<List<FinanceDealingSummaryDto>>
        {
            PageIndex = rows.PageIndex, PageCount = rows.PageCount, TotalRecordCount = rows.TotalRecordCount, NumberOfPagesToShow = rows.NumberOfPagesToShow, StartPageIndex = rows.StartPageIndex, StopPageIndex = rows.StopPageIndex,
            Data = rows.Data.Select(item => Fill(new FinanceDealingSummaryDto(), item, companyId, taken)).ToList(),
        };
    }

    public async Task<Result<FinanceDealingDto>> Get(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var item = await Seen(companyId).Include(row => row.ClaimCompany).Include(row => row.DebtCompany).Include(row => row.Currency).Include(row => row.CreatedBy).Include(row => row.ApprovedBy).Include(row => row.AcceptedBy)
            .Include(row => row.CancelAskedBy).Include(row => row.CancelAcceptedBy).Include(row => row.CostAccount).FirstOrDefaultAsync(row => row.Id == id);
        if (item is null) return NoDealing;
        var dealing = Fill(new FinanceDealingDto
        {
            PriceBasis = item.PriceBasis, Agreement = item.Agreement, CreatedBy = FinanceGroupAccess.Name(item.CreatedBy), ApprovedBy = FinanceGroupAccess.Name(item.ApprovedBy), AcceptedBy = FinanceGroupAccess.Name(item.AcceptedBy),
            Remark = item.Remark, Answer = item.Answer, CancelDate = item.CancelDate, CancelReason = item.CancelReason, CancelAskedBy = FinanceGroupAccess.Name(item.CancelAskedBy), CancelAskedById = item.CancelAskedById,
            CancelAcceptedBy = FinanceGroupAccess.Name(item.CancelAcceptedBy),
            CostAccount = item.CostAccount is { } cost && cost.CompanyId == companyId ? $"{cost.Number} {cost.Name}" : null,
            Lots = item.Lots.Select(lot => new FinanceDealingLotDto { Number = lot.Number, ItemName = lot.ItemName, Unit = lot.Unit, Quantity = lot.Quantity, Amount = lot.Amount }).ToList(),
        }, item, companyId, await Taken([id], accepted: true));
        var parts = db.FinanceDealingParts.AsNoTracking();
        dealing.Parts = Settles(item.Kind)
            ? await parts.Where(part => part.DealingId == id).OrderBy(part => part.Settles.Number).Select(part => new FinanceDealingPartDto { DealingId = part.SettlesId, Number = part.Settles.Number, Kind = part.Settles.Kind, IsClaim = part.Settles.ClaimCompanyId == companyId, Date = part.Settles.Date, Amount = part.Amount }).ToListAsync()
            : await parts.Where(part => part.SettlesId == id && part.Dealing.Status == FinanceDealingStatus.Accepted).OrderBy(part => part.Dealing.Number)
                .Select(part => new FinanceDealingPartDto { DealingId = part.DealingId, Number = part.Dealing.Number, Kind = part.Dealing.Kind, IsClaim = part.Dealing.ClaimCompanyId == companyId, Date = part.Dealing.Date, Amount = part.Amount }).ToListAsync();
        dealing.Entries = await db.FinanceDealingPostings.AsNoTracking().Where(posting => posting.DealingId == id && posting.CompanyId == companyId).OrderBy(posting => posting.Entry.Number)
            .Select(posting => new FinanceEntryLinkDto { Id = posting.EntryId, Number = posting.Entry.Number, Status = posting.Entry.Status }).ToListAsync();
        return dealing;
    }

    private IQueryable<FinanceDealing> Seen(Guid companyId) => db.FinanceDealings.AsNoTracking().Where(item =>
        item.PreparedByCompanyId == companyId || (item.ClaimCompanyId == companyId || item.DebtCompanyId == companyId) && item.ApprovedAt != null);

    private static T Fill<T>(T row, FinanceDealing item, Guid companyId, Dictionary<Guid, decimal> taken) where T : FinanceDealingSummaryDto
    {
        var claim = item.ClaimCompanyId == companyId;
        var other = claim ? item.DebtCompany : item.ClaimCompany;
        (row.Id, row.Number, row.Kind, row.Date, row.DueDate, row.IsClaim) = (item.Id, item.Number, item.Kind, item.Date, item.DueDate, claim);
        (row.OtherCompany, row.OtherCompanyId, row.Document, row.Description) = (other.LegalName, other.Id, item.Document, item.Description);
        (row.Currency, row.Amount, row.Status, row.CreatedById, row.Version) = (FinanceGroupAccess.Option(item.Currency), item.Amount, item.Status, item.CreatedById, item.Version);
        row.Open = Settles(item.Kind) || item.Status != FinanceDealingStatus.Accepted ? 0 : item.Amount - taken.GetValueOrDefault(item.Id);
        row.PreparedHere = item.PreparedByCompanyId == companyId;
        row.CancelWaitsHere = item.Status == FinanceDealingStatus.Accepted && item.CancelCompanyId is { } asked ? asked != companyId : null;
        return row;
    }

    /// <summary>What payments and set-offs take from each dealing: the accepted ones, or also those still on their way.</summary>
    private Task<Dictionary<Guid, decimal>> Taken(List<Guid> ids, bool accepted) => db.FinanceDealingParts.AsNoTracking()
        .Where(part => ids.Contains(part.SettlesId) && (part.Dealing.Status == FinanceDealingStatus.Accepted
            || !accepted && part.Dealing.Status != FinanceDealingStatus.Withdrawn && part.Dealing.Status != FinanceDealingStatus.Cancelled))
        .GroupBy(part => part.SettlesId).Select(group => new { group.Key, Amount = group.Sum(part => part.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);

    /// <summary>The other companies of the group. Their names are all that is shown.</summary>
    public async Task<Result<List<FinanceDealingPartnerDto>>> Partners(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (await FinanceGroupAccess.GroupOf(db, companyId) is not { } groupId) return new List<FinanceDealingPartnerDto>();
        return await db.FinanceGroupCompanies.AsNoTracking().Where(item => item.GroupId == groupId && item.CompanyId != companyId).OrderBy(item => item.Company.LegalName)
            .Select(item => new FinanceDealingPartnerDto { CompanyId = item.CompanyId, Name = item.Company.LegalName }).ToListAsync();
    }

    /// <summary>The company's own batches that can be sold, by the place its posting rule takes them from.</summary>
    public async Task<Result<Paginateable<List<FinanceDealingStockDto>>>> Stock(Guid companyId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var (search, place) = (searchQuery?.Trim().ToLower() ?? "", await SoldFrom(companyId));
        return await FinanceLedgerPages.Of(db.FinanceLots.AsNoTracking().Where(lot => lot.CompanyId == companyId && (search == "" || lot.Number.ToLower().Contains(search) || lot.ItemName.ToLower().Contains(search)))
            .Select(lot => new FinanceDealingStockDto { LotId = lot.Id, Number = lot.Number, ItemName = lot.ItemName, Unit = lot.Unit, Quantity = db.FinanceStockMoves.Where(move => move.LotId == lot.Id && move.Place == place).Sum(move => move.Quantity) })
            .Where(lot => lot.Quantity > 0).OrderBy(lot => lot.ItemName).ThenBy(lot => lot.Number).ThenBy(lot => lot.LotId), page, pageSize);
    }

    private async Task<FinanceAccountRole> SoldFrom(Guid companyId)
    {
        var rule = await db.FinancePostingRules.AsNoTracking().Where(item => item.CompanyId == companyId && item.Type == FinanceEventType.GroupGoodsSold && item.Status == FinanceDecision.Approved)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefaultAsync();
        return rule?.Lines.FirstOrDefault(line => line.Side == FinanceSide.Credit && line.Amount == "cost")?.Role ?? FinanceAccountRole.FinishedStock;
    }

    /// <summary>What the companies of a group owe each other, read from the lines in the books of each. The two sides must be the same.</summary>
    public async Task<Result<List<FinanceGroupBalanceDto>>> Balances(Guid groupId, DateOnly asOf, Guid actor)
    {
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead) : null;
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var open = await FinanceGroupAccess.Companies(db, actor);
        var names = await db.FinanceGroupCompanies.AsNoTracking().Where(item => item.GroupId == groupId).Select(item => new { item.CompanyId, item.Company.LegalName }).ToDictionaryAsync(item => item.CompanyId, item => item.LegalName);
        var currencies = await db.Currencies.AsNoTracking().ToDictionaryAsync(item => item.Id);
        var lines = await Lines(db, groupId, asOf);
        var waiting = (await db.FinanceDealings.AsNoTracking().Where(item => item.GroupId == groupId && item.Date <= asOf && (item.Status == FinanceDealingStatus.Sent || item.Status == FinanceDealingStatus.Disputed))
            .Select(item => new { item.ClaimCompanyId, item.DebtCompanyId, item.CurrencyId, item.Amount }).ToListAsync()).ToLookup(item => (item.ClaimCompanyId, item.DebtCompanyId, item.CurrencyId));
        string Name(Guid id) => open.Contains(id) ? names[id] : FinanceGroupAccess.Hidden;
        return lines.Select(line => line.IsClaim ? (line.Company, line.Other, line.Currency) : (line.Other, line.Company, line.Currency)).Concat(waiting.Select(item => item.Key)).Distinct().Select(pair =>
        {
            var (claim, debt) = (lines.Where(line => line.IsClaim && (line.Company, line.Other, line.Currency) == pair).Sum(line => line.InCurrency), -lines.Where(line => !line.IsClaim && (line.Other, line.Company, line.Currency) == pair).Sum(line => line.InCurrency));
            return new FinanceGroupBalanceDto
            {
                ClaimCompany = Name(pair.Item1), DebtCompany = Name(pair.Item2), Currency = FinanceGroupAccess.Option(currencies[pair.Item3]), Claim = claim, Debt = debt, Difference = claim - debt,
                Waiting = waiting[pair].Count(), WaitingAmount = waiting[pair].Sum(item => item.Amount),
            };
        }).Where(item => item.Claim != 0 || item.Debt != 0 || item.Waiting > 0).OrderBy(item => item.ClaimCompany).ThenBy(item => item.DebtCompany).ThenBy(item => item.Currency.Name).ToList();
    }

    /// <summary>One balance between two companies as one of them recorded it. Debits are above zero.</summary>
    internal sealed record Line(Guid Company, Guid Other, bool IsClaim, Guid Account, Guid Currency, decimal InCurrency, decimal Ledger);

    internal static async Task<List<Line>> Lines(ApplicationDbContext db, Guid groupId, DateOnly asOf) =>
        (await (from posting in db.FinanceDealingPostings.AsNoTracking()
                join line in db.FinanceEntryLines.AsNoTracking() on posting.EntryId equals line.EntryId
                where posting.Dealing.GroupId == groupId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf
                    && (line.Account.Internal == FinanceAccountRole.OwedByGroup || line.Account.Internal == FinanceAccountRole.OwedToGroup)
                group line by new { posting.CompanyId, posting.Dealing.ClaimCompanyId, posting.Dealing.DebtCompanyId, line.AccountId, line.Account.Internal, line.CurrencyId } into rows
                select new { rows.Key, InCurrency = rows.Sum(line => line.Debit > 0 ? line.CurrencyAmount : -line.CurrencyAmount), Ledger = rows.Sum(line => line.Debit - line.Credit) }).ToListAsync())
            .GroupBy(item => (item.Key.CompanyId, Other: item.Key.CompanyId == item.Key.ClaimCompanyId ? item.Key.DebtCompanyId : item.Key.ClaimCompanyId, item.Key.AccountId, item.Key.Internal, item.Key.CurrencyId))
            .Select(rows => new Line(rows.Key.CompanyId, rows.Key.Other, rows.Key.Internal == FinanceAccountRole.OwedByGroup, rows.Key.AccountId, rows.Key.CurrencyId, rows.Sum(item => item.InCurrency), rows.Sum(item => item.Ledger))).ToList();

    // ---- Preparing ----

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceDealingRequest request, Guid actor) =>
        FinanceGroupAccess.WriteForCompany<Guid>(db, PermissionKeys.CanCreateFinanceGroupDealing, actor, companyId, async groupId =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceDealings.Where(item => item.GroupId == groupId && item.RequestId == request.RequestId && item.PreparedByCompanyId == companyId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            string words = request.Description?.Trim(), document = Blank(request.Document), agreement = Blank(request.Agreement);
            if (!Enum.IsDefined(request.Kind) || !Enum.IsDefined(request.PriceBasis)) return Error.Validation("FinanceLedger.DealingKind", "Choose what the dealing is.");
            if (string.IsNullOrEmpty(words) || words.Length > 400) return Error.Validation("FinanceLedger.Description", "Say what the dealing is about, within 400 characters.");
            if (document?.Length > 100) return Error.Validation("FinanceLedger.Document", "Keep the document number within 100 characters.");
            if (agreement?.Length > 300) return Error.Validation("FinanceLedger.Agreement", "Keep the agreement within 300 characters.");
            var other = request.OtherCompanyId;
            if (other == companyId || await FinanceGroupAccess.GroupOf(db, other) != groupId) return Error.Validation("FinanceLedger.OtherCompany", "Choose another company of the group.");
            if (request.DueDate < request.Date) return Error.Validation("FinanceLedger.DueDate", "The due date cannot be before the date.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency.");
            if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= request.Date && item.EndDate >= request.Date && item.Status == FinancePeriodStatus.Open))
                return Error.Validation("FinanceLedger.Period", $"{request.Date:d MMMM yyyy} is not in an open month of this company.");
            var claims = request.Kind == FinanceDealingKind.SetOff || request.IsClaim;
            var group = await db.FinanceGroups.SingleAsync(item => item.Id == groupId);
            var dealing = new FinanceDealing
            {
                Id = Guid.NewGuid(), GroupId = groupId, RequestId = request.RequestId, Kind = request.Kind, PreparedByCompanyId = companyId, ClaimCompanyId = claims ? companyId : other, DebtCompanyId = claims ? other : companyId,
                Date = request.Date, DueDate = Settles(request.Kind) ? null : request.DueDate, Document = document, Description = words, Agreement = agreement, CurrencyId = request.CurrencyId, Amount = request.Amount,
                PriceBasis = request.PriceBasis, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            if (await NotTogether(dealing) is { } apart) return apart;
            if (request.Kind != FinanceDealingKind.Goods && request.Lots?.Count > 0 || !Settles(request.Kind) && request.Parts?.Count > 0)
                return Error.Validation("FinanceLedger.Dealing", "Only goods name batches, and only a payment or a set-off names earlier dealings.");
            switch (request.Kind)
            {
                case FinanceDealingKind.Goods:
                    if (!request.IsClaim) return Error.Validation("FinanceLedger.Dealing", "The seller prepares a sale of goods, because the batches are in its books.");
                    if (request.PriceBasis == FinanceDealingPriceBasis.NotStated) return Error.Validation("FinanceLedger.PriceBasis", "Say how the price was set: at cost, at cost plus a margin, or at the market price.");
                    var goods = await Lots(companyId, request.Lots ?? []);
                    if (goods.IsFailure) return goods.Error;
                    (dealing.Lots, dealing.Amount) = (goods.Value, goods.Value.Sum(lot => lot.Amount));
                    break;
                case FinanceDealingKind.Payment or FinanceDealingKind.SetOff:
                    if (request.Kind == FinanceDealingKind.SetOff && agreement is null) return Error.Validation("FinanceLedger.Agreement", "Name the agreement that lets the two companies set off what they owe.");
                    var parts = (request.Parts ?? []).Select(part => new FinanceDealingPart { Id = Guid.NewGuid(), DealingId = dealing.Id, SettlesId = part.DealingId, Amount = part.Amount }).ToList();
                    if (await PartsRefused(dealing, parts, accepted: false) is { } wrong) return wrong;
                    var settled = await Settled(parts);
                    dealing.Amount = parts.Where(part => request.Kind == FinanceDealingKind.Payment || settled[part.SettlesId].ClaimCompanyId == dealing.ClaimCompanyId).Sum(part => part.Amount);
                    dealing.Parts = parts;
                    break;
                case FinanceDealingKind.Dividend when dealing.ClaimCompanyId != group.ParentCompanyId:
                    return Error.Validation("FinanceLedger.Dealing", "A dividend goes to the parent, which owns the shares.");
                case FinanceDealingKind.PaidOnBehalf when !claims:
                    if (await CostAccountRefused(companyId, request.CostAccountId) is { } unfit) return unfit;
                    dealing.CostAccountId = request.CostAccountId;
                    break;
            }
            if (dealing.Amount <= 0 || dealing.Amount > 1_000_000_000_000_000m || decimal.Round(dealing.Amount, 10) != dealing.Amount) return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero with at most 10 decimals.");
            dealing.Number = ++group.LastDealingNumber;
            db.FinanceDealings.Add(dealing);
            await db.SaveChangesAsync();
            return dealing.Id;
        });

    private static string Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Both companies must be in the group on the day. What was owed before a sale may still be paid after it.</summary>
    private async Task<Error> NotTogether(FinanceDealing dealing)
    {
        if (Settles(dealing.Kind)) return null;
        var changes = await db.FinanceOwnershipChanges.AsNoTracking().Where(item => item.GroupId == dealing.GroupId && (item.CompanyId == dealing.ClaimCompanyId || item.CompanyId == dealing.DebtCompanyId)).ToListAsync();
        return new[] { dealing.ClaimCompanyId, dealing.DebtCompanyId }.All(id => FinanceGroupAccess.ShareOn(changes.Where(item => item.CompanyId == id), dealing.Date) > 0) ? null
            : Error.Validation("FinanceLedger.NotInGroup", $"The two companies were not both in the group on {dealing.Date:d MMMM yyyy}. Have the share approved first, or use a customer or supplier.");
    }

    private async Task<Error> CostAccountRefused(Guid companyId, Guid? accountId) =>
        accountId is { } id && await db.FinanceAccounts.AnyAsync(item => item.Id == id && item.CompanyId == companyId && item.ClosedAt == null && item.Type == FinanceAccountType.Expense) ? null
            : Error.Validation("FinanceLedger.CostAccount", "Choose the cost account this belongs to. It stays a cost of the group, because an outside company was paid.");

    private async Task<Result<List<FinanceDealingLot>>> Lots(Guid companyId, List<FinanceDealingLotRequest> wanted)
    {
        if (wanted.Count is 0 or > 100 || wanted.DistinctBy(item => item.LotId).Count() != wanted.Count) return Error.Validation("FinanceLedger.Lots", "Choose from 1 to 100 batches, each one once.");
        if (wanted.Any(item => item.Quantity <= 0 || item.Amount <= 0 || decimal.Round(item.Quantity, 10) != item.Quantity || decimal.Round(item.Amount, 10) != item.Amount || item.Amount > 1_000_000_000_000_000m))
            return Error.Validation("FinanceLedger.Lots", "Every batch needs a quantity and a price above zero.");
        var ids = wanted.Select(item => item.LotId).ToList();
        var lots = await db.FinanceLots.AsNoTracking().Where(item => item.CompanyId == companyId && ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        if (lots.Count != ids.Count) return Error.Validation("FinanceLedger.Lots", "Choose batches of this company.");
        var place = await SoldFrom(companyId);
        var held = await db.FinanceStockMoves.Where(move => ids.Contains(move.LotId) && move.Place == place).GroupBy(move => move.LotId).Select(group => new { group.Key, Quantity = group.Sum(move => move.Quantity) }).ToDictionaryAsync(item => item.Key, item => item.Quantity);
        if (wanted.FirstOrDefault(item => held.GetValueOrDefault(item.LotId) < item.Quantity) is { } much)
            return Error.Validation("FinanceLedger.Lots", $"{lots[much.LotId].Number} has only {held.GetValueOrDefault(much.LotId):0.##########} {lots[much.LotId].Unit}.");
        return wanted.Select(item => new FinanceDealingLot
        {
            LotId = item.LotId, BuyerKey = BuyerKey(item.LotId), Number = lots[item.LotId].Number, ItemKey = lots[item.LotId].ItemKey, ItemName = lots[item.LotId].ItemName, Unit = lots[item.LotId].Unit, Quantity = item.Quantity, Amount = item.Amount,
        }).ToList();
    }

    private Task<Dictionary<Guid, FinanceDealing>> Settled(IEnumerable<FinanceDealingPart> parts)
    {
        var ids = parts.Select(part => part.SettlesId).ToList();
        return db.FinanceDealings.AsNoTracking().Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
    }

    /// <summary>A settlement takes from accepted dealings between the same two companies, in the same currency, and never more than is open.</summary>
    /// <param name="accepted">Counts only settlements already posted. When one is prepared, those on their way keep their part too.</param>
    private async Task<Error> PartsRefused(FinanceDealing dealing, List<FinanceDealingPart> parts, bool accepted)
    {
        if (parts.Count is 0 or > 100 || parts.DistinctBy(part => part.SettlesId).Count() != parts.Count) return Error.Validation("FinanceLedger.Parts", "Choose from 1 to 100 open dealings, each one once.");
        if (parts.Any(part => part.Amount <= 0 || decimal.Round(part.Amount, 10) != part.Amount)) return Error.Validation("FinanceLedger.Parts", "Enter how much of each dealing is settled, above zero.");
        var settled = await Settled(parts);
        var taken = await Taken(parts.Select(part => part.SettlesId).ToList(), accepted);
        foreach (var part in parts)
        {
            if (!settled.TryGetValue(part.SettlesId, out var item) || item.GroupId != dealing.GroupId || Settles(item.Kind) || item.Status != FinanceDealingStatus.Accepted || item.CancelCompanyId is not null)
                return Error.Validation("FinanceLedger.Parts", "Choose accepted dealings that are still open and that nobody asked to cancel.");
            var same = item.ClaimCompanyId == dealing.ClaimCompanyId && item.DebtCompanyId == dealing.DebtCompanyId;
            if (!same && !(dealing.Kind == FinanceDealingKind.SetOff && item.ClaimCompanyId == dealing.DebtCompanyId && item.DebtCompanyId == dealing.ClaimCompanyId))
                return Error.Validation("FinanceLedger.Parts", $"{Reference(item.Number)} is not owed between these two companies in this direction.");
            if (item.CurrencyId != dealing.CurrencyId) return Error.Validation("FinanceLedger.Parts", $"{Reference(item.Number)} is in another currency.");
            if (item.Date > dealing.Date) return Error.Validation("FinanceLedger.Parts", $"{Reference(item.Number)} is dated after the day it would be settled.");
            var left = item.Amount - taken.GetValueOrDefault(item.Id);
            if (part.Amount > left) return Error.Conflict("FinanceLedger.Parts", $"Only {left:#,##0.00########} of {Reference(item.Number)} is open.");
        }
        if (dealing.Kind == FinanceDealingKind.Payment) return null;
        var owed = parts.Where(part => settled[part.SettlesId].ClaimCompanyId == dealing.ClaimCompanyId).Sum(part => part.Amount);
        return owed > 0 && owed * 2 == parts.Sum(part => part.Amount) ? null : Error.Validation("FinanceLedger.Parts", "A set-off takes the same amount from what each company owes the other.");
    }

    // ---- The steps ----

    /// <summary>One step on a dealing by one of its companies.</summary>
    private Task<Result<Guid>> Step(string key, Guid companyId, Guid id, int version, Guid actor, bool? preparedHere, FinanceDealingStatus[] from, Func<FinanceDealing, Task<Error>> change) =>
        FinanceGroupAccess.WriteForCompany<Guid>(db, key, actor, companyId, async groupId =>
        {
            var dealing = await db.FinanceDealings.Include(item => item.Parts).FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId && (item.PreparedByCompanyId == companyId
                || (item.ClaimCompanyId == companyId || item.DebtCompanyId == companyId) && item.ApprovedAt != null));
            if (dealing is null) return NoDealing;
            if (dealing.Version != version) return FinanceGroupAccess.Changed;
            if (preparedHere is { } here && here != (dealing.PreparedByCompanyId == companyId))
                return Error.Conflict("FinanceLedger.DealingSide", here ? "Only the company that prepared the dealing can do this." : "Only the other company can do this.");
            if (!from.Contains(dealing.Status)) return Error.Conflict("FinanceLedger.DealingStatus", "The dealing has moved on since. Refresh and look at it again.");
            if (await change(dealing) is { } refused) return refused;
            dealing.Version++;
            await db.SaveChangesAsync();
            return dealing.Id;
        });

    public Task<Result<Guid>> Approve(Guid companyId, Guid id, FinanceDealingStepRequest request, Guid actor) =>
        Step(PermissionKeys.CanApproveFinanceGroupDealing, companyId, id, request.Version, actor, true, [FinanceDealingStatus.AwaitingApproval], async dealing =>
        {
            if (await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.GroupDealing, dealing.CreatedById, actor, dealing.CreatedAt, "Another person must approve a dealing you prepared.") is { } own) return own;
            (dealing.Status, dealing.ApprovedAt, dealing.ApprovedById) = (FinanceDealingStatus.Sent, DateTime.UtcNow, actor);
            return null;
        });

    public Task<Result<Guid>> Dispute(Guid companyId, Guid id, FinanceDealingStepRequest request, Guid actor) =>
        Step(PermissionKeys.CanDisputeFinanceGroupDealing, companyId, id, request.Version, actor, false, [FinanceDealingStatus.Sent], dealing => Task.FromResult(Said(request.Reason, reason =>
            (dealing.Status, dealing.Remark, dealing.Answer) = (FinanceDealingStatus.Disputed, reason, null))));

    /// <summary>The company that prepared a disputed dealing explains it and sends it again. A wrong one is withdrawn instead.</summary>
    public Task<Result<Guid>> Answer(Guid companyId, Guid id, FinanceDealingStepRequest request, Guid actor) =>
        Step(PermissionKeys.CanCreateFinanceGroupDealing, companyId, id, request.Version, actor, true, [FinanceDealingStatus.Disputed], dealing => Task.FromResult(Said(request.Reason, reason =>
            (dealing.Status, dealing.Answer) = (FinanceDealingStatus.Sent, reason))));

    public Task<Result<Guid>> Withdraw(Guid companyId, Guid id, FinanceDealingStepRequest request, Guid actor) =>
        Step(PermissionKeys.CanWithdrawFinanceGroupDealing, companyId, id, request.Version, actor, true, [FinanceDealingStatus.AwaitingApproval, FinanceDealingStatus.Sent, FinanceDealingStatus.Disputed], dealing => Task.FromResult(Said(request.Reason, reason =>
            (dealing.Status, dealing.Remark) = (FinanceDealingStatus.Withdrawn, reason))));

    private static Error Said(string given, Action<string> then)
    {
        var reason = given?.Trim();
        if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
        then(reason);
        return null;
    }

    /// <summary>The other company accepts, and both books take their side at once or neither does.</summary>
    public Task<Result<Guid>> Accept(Guid companyId, Guid id, AcceptFinanceDealingRequest request, Guid actor) =>
        Step(PermissionKeys.CanAcceptFinanceGroupDealing, companyId, id, request.Version, actor, false, [FinanceDealingStatus.Sent], async dealing =>
        {
            if (dealing.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must accept a dealing you prepared, even when you work for both companies.");
            if (await NotTogether(dealing) is { } apart) return apart;
            if (dealing.Kind == FinanceDealingKind.PaidOnBehalf && dealing.DebtCompanyId == companyId)
            {
                if (await CostAccountRefused(companyId, request.CostAccountId) is { } unfit) return unfit;
                dealing.CostAccountId = request.CostAccountId;
            }
            if (Settles(dealing.Kind))
            {
                if (await PartsRefused(dealing, dealing.Parts, accepted: true) is { } wrong) return wrong;
                await Worth(dealing);
            }
            await FinanceGroupAccess.Lock(db, dealing.ClaimCompanyId, dealing.DebtCompanyId);
            var settled = await Settled(dealing.Parts);
            foreach (var claim in new[] { true, false })
            {
                var side = claim ? dealing.ClaimCompanyId : dealing.DebtCompanyId;
                var posted = await Post(Fact(dealing, claim, settled), actor);
                if (posted.IsFailure) return posted.Error;
                db.FinanceDealingPostings.Add(new() { Id = Guid.NewGuid(), DealingId = dealing.Id, CompanyId = side, EntryId = posted.Value });
                if (Settles(dealing.Kind)) continue;
                var line = await db.FinanceEntryLines.AsNoTracking().Where(item => item.EntryId == posted.Value && item.Account.Internal == (claim ? FinanceAccountRole.OwedByGroup : FinanceAccountRole.OwedToGroup)).ToListAsync();
                if (line.Count != 1 || line[0].CurrencyId != dealing.CurrencyId || line[0].CurrencyAmount != dealing.Amount || line[0].Debit > 0 != claim)
                    return Error.Conflict("FinanceLedger.Rule", "The posting rule of one company does not put this dealing on its account for group companies. Apply the newest industry pack, or correct the rule.");
                if (claim) (dealing.ClaimLedger, dealing.ClaimRateId) = (line[0].Debit, line[0].RateId);
                else (dealing.DebtLedger, dealing.DebtRateId) = (line[0].Credit, line[0].RateId);
            }
            (dealing.Status, dealing.AcceptedAt, dealing.AcceptedById) = (FinanceDealingStatus.Accepted, DateTime.UtcNow, actor);
            return null;
        });

    /// <summary>What each part takes from the ledger balance of each side. The last part takes all that is left, so nothing stays behind.</summary>
    private async Task Worth(FinanceDealing dealing)
    {
        var ids = dealing.Parts.Select(part => part.SettlesId).ToList();
        var settled = await Settled(dealing.Parts);
        var earlier = await db.FinanceDealingParts.AsNoTracking().Where(part => ids.Contains(part.SettlesId) && part.Dealing.Status == FinanceDealingStatus.Accepted).ToListAsync();
        var companies = await db.FinanceCompanies.AsNoTracking().Where(item => item.Id == dealing.ClaimCompanyId || item.Id == dealing.DebtCompanyId).ToDictionaryAsync(item => item.Id, item => item.LedgerDecimals);
        foreach (var part in dealing.Parts)
        {
            var item = settled[part.SettlesId];
            var before = earlier.Where(row => row.SettlesId == part.SettlesId).ToList();
            var open = item.Amount - before.Sum(row => row.Amount);
            decimal Part(decimal left, Guid company) => part.Amount == open ? left : Math.Round(FinanceStockCosting.Share(left, part.Amount, open), companies[company], MidpointRounding.AwayFromZero);
            part.ClaimLedger = Part(item.ClaimLedger - before.Sum(row => row.ClaimLedger), item.ClaimCompanyId);
            part.DebtLedger = Part(item.DebtLedger - before.Sum(row => row.DebtLedger), item.DebtCompanyId);
        }
    }

    private static FinanceEvent Fact(FinanceDealing dealing, bool claim, Dictionary<Guid, FinanceDealing> settled)
    {
        var company = claim ? dealing.ClaimCompanyId : dealing.DebtCompanyId;
        FinanceEventAmount Whole(string name) => new() { Name = name, CurrencyId = dealing.CurrencyId, Amount = dealing.Amount };
        // A settled balance leaves at the amount it was recorded at.
        IEnumerable<FinanceEventAmount> Settled(string name, bool owed) => dealing.Parts.Where(part => (owed ? settled[part.SettlesId].ClaimCompanyId : settled[part.SettlesId].DebtCompanyId) == company).Select(part => new FinanceEventAmount
        {
            Name = name, CurrencyId = dealing.CurrencyId, Amount = part.Amount, Recorded = owed ? part.ClaimLedger : part.DebtLedger, RecordedRateId = owed ? settled[part.SettlesId].ClaimRateId : settled[part.SettlesId].DebtRateId,
        });
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = company, SourceKey = $"dealing:{dealing.Id}", EffectKey = $"dealing:{dealing.Id}", Date = dealing.Date, Reference = Reference(dealing.Number), Description = dealing.Description,
            CreatedById = dealing.CreatedById, DueDate = dealing.DueDate,
        };
        (fact.Type, fact.Amounts) = dealing.Kind switch
        {
            FinanceDealingKind.Goods => claim ? (FinanceEventType.GroupGoodsSold, [Whole("sales")]) : (FinanceEventType.GroupGoodsBought, [Whole("value")]),
            FinanceDealingKind.Services => claim ? (FinanceEventType.GroupClaimMade, [Whole("services")]) : (FinanceEventType.GroupDebtTaken, [Whole("costs")]),
            FinanceDealingKind.Interest => claim ? (FinanceEventType.GroupClaimMade, [Whole("income")]) : (FinanceEventType.GroupDebtTaken, [Whole("costs")]),
            FinanceDealingKind.Dividend => claim ? (FinanceEventType.GroupClaimMade, [Whole("income")]) : (FinanceEventType.GroupDebtTaken, [Whole("dividend")]),
            FinanceDealingKind.Loan => (claim ? FinanceEventType.GroupClaimMade : FinanceEventType.GroupDebtTaken, [Whole("money")]),
            FinanceDealingKind.PaidOnBehalf => claim ? (FinanceEventType.GroupClaimMade, [Whole("money")])
                : (FinanceEventType.GroupDebtTaken, [new() { Name = "paidCosts", CurrencyId = dealing.CurrencyId, Amount = dealing.Amount, AccountId = dealing.CostAccountId }]),
            FinanceDealingKind.Payment => claim ? (FinanceEventType.GroupMoneyReceived, [Whole("received"), .. Settled("settled", true)]) : (FinanceEventType.GroupMoneyPaid, [.. Settled("settled", false), Whole("paid")]),
            _ => (FinanceEventType.GroupSetOff, (List<FinanceEventAmount>)[.. Settled("debt", false), .. Settled("claim", true)]),
        };
        if (dealing.Kind == FinanceDealingKind.Goods)
            fact.Stock = new()
            {
                Lots = dealing.Lots.Select(lot => new FinanceEventLot
                {
                    // The seller's own batch is found by its key, which is filled in just before posting.
                    Key = claim ? lot.LotId.ToString() : lot.BuyerKey, Number = lot.Number, ItemKey = lot.ItemKey, ItemName = lot.ItemName, Unit = lot.Unit, Quantity = lot.Quantity, Amount = lot.Amount,
                }).ToList(),
            };
        return fact;
    }

    /// <summary>Posts one side. A person who may not open the company learns only that its books cannot take it.</summary>
    private async Task<Result<Guid>> Post(FinanceEvent fact, Guid actor)
    {
        if (fact.Type == FinanceEventType.GroupGoodsSold)
        {
            var ids = fact.Stock.Lots.Select(lot => Guid.Parse(lot.Key)).ToList();
            var keys = await db.FinanceLots.AsNoTracking().Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id.ToString(), item => item.Key);
            foreach (var lot in fact.Stock.Lots) lot.Key = keys[lot.Key];
        }
        var name = await db.FinanceCompanies.Where(item => item.Id == fact.CompanyId).Select(item => item.LegalName).SingleAsync();
        var posted = await FinanceGroups.Post(db, events, fact, name);
        return posted.IsSuccess || await FinanceLedgerWork.IsMember(db, fact.CompanyId, actor) ? posted : Unopened(name, fact.Date);
    }

    private static Error Unopened(string name, DateOnly date) =>
        Error.Conflict("FinanceLedger.NotPosted", $"The books of {name} cannot take this on {date:d MMMM yyyy} yet. Ask a person of that company to look at it.");

    // ---- Cancelling ----

    public Task<Result<Guid>> AskCancellation(Guid companyId, Guid id, CancelFinanceDealingRequest request, Guid actor) =>
        Step(PermissionKeys.CanRequestFinanceGroupDealingCancellation, companyId, id, request.Version, actor, null, [FinanceDealingStatus.Accepted], async dealing =>
        {
            if (dealing.CancelCompanyId is not null) return Error.Conflict("FinanceLedger.Cancellation", "One of the companies already asked to cancel this dealing.");
            if (request.Date < dealing.Date) return Error.Validation("FinanceLedger.ReversalDate", "The cancellation cannot be dated before the dealing.");
            if (await StillSettled(dealing) is { } settled) return settled;
            return Said(request.Reason, reason => (dealing.CancelCompanyId, dealing.CancelDate, dealing.CancelReason, dealing.CancelAskedById) = (companyId, request.Date, reason, actor));
        });

    private async Task<Error> StillSettled(FinanceDealing dealing)
    {
        var number = await db.FinanceDealingParts.Where(part => part.SettlesId == dealing.Id && part.Dealing.Status != FinanceDealingStatus.Withdrawn && part.Dealing.Status != FinanceDealingStatus.Cancelled)
            .Select(part => (int?)part.Dealing.Number).FirstOrDefaultAsync();
        return number is { } first ? Error.Conflict("FinanceLedger.Cancellation", $"{Reference(first)} settles this dealing. Cancel or withdraw that one first.") : null;
    }

    /// <summary>The other company agrees, which takes both sides back at once, or refuses and the dealing stays.</summary>
    public Task<Result<Guid>> AnswerCancellation(Guid companyId, Guid id, AnswerFinanceDealingCancellationRequest request, Guid actor) =>
        Step(PermissionKeys.CanAcceptFinanceGroupDealingCancellation, companyId, id, request.Version, actor, null, [FinanceDealingStatus.Accepted], async dealing =>
        {
            if (dealing.CancelCompanyId is not { } asked) return Error.Conflict("FinanceLedger.Cancellation", "Nobody asked to cancel this dealing.");
            if (asked == companyId) return Error.Conflict("FinanceLedger.DealingSide", "Only the other company can answer this.");
            if (!request.Agree)
                return Said(request.Reason, reason => (dealing.Remark, dealing.CancelCompanyId, dealing.CancelDate, dealing.CancelReason, dealing.CancelAskedById) = (reason, null, null, null, null));
            if (dealing.CancelAskedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must agree to a cancellation you asked for.");
            if (await StillSettled(dealing) is { } settled) return settled;
            var words = $"Cancelled {Reference(dealing.Number)}: {dealing.CancelReason}";
            if (words.Length > 500) words = words[..500];
            await FinanceGroupAccess.Lock(db, dealing.ClaimCompanyId, dealing.DebtCompanyId);
            foreach (var posting in await db.FinanceDealingPostings.AsNoTracking().Where(item => item.DealingId == dealing.Id).OrderBy(item => item.CompanyId == dealing.ClaimCompanyId).ToListAsync())
            {
                var undone = await ledger.ReverseAgreed(posting.EntryId, dealing.CancelDate!.Value, words, dealing.CancelAskedById!.Value, actor);
                var name = await db.FinanceCompanies.Where(item => item.Id == posting.CompanyId).Select(item => item.LegalName).SingleAsync();
                if (undone.IsFailure) return await FinanceLedgerWork.IsMember(db, posting.CompanyId, actor) ? Error.Conflict("FinanceLedger.NotPosted", $"In the books of {name}: {undone.Errors[0].Description}") : Unopened(name, dealing.CancelDate.Value);
                db.FinanceDealingPostings.Add(new() { Id = Guid.NewGuid(), DealingId = dealing.Id, CompanyId = posting.CompanyId, EntryId = undone.Value });
            }
            (dealing.Status, dealing.CancelAcceptedById) = (FinanceDealingStatus.Cancelled, actor);
            return null;
        });
}

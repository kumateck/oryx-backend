using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Lists and details of expense documents, the history of boxes, prepaid costs and projects, and the proof that all of them equal the ledger.</summary>
public sealed class FinanceExpenseViews(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error NoDocument = Error.NotFound("FinanceLedger.Expense", "The document was not found.");

    /// <summary>The key that shows all documents of a kind.</summary>
    public static string KeyFor(FinanceExpenseKind kind) => kind switch
    {
        FinanceExpenseKind.Claim => PermissionKeys.CanViewFinanceExpenseClaims,
        FinanceExpenseKind.Advance or FinanceExpenseKind.AdvanceReturn => PermissionKeys.CanViewFinanceStaffAdvances,
        FinanceExpenseKind.ServiceBill => PermissionKeys.CanViewFinanceServiceBills,
        FinanceExpenseKind.PrepaidEnd => PermissionKeys.CanViewFinancePrepaidCosts,
        FinanceExpenseKind.ProjectCapitalise or FinanceExpenseKind.ProjectFinish => PermissionKeys.CanViewFinanceProjects,
        _ => PermissionKeys.CanViewFinancePettyCash,
    };

    /// <summary>One's own are the documents one made and those about one's own money.</summary>
    private IQueryable<FinanceExpenseDocument> Of(Guid companyId, FinanceExpenseKind[] kinds, Guid? ownOf) => db.FinanceExpenseDocuments.AsNoTracking().IgnoreAutoIncludes()
        .Where(item => item.CompanyId == companyId && kinds.Contains(item.Kind) && (ownOf == null || item.CreatedById == ownOf || item.Employee.UserId == ownOf));

    /// <param name="ownOf">Only the documents of this person. Drafts of others are never shown.</param>
    /// <param name="about">A box, an advance, a prepaid cost, a project or a claim's employee.</param>
    public async Task<Result<Paginateable<List<FinanceExpenseDocumentDto>>>> List(Guid companyId, FinanceExpenseKind[] kinds, Guid? ownOf, FinanceExpenseStatus? status, Guid? about, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var documents = Of(companyId, kinds, ownOf).Where(item => (status == null || item.Status == status) && (item.Status != FinanceExpenseStatus.Draft || item.CreatedById == actor)
            && (about == null || item.BoxId == about || item.AdvanceId == about || item.PrepaidId == about || item.ProjectId == about || item.EmployeeId == about));
        if (!string.IsNullOrEmpty(search))
        {
            var number = int.TryParse(search.Split('-')[^1], out var parsed) ? parsed : (int?)null;
            documents = documents.Where(item => item.Title.ToLower().Contains(search) || item.PartyName.ToLower().Contains(search) || item.Document.ToLower().Contains(search)
                || (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(search) || number != null && item.Number == number);
        }
        var found = await FinanceLedgerPages.Of(documents.Include(item => item.Employee).Include(item => item.Box).Include(item => item.Project).Include(item => item.CreatedBy).Include(item => item.Currency)
            .Include(item => item.Lines).ThenInclude(line => line.Currency).AsSplitQuery().OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var open = await StaffItems(companyId, found.Data);
        return new Paginateable<List<FinanceExpenseDocumentDto>>
        {
            Data = found.Data.Select(item => Fill(new FinanceExpenseDocumentDto(), item, open.GetValueOrDefault(item.Id))).ToList(), PageIndex = found.PageIndex, PageCount = found.PageCount,
            TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private static T Fill<T>(T row, FinanceExpenseDocument item, List<FinanceItemState> open) where T : FinanceExpenseDocumentDto
    {
        (row.Id, row.Kind, row.Number, row.Status, row.Date, row.Title) = (item.Id, item.Kind, FinanceExpenseDocument.NumberOf(item.Kind, item.Number), item.Status, item.Date, item.Title);
        row.Who = item.Employee is not null ? $"{item.Employee.FirstName} {item.Employee.LastName}" : item.PartyName ?? item.Box?.Name ?? (item.Project is null ? null : $"{item.Project.Code} {item.Project.Name}");
        row.Totals = item.Lines.Count > 0
            ? item.Lines.GroupBy(line => line.CurrencyId).Select(group => new FinanceMoneyDto { Currency = Option(group.First().Currency), Amount = group.Sum(line => line.Amount) }).ToList()
            : item is { Amount: { } amount, Currency: not null } ? [new() { Currency = Option(item.Currency), Amount = amount }] : [];
        (row.CreatedBy, row.CreatedById, row.CreatedAt, row.DueDate, row.PaidOn) = ($"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", item.CreatedById, item.CreatedAt, item.DueDate, item.PaidOn);
        if (item.Kind == FinanceExpenseKind.Advance) row.Open = open?.Sum(state => state.CurrencyOpen);
        if (item.Kind == FinanceExpenseKind.Claim && open is not null) row.Settled = open.All(state => state.Open == 0);
        return row;
    }

    private static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency currency) => new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };

    /// <summary>What each claim or advance brought into the books and what is open of it. One that is not in the books, or was reversed, is left out.</summary>
    private async Task<Dictionary<Guid, List<FinanceItemState>>> StaffItems(Guid companyId, List<FinanceExpenseDocument> documents)
    {
        var sources = documents.Where(item => item.Kind is FinanceExpenseKind.Claim or FinanceExpenseKind.Advance && item.Status == FinanceExpenseStatus.Approved).ToDictionary(item => FinanceExpenseDocument.Source(item.Id));
        if (sources.Count == 0) return [];
        var keys = sources.Keys.ToList();
        var entries = await db.FinanceEntries.Where(entry => entry.CompanyId == companyId && entry.Status == FinanceEntryStatus.Posted && keys.Contains(entry.Event.SourceKey)).Select(entry => new { entry.Id, entry.Event.SourceKey }).ToListAsync();
        var ids = entries.Select(entry => entry.Id).ToList();
        // A claim that an advance paid for has a line on the account of advances too, which owes nobody anything.
        var states = (await FinanceMatching.States(db, companyId, lines => lines.Where(line => ids.Contains(line.EntryId) && (line.Account.Control == FinanceAccountRole.StaffClaims || line.Debit > 0)))).ToLookup(state => state.EntryId);
        return entries.ToDictionary(entry => sources[entry.SourceKey].Id, entry => states[entry.Id].ToList());
    }

    public async Task<Result<FinanceExpenseDetailDto>> Document(Guid companyId, Guid id, FinanceExpenseKind[] kinds, Guid? ownOf, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var item = await Of(companyId, kinds, ownOf).Where(row => row.Id == id && (row.Status != FinanceExpenseStatus.Draft || row.CreatedById == actor))
            .Include(row => row.Employee).Include(row => row.Box).Include(row => row.Project).Include(row => row.CreatedBy).Include(row => row.DecidedBy).Include(row => row.PaidBy).Include(row => row.Currency).Include(row => row.Advance)
            .Include(row => row.Account).Include(row => row.Receipt).Include(row => row.ServiceMemo)
            .Include(row => row.Lines.OrderBy(line => line.Order)).ThenInclude(line => line.Currency).Include(row => row.Lines).ThenInclude(line => line.Category).Include(row => row.Lines).ThenInclude(line => line.Project).Include(row => row.Lines).ThenInclude(line => line.CostCentre)
            .Include(row => row.Lines).ThenInclude(line => line.Receipt).Include(row => row.Lines).ThenInclude(line => line.Allowance).Include(row => row.Lines).ThenInclude(line => line.Account).AsSplitQuery().FirstOrDefaultAsync();
        if (item is null) return NoDocument;
        var company = await db.FinanceCompanies.AsNoTracking().Include(row => row.LedgerCurrency).SingleAsync(row => row.Id == companyId);
        var source = FinanceExpenseDocument.Source(id);
        var fact = await db.FinanceEvents.AsNoTracking().Where(row => row.CompanyId == companyId && row.SourceKey == source).Select(row => new { row.Id, row.Status, row.WaitReason, row.DismissReason }).FirstOrDefaultAsync();
        var detail = Fill(new FinanceExpenseDetailDto(), item, (await StaffItems(companyId, [item])).GetValueOrDefault(id));
        (detail.Version, detail.LedgerCurrency, detail.EmployeeId, detail.IsOwnWork, detail.IsMine) = (item.Version, Option(company.LedgerCurrency), item.EmployeeId, FinanceExpenseApproval.IsOwn(item, actor), item.Employee?.UserId == actor);
        (detail.Document, detail.ServiceMemoId, detail.ServiceMemo, detail.BoxId, detail.Box) = (item.Document, item.ServiceMemoId, item.ServiceMemo?.MemoNumber, item.BoxId, item.Box?.Name);
        (detail.AdvanceId, detail.Advance, detail.PrepaidId) = (item.AdvanceId, item.Advance is null ? null : FinanceExpenseDocument.NumberOf(item.Advance.Kind, item.Advance.Number), item.PrepaidId);
        (detail.ProjectId, detail.Project, detail.Account) = (item.ProjectId, item.Project is null ? null : $"{item.Project.Code} {item.Project.Name}", Name(item.Account));
        (detail.Expected, detail.Receipt, detail.PaidBy) = (item.Expected, Receipt(item.Receipt), item.PaidBy is null ? null : $"{item.PaidBy.FirstName} {item.PaidBy.LastName}");
        (detail.DecidedBy, detail.DecidedAt, detail.DecisionReason, detail.AcceptedWarnings) = (item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", item.DecidedAt, item.DecisionReason, item.AcceptedWarnings);
        if (item.PartyKey is not null) detail.PartyId = await db.FinanceParties.Where(party => party.CompanyId == companyId && party.Key == item.PartyKey).Select(party => (Guid?)party.Id).FirstOrDefaultAsync();
        if (item.Status is FinanceExpenseStatus.Draft or FinanceExpenseStatus.Submitted) detail.Warnings = await new FinanceExpenseWarnings(db, ledger, company).Of(item, today);
        detail.WaitReason = fact?.Status switch
        {
            FinanceEventStatus.Waiting => fact.WaitReason ?? "It will be in the books in a moment.", FinanceEventStatus.Dismissed => $"Finance set it aside: {fact.DismissReason}", _ => null,
        };
        if (fact is not null) detail.Entry = await db.FinanceEntries.Where(entry => entry.EventId == fact.Id).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefaultAsync();
        detail.Lines = item.Lines.OrderBy(line => line.Order).Select(line => new FinanceExpenseLineDto
        {
            Order = line.Order, Date = line.Date, CategoryId = line.CategoryId, Category = line.Category.Name, ProjectId = line.ProjectId, Project = line.Project is null ? null : $"{line.Project.Code} {line.Project.Name}",
            CostCentreId = line.CostCentreId, CostCentre = line.CostCentre is null ? null : $"{line.CostCentre.Code} {line.CostCentre.Name}", Description = line.Description, Currency = Option(line.Currency), Amount = line.Amount, Merchant = line.Merchant, ReceiptNumber = line.ReceiptNumber, Receipt = Receipt(line.Receipt), NoReceiptReason = line.NoReceiptReason,
            AllowanceId = line.AllowanceId, Allowance = line.Allowance?.Place, AllowanceIsTaxed = line.Allowance?.IsTaxed ?? false, ToDate = line.ToDate, Days = line.Days, SpreadMonths = line.SpreadMonths, SpreadFrom = line.SpreadFrom, Account = Name(line.Account),
        }).ToList();
        return detail;
    }

    private static string Name(FinanceAccount account) => account is null ? null : $"{account.Number} {account.Name}";
    private static FinanceExpenseReceiptDto Receipt(FinanceExpenseReceipt receipt) => receipt is null ? null : new() { Id = receipt.Id, Name = receipt.Name, ContentType = receipt.ContentType, Size = receipt.Size };

    /// <summary>What happened to one box, prepaid cost or project, newest first.</summary>
    public async Task<Result<Paginateable<List<FinanceExpenseMoveDto>>>> History(Guid companyId, FinanceExpenseRegister register, Guid id, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceExpenseMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Register == register && move.ItemId == id)
            .OrderByDescending(move => move.Entry.Date).ThenByDescending(move => move.Entry.Number).ThenBy(move => move.Order).Select(move => new FinanceExpenseMoveDto
            {
                Id = move.Id, EntryId = move.EntryId, EntryNumber = move.Entry.Number!.Value, Date = move.Entry.Date, Description = move.Line == null ? move.Entry.Reason : move.Line.Description,
                Account = move.Account == null ? null : move.Account.Number + " " + move.Account.Name, Category = move.Line == null ? null : move.Line.Category.Name, CurrencyAmount = move.CurrencyAmount, Currency = move.Currency.Symbol, Amount = move.Amount,
            }), page, pageSize);
    }

    /// <summary>
    /// Claims, advances, petty cash and prepaid costs beside their ledger accounts on one day. What was entered by hand, without one of
    /// these records, is counted by itself, so nothing hides in a difference.
    /// </summary>
    public async Task<Result<FinanceExpenseBalancesDto>> Balances(Guid companyId, DateOnly asOf, Guid actor)
    {
        // One snapshot for the records and the ledger, so an entry posted in between cannot make them disagree.
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        FinanceAccountRole?[] staff = [FinanceAccountRole.StaffClaims, FinanceAccountRole.StaffAdvances], kept = [FinanceAccountRole.PettyCash, FinanceAccountRole.PrepaidCosts];
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && (staff.Contains(item.Control) || kept.Contains(item.Register))).OrderBy(item => item.Number).ToListAsync();
        var posted = db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf);
        var totals = await posted.Where(line => staff.Contains(line.Account.Control) || kept.Contains(line.Account.Register)).GroupBy(line => line.AccountId)
            .Select(group => new { group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToDictionaryAsync(item => item.Key, item => item.Balance);
        // Open items of a document, less what was matched with them up to the day.
        var items = await posted.Where(line => staff.Contains(line.Account.Control)).Select(line => new
        {
            Use = line.Account.Control!.Value, Ours = line.Entry.Event.SourceKey.StartsWith("expense:") || line.Entry.ReversesEntry.Event.SourceKey.StartsWith("expense:"),
            Left = line.Debit - line.Credit - db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.Amount),
        }).Where(item => item.Left != 0).ToListAsync();
        var moves = await db.FinanceExpenseMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Register != FinanceExpenseRegister.Project && move.Entry.Date <= asOf).GroupBy(move => move.Register)
            .Select(group => new { group.Key, Amount = group.Sum(move => move.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
        var byHand = await posted.Where(line => kept.Contains(line.Account.Register) && !db.FinanceExpenseMoves.Any(move => move.EntryId == line.EntryId)).GroupBy(line => line.Account.Register)
            .Select(group => new { Use = group.Key!.Value, Amount = group.Sum(line => line.Debit - line.Credit) }).ToDictionaryAsync(item => item.Use, item => item.Amount);
        var waiting = await db.FinanceEvents.AsNoTracking().Where(fact => fact.CompanyId == companyId && fact.Status == FinanceEventStatus.Waiting && fact.Date <= asOf && fact.Type >= FinanceEventType.StaffClaimApproved && fact.Type <= FinanceEventType.PrepaidCostUsed)
            .GroupBy(fact => fact.Type).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(item => item.Key, item => item.Count);
        int Waits(params FinanceEventType[] types) => types.Sum(type => waiting.GetValueOrDefault(type));

        FinanceExpenseBalanceDto Row(FinanceAccountRole use, decimal records, decimal hand, int waits)
        {
            // What the company owes its staff reads as a plain amount, not as a negative one.
            var side = use == FinanceAccountRole.StaffClaims ? -1 : 1;
            var own = accounts.Where(item => (item.Control ?? item.Register) == use).ToList();
            var balance = own.Sum(item => totals.GetValueOrDefault(item.Id));
            return new()
            {
                Use = use, Accounts = own.Count == 0 ? null : string.Join(", ", own.Select(item => $"{item.Number} {item.Name}")), Records = side * records, ByHand = side * hand, Ledger = side * balance, Waiting = waits, Agrees = records + hand == balance,
            };
        }
        FinanceExpenseBalanceDto Staff(FinanceAccountRole use, int waits) => Row(use, items.Where(item => item.Use == use && item.Ours).Sum(item => item.Left), items.Where(item => item.Use == use && !item.Ours).Sum(item => item.Left), waits);
        var rows = new List<FinanceExpenseBalanceDto>
        {
            Staff(FinanceAccountRole.StaffClaims, Waits(FinanceEventType.StaffClaimApproved, FinanceEventType.StaffClaimPaid)),
            Staff(FinanceAccountRole.StaffAdvances, Waits(FinanceEventType.StaffAdvancePaid, FinanceEventType.StaffAdvanceReturned)),
            Row(FinanceAccountRole.PettyCash, moves.GetValueOrDefault(FinanceExpenseRegister.PettyCash), byHand.GetValueOrDefault(FinanceAccountRole.PettyCash), Waits(FinanceEventType.PettyCashSpent, FinanceEventType.PettyCashMoved, FinanceEventType.PettyCashCounted)),
            Row(FinanceAccountRole.PrepaidCosts, moves.GetValueOrDefault(FinanceExpenseRegister.PrepaidCost), byHand.GetValueOrDefault(FinanceAccountRole.PrepaidCosts), Waits(FinanceEventType.ServiceBilled, FinanceEventType.PrepaidCostUsed)),
        };
        return new FinanceExpenseBalancesDto
        {
            AsOf = asOf, Rows = rows, Agrees = rows.All(row => row.Agrees),
            Currency = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
        };
    }

    /// <summary>Approved service memos of daily work that are not marked as paid there, for the bill form.</summary>
    public async Task<Result<List<FinanceServiceMemoDto>>> Memos(Guid companyId, string searchQuery, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower() ?? "";
        return await db.ServiceMemos.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Approved && !item.Paid && (item.MemoNumber + " " + item.ServiceProvider.Name).ToLower().Contains(search)).OrderByDescending(item => item.IssuedDate).ThenBy(item => item.Id).Take(50)
            .Select(item => new FinanceServiceMemoDto
            {
                Id = item.Id, Number = item.MemoNumber, Provider = item.ServiceProvider.Name, Agreed = item.AgreedServiceCharge + item.AgreedMaterialsCost,
                Currency = new FinanceOptionDto { Id = item.ServiceQuotation.Currency.Id, Name = item.ServiceQuotation.Currency.Name, Symbol = item.ServiceQuotation.Currency.Symbol },
            }).ToListAsync();
    }
}

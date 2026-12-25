using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>Reads loans, trade credit, guarantees, their payments, what is due and the proof against the ledger. It changes nothing.</summary>
public sealed class FinanceFundingViews(ApplicationDbContext db)
{
    private static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency item) => new() { Id = item.Id, Name = item.Name, Symbol = item.Symbol };
    private static string Name(DOMAIN.Entities.Users.User user) => user is null ? null : $"{user.FirstName} {user.LastName}";

    public async Task<Result<Paginateable<List<FinanceFundingRowDto>>>> List(Guid companyId, FinanceFundingGroup group, FinanceFundingStatus? status, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var kinds = Kinds(group); var search = Text(searchQuery)?.ToLower();
        var rows = db.FinanceFundings.AsNoTracking().Where(item => item.CompanyId == companyId && kinds.Contains(item.Kind) && (status == null || item.Status == status)
            && (search == null || item.Number.ToLower().Contains(search) || item.Purpose.ToLower().Contains(search) || item.Bank.Name.ToLower().Contains(search) || item.Beneficiary != null && item.Beneficiary.Name.ToLower().Contains(search)));
        var found = await FinanceLedgerPages.Of(rows.OrderBy(item => item.Status == FinanceFundingStatus.Closed || item.Status == FinanceFundingStatus.Rejected || item.Status == FinanceFundingStatus.Cancelled)
            .ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => item.Id), page, pageSize);
        var full = (await Whole().Where(item => found.Data.Contains(item.Id)).ToListAsync()).ToDictionary(item => item.Id);
        var data = found.Data.Select(id => Row(full[id], new FinanceFundingRowDto())).ToList();
        return new Paginateable<List<FinanceFundingRowDto>>
        {
            Data = data, PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private IQueryable<FinanceFunding> Whole() => db.FinanceFundings.AsNoTracking().AsSplitQuery().Include(item => item.Bank).Include(item => item.Beneficiary).Include(item => item.Currency)
        .Include(item => item.Terms).Include(item => item.Steps).Include(item => item.Documents);

    private static T Row<T>(FinanceFunding item, T row) where T : FinanceFundingRowDto
    {
        var terms = item.Latest(); var live = item.Steps.Live(); var ended = item.Status is FinanceFundingStatus.Closed or FinanceFundingStatus.Rejected or FinanceFundingStatus.Cancelled;
        (row.Id, row.Kind, row.Number, row.Purpose, row.Bank, row.Beneficiary, row.Currency) = (item.Id, item.Kind, item.Number, item.Purpose, item.Bank.Name, item.Beneficiary?.Name, Option(item.Currency));
        (row.Amount, row.StartDate, row.EndDate, row.Status) = (terms.Amount, item.StartDate, terms.EndDate, item.Status);
        row.Open = FinanceFundingLedger.IsLoan(item.Kind) ? Changes(live).Sum(change => change.Amount)
            : item.Kind == FinanceFundingKind.ImportCollection ? item.Documents.Where(papers => papers.Status is FinanceDocumentsStatus.Waiting or FinanceDocumentsStatus.Accepted).Sum(papers => papers.Amount)
            : ended ? 0 : Math.Max(0, terms.Ceiling() - live.Sum(FinanceFundingStepKind.Paid) - live.Sum(FinanceFundingStepKind.Called));
        return row;
    }

    public async Task<Result<FinanceFundingDto>> Read(Guid companyId, FinanceFundingGroup group, Guid id, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var kinds = Kinds(group);
        var item = await Whole().Include(funding => funding.Facility).Include(funding => funding.Pays).ThenInclude(credit => credit.Terms).Include(funding => funding.CreatedBy).Include(funding => funding.DecidedBy).Include(funding => funding.Orders)
            .Include(funding => funding.Terms).ThenInclude(terms => terms.CreatedBy).Include(funding => funding.Terms).ThenInclude(terms => terms.DecidedBy)
            .Include(funding => funding.Steps).ThenInclude(step => step.CreatedBy).Include(funding => funding.Steps).ThenInclude(step => step.Entry)
            .Include(funding => funding.Documents).ThenInclude(papers => papers.CreatedBy).Include(funding => funding.Documents).ThenInclude(papers => papers.AnsweredBy)
            .FirstOrDefaultAsync(funding => funding.Id == id && funding.CompanyId == companyId && kinds.Contains(funding.Kind));
        if (item is null) return NotFound(group);
        var live = item.Steps.Live(); var loan = group == FinanceFundingGroup.Loans;
        var row = Row(item, new FinanceFundingDto
        {
            BankReference = item.BankReference, FacilityId = item.FacilityId, Facility = item.Facility?.Name, Security = item.Security, RelatedParty = item.RelatedParty, Variable = item.Variable, Revolving = item.Revolving, DayBasis = item.DayBasis,
            Plan = item.Plan, RepayEveryMonths = item.RepayEveryMonths, InterestEveryMonths = item.InterestEveryMonths, DeferredDays = item.DeferredDays, MarginPercent = item.MarginPercent, Papers = item.Papers, Guarantee = item.Guarantee,
            AppliedOn = item.AppliedOn, IssuedOn = item.IssuedOn, ClosedOn = item.ClosedOn, ClosingEvidence = item.ClosingEvidence, CreatedById = item.CreatedById, CreatedBy = Name(item.CreatedBy), DecidedBy = Name(item.DecidedBy), DecisionReason = item.DecisionReason,
            Pays = item.Pays is null ? null : Link(item.Pays, today), InterestThrough = live.Max(step => step.InterestTo),
            LedgerCurrency = await db.FinanceCompanies.Where(company => company.Id == companyId).Select(company => new FinanceOptionDto { Id = company.LedgerCurrency.Id, Name = company.LedgerCurrency.Name, Symbol = company.LedgerCurrency.Symbol }).SingleAsync(),
            Currencies = await Currencies(),
        });
        row.Terms = item.Terms.OrderByDescending(terms => terms.Version).Select(terms => Terms(item, terms)).ToList();
        row.Current = Terms(item, item.On(today));
        row.PaidBy = (await db.FinanceFundings.AsNoTracking().AsSplitQuery().Include(other => other.Terms).Include(other => other.Steps).Where(other => other.PaysId == id && other.Status != FinanceFundingStatus.Rejected && other.Status != FinanceFundingStatus.Cancelled)
            .OrderBy(other => other.Number).ToListAsync()).Select(other => Link(other, today)).ToList();
        var balances = await FinanceFundingLedger.Balances(db, id);
        // Deposits at the bank and fees still to spread are debits; everything owed is a credit. Each is shown above zero.
        row.Balances = FinanceFundingLedger.Uses.Where(role => balances.TryGetValue(role, out var held) && (held.Amount != 0 || held.Ledger != 0))
            .Select(role => (role, sign: role is FinanceAccountRole.MarginDeposits or FinanceAccountRole.LoanFeesToSpread ? 1 : -1)).Select(use => new FinanceFundingBalanceDto { Role = use.role, Amount = use.sign * balances[use.role].Amount, Ledger = use.sign * balances[use.role].Ledger }).ToList();
        if (loan && item.Status == FinanceFundingStatus.Approved) row.Schedule = Schedule(item, live, balances, today);
        var undone = item.Steps.Select(step => step.UndoesStepId).OfType<Guid>().ToHashSet();
        row.Steps = item.Steps.OrderByDescending(step => step.Order).Select(step => new FinanceFundingStepDto
        {
            Id = step.Id, Kind = step.Kind, Date = step.Date, Amount = step.Amount, InterestFrom = step.InterestFrom, InterestTo = step.InterestTo, Reference = step.Reference, Note = step.Note, Undone = undone.Contains(step.Id), Undoes = step.UndoesStepId is not null,
            CreatedBy = Name(step.CreatedBy), EntryId = step.EntryId, EntryNumber = step.Entry.Number,
        }).ToList();
        var shipments = await FinanceFundingOrders.Shipments(db, item.Documents.Select(papers => papers.ShipmentId).OfType<Guid>().ToList());
        row.Documents = item.Documents.OrderByDescending(papers => papers.ReceivedOn).ThenByDescending(papers => papers.CreatedAt).Select(papers => new FinanceFundingDocumentsDto
        {
            Id = papers.Id, Reference = papers.Reference, ReceivedOn = papers.ReceivedOn, ReplyBy = papers.ReplyBy, Amount = papers.Amount, Differences = papers.Differences, Shipment = papers.ShipmentId is { } shipment ? shipments.GetValueOrDefault(shipment) : null,
            Status = papers.Status, AnsweredOn = papers.AnsweredOn, DueOn = papers.DueOn, AnswerReason = papers.AnswerReason, CreatedById = papers.CreatedById, CreatedBy = Name(papers.CreatedBy), AnsweredBy = Name(papers.AnsweredBy),
        }).ToList();
        var orders = (await FinanceFundingOrders.Read(db, item.Orders.Select(order => order.PurchaseOrderId).ToList())).ToDictionary(order => order.Id);
        row.Orders = item.Orders.OrderBy(order => order.Code, StringComparer.Ordinal).Select(order => (saved: order, now: orders.GetValueOrDefault(order.PurchaseOrderId))).Select(order => new FinanceFundingOrderDto
        {
            PurchaseOrderId = order.saved.PurchaseOrderId, Code = order.saved.Code, Total = order.now?.Total ?? order.saved.Total, Supplier = order.now?.Supplier, Currency = order.now?.Currency,
            Changes = item.Status is FinanceFundingStatus.Closed or FinanceFundingStatus.Cancelled or FinanceFundingStatus.Rejected ? [] : FinanceFundingOrders.Changes(order.saved, order.now),
        }).ToList();
        row.Payments = await Payments(db.FinanceFundingPayments.Where(payment => payment.FundingId == id));
        if (item.Status == FinanceFundingStatus.AwaitingApproval) row.OwnMayApprove = await OwnMayApprove(db, companyId, Document(group), item.CreatedAt);
        foreach (var terms in row.Terms.Where(terms => terms.Status == FinanceDecision.AwaitingApproval))
            terms.OwnMayApprove = await OwnMayApprove(db, companyId, Document(group, terms: true), item.Terms.Single(saved => saved.Id == terms.Id).CreatedAt);
        foreach (var papers in row.Documents)
            papers.OwnMayApprove = await OwnMayApprove(db, companyId, "trade-documents", item.Documents.Single(saved => saved.Id == papers.Id).CreatedAt);
        return row;
    }

    private static FinanceFundingLinkDto Link(FinanceFunding item, DateOnly today) => new()
    {
        Id = item.Id, Number = item.Number, Kind = item.Kind, Status = item.Status, Available = FinanceFundingLedger.IsLoan(item.Kind) && item.Status == FinanceFundingStatus.Approved ? Math.Max(0, FinanceFundingBooks.Available(item, today)) : 0,
    };

    private static FinanceFundingTermsDto Terms(FinanceFunding funding, FinanceFundingTerms item) => new()
    {
        Id = item.Id, Version = item.Version, FromDate = item.FromDate, Amount = item.Amount, EndDate = item.EndDate, Rate = item.Rate, ReferenceRate = item.ReferenceRate, Instalments = item.Instalments, OnDemand = item.OnDemand, TolerancePercent = item.TolerancePercent,
        LatestShipmentOn = item.LatestShipmentOn, Reason = item.Reason, Status = item.Status, WaitsForBank = item.Status == FinanceDecision.Approved && !Counts(funding.Kind, item), ConfirmedOn = item.ConfirmedOn, ConfirmationReference = item.ConfirmationReference,
        CreatedById = item.CreatedById, CreatedBy = Name(item.CreatedBy), DecidedBy = Name(item.DecidedBy), DecisionReason = item.DecisionReason,
    };

    private static List<FinanceLoanScheduleRowDto> Schedule(FinanceFunding loan, List<FinanceFundingStep> live, Dictionary<FinanceAccountRole, FinanceFundingBalance> balances, DateOnly today) =>
        FinanceLoanMath.Schedule(Open(loan, live), Changes(live), Rates(loan), loan.DayBasis, loan.InterestEveryMonths == 0 ? [] : FinanceLoanMath.DueDays(loan.StartDate, null, loan.InterestEveryMonths, loan.Latest().EndDate),
            -balances.GetValueOrDefault(FinanceAccountRole.InterestPayable).Amount, live.Sum(FinanceFundingStepKind.InterestAccrued), today);

    /// <summary>What a loan owes on a day, to compare with the bank's advice before a repayment is entered.</summary>
    public async Task<Result<FinanceLoanPositionDto>> Position(Guid companyId, Guid id, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (await Load(db, companyId, id, FinanceFundingGroup.Loans) is not { } loan) return NotFound(FinanceFundingGroup.Loans);
        if (!Day(asOf)) return Error.Validation("FinanceLedger.FundingDates", "Choose the day.");
        var held = new FinanceFundingBooks.FundingHeld(await FinanceFundingLedger.Balances(db, id), loan.CurrencyId, 2);
        var due = FinanceFundingBooks.Due(loan, held, asOf.AddDays(-1));
        return new FinanceLoanPositionDto
        {
            Principal = held.Owed, Due = Open(loan, loan.Steps.Live()).Where(item => item.DueOn <= asOf).Sum(item => item.Principal), Interest = -held.Of(FinanceAccountRole.InterestPayable) + due.Interest, FeesLeft = held.Of(FinanceAccountRole.LoanFeesToSpread) - due.FeeShare,
        };
    }

    public async Task<Result<Paginateable<List<FinanceFundingPaymentDto>>>> PaymentList(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var found = await FinanceLedgerPages.Of(db.FinanceFundingPayments.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status)).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => item.Id), page, pageSize);
        return new Paginateable<List<FinanceFundingPaymentDto>>
        {
            Data = await Payments(db.FinanceFundingPayments.Where(item => found.Data.Contains(item.Id))), PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow,
            StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private async Task<List<FinanceFundingPaymentDto>> Payments(IQueryable<FinanceFundingPayment> wanted)
    {
        var payments = await wanted.AsNoTracking().Include(item => item.Funding).ThenInclude(funding => funding.Bank).Include(item => item.Funding).ThenInclude(funding => funding.Currency).Include(item => item.Facility).ThenInclude(facility => facility.Bank)
            .Include(item => item.Facility).ThenInclude(facility => facility.Currency).Include(item => item.CreatedBy).Include(item => item.DecidedBy).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).ToListAsync();
        var symbols = payments.Count == 0 ? [] : await db.Currencies.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Symbol);
        return payments.Select(item =>
        {
            var form = FinanceFundingBooks.Form(item); var currency = item.Funding?.Currency ?? item.Facility.Currency; var other = form.BankCurrencyId is { } bank && bank != currency.Id;
            return new FinanceFundingPaymentDto
            {
                Id = item.Id, Kind = item.Kind, FundingId = item.FundingId, FundingKind = item.Funding?.Kind, FacilityId = item.FacilityId, DocumentsId = item.DocumentsId, For = item.Funding?.Number ?? item.Facility.Name, Bank = (item.Funding?.Bank ?? item.Facility.Bank).Name,
                Date = item.Date, Amount = item.Amount, Currency = currency.Symbol, BankAmount = other ? form.BankAmount : null, BankCurrency = other ? symbols.GetValueOrDefault(form.BankCurrencyId.Value) : null, Reference = item.Reference, Note = Text(form.Note),
                Parts = Parts(form).Where(part => part.Amount != 0).Select(part => new FinanceFundingPartDto { Name = part.Name, Amount = part.Amount }).ToList(), Status = item.Status, CreatedById = item.CreatedById, CreatedBy = Name(item.CreatedBy), CreatedAt = item.CreatedAt,
                DecidedBy = Name(item.DecidedBy), DecisionReason = item.DecisionReason,
            };
        }).ToList();
    }

    private static (string Name, decimal Amount)[] Parts(FinanceBankStepRequest form) => form switch
    {
        RepayFinanceLoanRequest repay => [("principal", repay.Principal), ("interest", repay.Interest), ("charge", repay.Charge)],
        FinanceBankFeeRequest fee => [(fee.Use switch { FinanceFeeUse.SpreadOverLoan => "feeToSpread", FinanceFeeUse.ImportCost => "importCost", _ => "fee" }, fee.Amount)],
        FinanceMarginRequest margin => [("margin", margin.Amount)], PayFinanceDocumentsRequest papers => [("fromMargin", papers.FromMargin), ("fromLoan", papers.FromLoan)],
        FinanceGuaranteeCallRequest call => [("called", call.Amount), ("fromMargin", call.FromMargin)], _ => [],
    };

    /// <summary>Compares the register with the accounts, use by use. Entries made by hand on these accounts are shown apart.</summary>
    public async Task<Result<FinanceFundingProofDto>> Proof(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await Compare(db, companyId, asOf);
        var names = (await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Funding != null).Select(item => new { item.Funding, item.Number, item.Name }).ToListAsync())
            .GroupBy(item => item.Funding!.Value).ToDictionary(group => group.Key, group => string.Join(", ", group.OrderBy(item => item.Number, StringComparer.Ordinal).Select(item => $"{item.Number} {item.Name}")));
        foreach (var row in rows) row.Account = names.GetValueOrDefault(row.Role);
        return new FinanceFundingProofDto
        {
            AsOf = asOf, Agrees = rows.All(Same), Rows = rows,
            Currency = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
        };
    }

    internal static bool Same(FinanceFundingProofRowDto row) => row.Register + row.ByHand == row.Ledger;

    internal static async Task<List<FinanceFundingProofRowDto>> Compare(ApplicationDbContext db, Guid companyId, DateOnly asOf)
    {
        var lines = FinanceCloseChecks.Posted(db, companyId, asOf).Where(line => line.Account.Funding != null);
        var ledger = await lines.GroupBy(line => line.Account.Funding).Select(group => new { Role = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var byHand = await lines.Where(line => !db.FinanceFundingMoves.Any(move => move.EntryId == line.EntryId)).GroupBy(line => line.Account.Funding).Select(group => new { Role = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var register = await db.FinanceFundingMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Entry.Date <= asOf).GroupBy(move => move.Role).Select(group => new { Role = group.Key, Balance = group.Sum(move => move.Ledger) }).ToListAsync();
        return FinanceFundingLedger.Uses.Select(role => new FinanceFundingProofRowDto
        {
            Role = role, Register = register.FirstOrDefault(item => item.Role == role)?.Balance ?? 0, ByHand = byHand.FirstOrDefault(item => item.Role == role)?.Balance ?? 0, Ledger = ledger.FirstOrDefault(item => item.Role == role)?.Balance ?? 0,
        }).ToList();
    }

    /// <summary>Everything about banks that is late or falls due within some days, the oldest first.</summary>
    public async Task<Result<List<FinanceDueDto>>> DueSoon(Guid companyId, DateOnly today, int? days, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (days is < 0 or > 366) return Error.Validation("FinanceLedger.FundingDates", "Look from 0 to 366 days ahead.");
        return await Due(db, companyId, today, days);
    }

    internal static async Task<List<FinanceDueDto>> Due(ApplicationDbContext db, Guid companyId, DateOnly today, int? days)
    {
        var until = today.AddDays(days ?? (await FinanceFundingSettingsService.Current(db, companyId)).DueSoonDays);
        var fundings = await db.FinanceFundings.AsNoTracking().AsSplitQuery().Include(item => item.Bank).Include(item => item.Currency).Include(item => item.Terms).Include(item => item.Steps).Include(item => item.Documents)
            .Where(item => item.CompanyId == companyId && (item.Status == FinanceFundingStatus.Approved || item.Status == FinanceFundingStatus.Applied || item.Status == FinanceFundingStatus.Issued)).ToListAsync();
        var due = new List<FinanceDueDto>();
        void Add(FinanceDueKind kind, DateOnly on, FinanceFunding item, decimal? amount, string name = null)
        {
            if (on <= until) due.Add(new() { Kind = kind, DueOn = on, Late = on < today, Name = name ?? item.Number, With = item.Bank.Name, Amount = amount, Currency = item.Currency.Symbol, RecordId = item.Id, RecordKind = item.Kind });
        }
        foreach (var item in fundings)
        {
            var live = item.Steps.Live(); var terms = item.Latest();
            if (FinanceFundingLedger.IsLoan(item.Kind))
            {
                foreach (var row in Schedule(item, live, await FinanceFundingLedger.Balances(db, item.Id), today))
                {
                    if (row.Principal > 0) Add(FinanceDueKind.Repayment, row.DueOn, item, row.Principal);
                    if (row.Interest > 0) Add(FinanceDueKind.LoanInterest, row.DueOn, item, row.Interest);
                }
                continue;
            }
            foreach (var papers in item.Documents)
                if (papers.Status == FinanceDocumentsStatus.Waiting) Add(FinanceDueKind.AnswerDocuments, papers.ReplyBy, item, papers.Amount, $"{item.Number}, papers {papers.Reference}");
                else if (papers.Status == FinanceDocumentsStatus.Accepted) Add(FinanceDueKind.PayDocuments, papers.DueOn!.Value, item, papers.Amount, $"{item.Number}, papers {papers.Reference}");
            var left = Math.Max(0, terms.Ceiling() - live.Sum(FinanceFundingStepKind.Paid) - live.Sum(FinanceFundingStepKind.Called));
            if (item.Kind == FinanceFundingKind.Guarantee) Add(FinanceDueKind.GuaranteeExpires, terms.EndDate, item, left);
            else if (left > 0)
            {
                if (terms.LatestShipmentOn is { } shipment && item.Documents.All(papers => papers.Status == FinanceDocumentsStatus.Refused)) Add(FinanceDueKind.LatestShipment, shipment, item, left);
                Add(FinanceDueKind.CreditExpires, terms.EndDate, item, left);
            }
        }
        foreach (var facility in await db.FinanceFacilities.AsNoTracking().Include(item => item.Limits).Include(item => item.Bank).Include(item => item.Currency).Where(item => item.CompanyId == companyId && item.ClosedOn == null).ToListAsync())
            if (facility.Limits.Where(item => item.Status == FinanceDecision.Approved).MaxBy(item => (item.FromDate, item.Version)) is { } limit && limit.ExpiresOn <= until)
                due.Add(new() { Kind = FinanceDueKind.FacilityExpires, DueOn = limit.ExpiresOn, Late = limit.ExpiresOn < today, Name = facility.Name, With = facility.Bank.Name, Amount = limit.Limit, Currency = facility.Currency.Symbol, RecordId = facility.Id });
        foreach (var covenant in await db.FinanceCovenants.AsNoTracking().Include(item => item.Tests).Include(item => item.Owner).Where(item => item.CompanyId == companyId && item.EndedOn == null).ToListAsync())
            if (FinanceCovenants.NextTest(covenant) is { } test && test <= until)
                due.Add(new() { Kind = FinanceDueKind.CovenantTest, DueOn = test, Late = test < today, Name = covenant.Name, With = Name(covenant.Owner), RecordId = covenant.Id });
        return due.OrderBy(item => item.DueOn).ThenBy(item => item.Name, StringComparer.Ordinal).ToList();
    }

    private Task<List<FinanceOptionDto>> Currencies() => db.Currencies.AsNoTracking().OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol }).ToListAsync();

    /// <summary>What a new facility, loan, credit or guarantee can choose from.</summary>
    public async Task<Result<FinanceFundingOptionsDto>> Options(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return new FinanceFundingOptionsDto
        {
            Currencies = await Currencies(),
            Names = await db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Name).Select(item => new FinanceNameDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            Facilities = await db.FinanceFacilities.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedOn == null).OrderBy(item => item.Name).Select(item => new FinanceFundingFacilityOptionDto { Id = item.Id, Name = item.Name, BankId = item.BankId, CurrencyId = item.CurrencyId }).ToListAsync(),
            Credits = await db.FinanceFundings.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Kind == FinanceFundingKind.LetterOfCredit || item.Kind == FinanceFundingKind.ImportCollection)
                && (item.Status == FinanceFundingStatus.Approved || item.Status == FinanceFundingStatus.Applied || item.Status == FinanceFundingStatus.Issued)).OrderBy(item => item.Number).Select(item => new FinanceFundingCreditOptionDto { Id = item.Id, Number = item.Number, CurrencyId = item.CurrencyId }).ToListAsync(),
        };
    }

    public async Task<Result<List<FinanceNameDto>>> Names(Guid companyId, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Name).Select(item => new FinanceNameDto { Id = item.Id, Name = item.Name }).ToListAsync() : FinanceLedgerWork.NoCompany;

    public async Task<Result<List<FinanceFundingSourceDto>>> Orders(Guid companyId, string search, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await FinanceFundingOrders.OrderOptions(db, search) : FinanceLedgerWork.NoCompany;

    public async Task<Result<List<FinanceFundingSourceDto>>> Shipments(Guid companyId, Guid fundingId, string search, Guid actor) =>
        !await FinanceLedgerWork.IsMember(db, companyId, actor) ? FinanceLedgerWork.NoCompany
        : !await db.FinanceFundings.AnyAsync(item => item.Id == fundingId && item.CompanyId == companyId) ? NotFound(FinanceFundingGroup.Credits) : await FinanceFundingOrders.ShipmentOptions(db, fundingId, search);
}

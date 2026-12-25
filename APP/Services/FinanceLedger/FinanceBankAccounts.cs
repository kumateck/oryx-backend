using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The bank accounts of a company. Adding one, and changing its limits, takes two people. See docs/finance-ledger.md.</summary>
public sealed class FinanceBankAccounts(ApplicationDbContext db)
{
    private const decimal Largest = 1_000_000_000_000m;
    internal static readonly Error NoBank = Error.NotFound("FinanceLedger.BankAccount", "The bank account was not found.");

    /// <summary>All but the last four characters are hidden. A number too short to hide shows nothing.</summary>
    internal static string Mask(string number) => string.IsNullOrEmpty(number) || number.Length < 8 ? "••••" : $"•••• {number[^4..]}";

    /// <summary>Letters and digits in capitals, without spaces and dashes, so one number is always written one way.</summary>
    internal static string Clean(string number) => new((number ?? "").Where(letter => letter is not (' ' or '-' or '.')).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Why the details of an account cannot be used, or null when they can.</summary>
    internal static Error Wrong(string bankName, string branch, string number, string swift, bool phone = false)
    {
        if (string.IsNullOrWhiteSpace(bankName) || bankName.Trim().Length > 100) return Error.Validation("FinanceLedger.BankName", "Enter the name of the bank or the operator, within 100 characters.");
        if (branch?.Trim().Length > 100) return Error.Validation("FinanceLedger.Branch", "Keep the branch within 100 characters.");
        var digits = phone && number?.Trim().StartsWith('+') == true ? number.Trim()[1..] : number;
        var clean = Clean(digits);
        if (clean.Length is < 5 or > 34 || !clean.All(char.IsAsciiLetterOrDigit) || phone && !clean.All(char.IsAsciiDigit))
            return Error.Validation("FinanceLedger.AccountNumber", phone ? "Enter the mobile number, 5 to 34 digits." : "Enter an account number of 5 to 34 letters and digits.");
        return string.IsNullOrWhiteSpace(swift) || swift.Trim().Length is 8 or 11 && swift.Trim().All(char.IsAsciiLetterOrDigit) ? null
            : Error.Validation("FinanceLedger.Swift", "A SWIFT code has 8 or 11 letters and digits.");
    }

    internal static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>An account payments can use now: approved and not closed.</summary>
    internal static async Task<Result<FinanceCompanyBankAccount>> InUse(ApplicationDbContext db, Guid companyId, Guid id)
    {
        var bank = await db.FinanceBankAccounts.AsNoTracking().Include(item => item.Currency).Include(item => item.LedgerAccount).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (bank is null) return NoBank;
        return bank.Status == FinanceDecision.Approved && bank.ClosedAt is null ? bank : Error.Conflict("FinanceLedger.BankAccountOff", $"{bank.Name} is not approved, or it is closed.");
    }

    public async Task<Result<List<FinanceBankAccountDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var accounts = await db.FinanceBankAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.ClosedAt != null).ThenBy(item => item.Status == FinanceDecision.Rejected).ThenBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new FinanceBankAccountDto
            {
                Id = item.Id, Name = item.Name, BankName = item.BankName, Branch = item.Branch, MaskedNumber = item.AccountNumber, Swift = item.Swift,
                Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
                LedgerAccountId = item.LedgerAccountId, LedgerAccountNumber = item.LedgerAccount.Number, LedgerAccountName = item.LedgerAccount.Name,
                PaymentLimit = item.PaymentLimit, DailyLimit = item.DailyLimit, NewPaymentLimit = item.NewPaymentLimit, NewDailyLimit = item.NewDailyLimit,
                LimitsAskedById = item.LimitsAskedById, LimitsAskedBy = item.LimitsAskedBy == null ? null : item.LimitsAskedBy.FirstName + " " + item.LimitsAskedBy.LastName,
                Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason, IsClosed = item.ClosedAt != null, Version = item.Version,
            }).ToListAsync();
        foreach (var item in accounts) item.MaskedNumber = Mask(item.MaskedNumber);
        return accounts;
    }

    public async Task<Result<FinanceBankNumberDto>> Number(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var number = await db.FinanceBankAccounts.Where(item => item.Id == id && item.CompanyId == companyId).Select(item => item.AccountNumber).FirstOrDefaultAsync();
        return number is null ? NoBank : new FinanceBankNumberDto { AccountNumber = number };
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceBankAccountRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceBankAccount, actor, companyId, async () =>
        {
            if (Text(request.Name) is not { Length: <= 100 } name) return Error.Validation("FinanceLedger.BankAccountName", "Give the account a name people know, within 100 characters.");
            if (Wrong(request.BankName, request.Branch, request.AccountNumber, request.Swift) is { } wrong) return wrong;
            if (WrongLimits(request.PaymentLimit, request.DailyLimit) is { } limits) return limits;
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the account.");
            var ledger = await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.LedgerAccountId && item.CompanyId == companyId);
            if (ledger is null || ledger.ClosedAt is not null || ledger.Type != FinanceAccountType.Asset || ledger.Control is not null || ledger.Stock is not null || ledger.Role is not (null or FinanceAccountRole.Bank))
                return Error.Validation("FinanceLedger.Account", "Choose an open asset account that has no other use.");
            var number = Clean(request.AccountNumber);
            var live = db.FinanceBankAccounts.Where(item => item.CompanyId == companyId && item.Status != FinanceDecision.Rejected);
            if (await live.AnyAsync(item => item.LedgerAccountId == ledger.Id)) return Error.Conflict("FinanceLedger.Account", $"{ledger.Number} {ledger.Name} already holds the money of another bank account. Each needs its own.");
            if (await live.AnyAsync(item => item.AccountNumber == number)) return Error.Conflict("FinanceLedger.AccountNumber", "This account number is already on the list.");
            var bank = new FinanceCompanyBankAccount
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Name = name, BankName = request.BankName.Trim(), Branch = Text(request.Branch), AccountNumber = number, Swift = Text(request.Swift)?.ToUpperInvariant(),
                CurrencyId = request.CurrencyId, LedgerAccountId = ledger.Id, PaymentLimit = request.PaymentLimit, DailyLimit = request.DailyLimit, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceBankAccounts.Add(bank);
            await db.SaveChangesAsync();
            return bank.Id;
        });

    /// <summary>Limits are always given: an empty limit must never mean that anything can be paid.</summary>
    private static Error WrongLimits(decimal payment, decimal daily) =>
        payment <= 0 || daily < payment || daily > Largest || decimal.Round(payment, 2) != payment || decimal.Round(daily, 2) != daily
            ? Error.Validation("FinanceLedger.Limits", "Enter the most for one payment, and for one day at least as much. Both above zero, with at most 2 decimals.") : null;

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        Change(decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceBankAccount : PermissionKeys.CanRejectFinanceBankAccount, companyId, id, null, actor, bank =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            // The same step decides a new account, and then new limits of one in use.
            if (bank.Status != FinanceDecision.AwaitingApproval && bank.NewPaymentLimit is null) return Error.Conflict("FinanceLedger.Decided", "Nothing here waits for a decision.");
            var asked = bank.Status == FinanceDecision.AwaitingApproval ? bank.CreatedById : bank.LimitsAskedById;
            if (decision == FinanceDecision.Approved && asked == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve what you entered.");
            if (bank.Status == FinanceDecision.AwaitingApproval)
                (bank.Status, bank.DecidedAt, bank.DecidedById, bank.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            else
            {
                if (decision == FinanceDecision.Approved) (bank.PaymentLimit, bank.DailyLimit) = (bank.NewPaymentLimit!.Value, bank.NewDailyLimit!.Value);
                (bank.LimitsDecidedById, bank.NewPaymentLimit, bank.NewDailyLimit) = (actor, null, null);
            }
            return null;
        });

    /// <summary>Asks for other limits. The old ones count until another person approves the new ones.</summary>
    public Task<Result<Guid>> AskLimits(Guid companyId, Guid id, ChangeFinanceBankLimitsRequest request, Guid actor) =>
        Change(PermissionKeys.CanEditFinanceBankAccountLimits, companyId, id, request.Version, actor, bank =>
        {
            if (WrongLimits(request.PaymentLimit, request.DailyLimit) is { } wrong) return wrong;
            if (bank.Status != FinanceDecision.Approved || bank.ClosedAt is not null) return Error.Conflict("FinanceLedger.BankAccountOff", "Only an approved, open bank account can get other limits.");
            (bank.NewPaymentLimit, bank.NewDailyLimit, bank.LimitsAskedById, bank.LimitsAskedAt) = (request.PaymentLimit, request.DailyLimit, actor, DateTime.UtcNow);
            return null;
        });

    /// <summary>No new payment, receipt or statement after this. Its history stays.</summary>
    public Task<Result<Guid>> Close(Guid companyId, Guid id, FinanceVersionRequest request, Guid actor) =>
        Change(PermissionKeys.CanCloseFinanceBankAccount, companyId, id, request.Version, actor, async bank =>
        {
            if (bank.Status != FinanceDecision.Approved || bank.ClosedAt is not null) return Error.Conflict("FinanceLedger.BankAccountOff", "Only an approved, open bank account can be closed.");
            if (await db.FinancePayments.AnyAsync(item => item.Run.BankAccountId == id && (item.Status == FinancePaymentStatus.Proposed || item.Status == FinancePaymentStatus.Approved || item.Status == FinancePaymentStatus.Sent)))
                return Error.Conflict("FinanceLedger.BankAccountBusy", "Payments from this account are not finished yet.");
            if (await db.FinanceMoneyRequests.AnyAsync(item => (item.BankAccountId == id || item.ToBankAccountId == id) && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.BankAccountBusy", "A receipt or a transfer of this account waits for approval. Decide it first.");
            (bank.ClosedAt, bank.ClosedById) = (DateTime.UtcNow, actor);
            return null;
        });

    private Task<Result<Guid>> Change(string key, Guid companyId, Guid id, int? version, Guid actor, Func<FinanceCompanyBankAccount, Error> change) => Change(key, companyId, id, version, actor, bank => Task.FromResult(change(bank)));

    private Task<Result<Guid>> Change(string key, Guid companyId, Guid id, int? version, Guid actor, Func<FinanceCompanyBankAccount, Task<Error>> change) =>
        FinanceLedgerWork.Write<Guid>(db, key, actor, companyId, async () =>
        {
            var bank = await db.FinanceBankAccounts.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (bank is null) return NoBank;
            if (version is not null && bank.Version != version) return Error.Conflict("FinanceLedger.Changed", "Someone changed this bank account. Refresh and try again.");
            if (await change(bank) is { } refused) return refused;
            bank.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Why a ledger account that holds the money of a bank account cannot get another use or be closed.</summary>
    internal static async Task<Error> Linked(ApplicationDbContext db, Guid ledgerAccountId) =>
        await db.FinanceBankAccounts.AnyAsync(item => item.LedgerAccountId == ledgerAccountId && item.Status != FinanceDecision.Rejected && item.ClosedAt == null)
            ? Error.Conflict("FinanceLedger.BankLinked", "This account holds the money of a bank account. Close the bank account first.") : null;
}

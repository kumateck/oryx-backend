using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>A bill as a payment sees it now.</summary>
internal sealed record FinancePayable(FinanceItemState Item, decimal InPayments, FinancePaymentHold Hold, FinancePartyBankDetail Detail, bool InUse)
{
    public decimal Available => Math.Max(0, Item.CurrencyOpen - InPayments);
}

/// <summary>The checks every payment passes when it is prepared, approved and sent. They read again each time, because bills, holds and bank details change in between.</summary>
internal static class FinancePaymentRules
{
    /// <summary>Payments that keep their part of a bill: proposed, approved or with the bank.</summary>
    public static readonly FinancePaymentStatus[] Live = [FinancePaymentStatus.Proposed, FinancePaymentStatus.Approved, FinancePaymentStatus.Sent];
    private static readonly FinancePaymentStatus[] Going = [FinancePaymentStatus.Approved, FinancePaymentStatus.Sent, FinancePaymentStatus.Paid];

    /// <summary>What payments not finished yet take from bills, by bill.</summary>
    public static Task<Dictionary<Guid, decimal>> Reserved(ApplicationDbContext db, IReadOnlyCollection<Guid> lines, IReadOnlyCollection<Guid> exceptPayments = null) =>
        db.FinancePaymentItems.Where(item => lines.Contains(item.EntryLineId) && Live.Contains(item.Payment.Status) && (exceptPayments == null || !exceptPayments.Contains(item.PaymentId)))
            .GroupBy(item => item.EntryLineId).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);

    public static async Task<List<FinancePayable>> Look(ApplicationDbContext db, Guid companyId, IReadOnlyCollection<Guid> lines, FinancePaymentMethod method, IReadOnlyCollection<Guid> exceptPayments = null)
    {
        var items = await FinanceMatching.Items(db, companyId, lines);
        var parties = items.Select(item => item.PartyId).OfType<Guid>().Distinct().ToList();
        var accounts = items.Select(item => item.AccountId).Distinct().ToList();
        var used = await db.FinanceAccounts.Where(item => accounts.Contains(item.Id) && item.Role == item.Control && item.ClosedAt == null).Select(item => item.Id).ToListAsync();
        var reserved = await Reserved(db, lines, exceptPayments);
        var holds = await db.FinancePaymentHolds.AsNoTracking().Where(item => item.CompanyId == companyId && item.ReleasedAt == null && parties.Contains(item.PartyId)).ToListAsync();
        var details = method == FinancePaymentMethod.Cheque ? [] : await db.FinancePartyBankDetails.AsNoTracking()
            .Where(item => item.CompanyId == companyId && item.Method == method && item.Status == FinanceDecision.Approved && item.EndedAt == null && parties.Contains(item.PartyId)).ToListAsync();
        return items.Select(item => new FinancePayable(item, reserved.GetValueOrDefault(item.Id),
            holds.FirstOrDefault(hold => hold.EntryLineId == item.Id) ?? holds.FirstOrDefault(hold => hold.PartyId == item.PartyId && hold.EntryLineId == null),
            details.FirstOrDefault(detail => detail.PartyId == item.PartyId && detail.CurrencyId == item.CurrencyId), used.Contains(item.AccountId))).ToList();
    }

    /// <summary>Why a bill cannot be paid on a day, or null when it can.</summary>
    public static string Blocked(FinancePayable bill, FinancePaymentMethod method, DateOnly day, int newDetailDays)
    {
        if (bill.Item.PartyId is null) return "It has no supplier name, so ORYX cannot say who is paid.";
        if (bill.Item.Signed > 0) return "It is a payment or a credit, not a bill.";
        if (!bill.InUse) return "Its account is no longer used for suppliers or other creditors.";
        if (bill.Hold is not null) return $"Stopped: {bill.Hold.Reason}";
        if (bill.Item.CurrencyOpen <= 0) return "Nothing is open on it.";
        if (bill.Available <= 0) return "Other payments that are not finished already take all of it.";
        if (method == FinancePaymentMethod.Cheque) return null;
        if (bill.Detail is null) return $"The supplier has no approved {(method == FinancePaymentMethod.Transfer ? "bank" : "mobile money")} details in this currency.";
        return FinancePartyBankDetails.UsableFrom(bill.Detail.DecidedAt!.Value, newDetailDays) is var from && from > day ? $"The supplier's new bank details can be used from {from:d MMMM yyyy}." : null;
    }

    /// <summary>What an amount is about worth in the currency of the bank account. A payment in another currency needs an approved rate for its limit.</summary>
    public static async Task<Result<decimal>> InBank(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company, FinanceCompanyBankAccount bank, Guid currency, decimal amount, DateOnly day)
    {
        if (currency == bank.CurrencyId) return amount;
        var (from, to) = (await ledger.RateOn(company, currency, day), await ledger.RateOn(company, bank.CurrencyId, day));
        if (from.IsFailure) return from.Error;
        if (to.IsFailure) return to.Error;
        var value = FinanceLedgerService.InLedger(amount, currency, from.Value.Rate, 10);
        var rate = to.Value.Rate;
        return Math.Round(rate is null ? value : rate.BaseCurrencyId == bank.CurrencyId ? value / rate.Rate : value * rate.Rate, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The difference between what the bank moved and what a bill in another currency was worth goes to exchange differences. An amount
    /// far from the approved rate is a typing mistake far more often than a rate, so it is refused before it becomes a gain or a loss.
    /// </summary>
    public static async Task<Error> FarFromRate(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company, FinanceCompanyBankAccount bank, decimal moved, Guid currency, decimal amount, DateOnly day)
    {
        if (currency == bank.CurrencyId) return null;
        var worth = await InBank(db, ledger, company, bank, currency, amount, day);
        if (worth.IsFailure) return worth.Error;
        var most = (await FinancePaymentSetup.Settings(db, company.Id)).RateDifferencePercent / 100m;
        return Math.Abs(moved - worth.Value) <= worth.Value * most ? null : Error.Validation("FinanceLedger.BankAmount",
            $"By the approved rate it is about {worth.Value:#,##0.00}, and {moved:#,##0.00} was entered. Check the amount, or have a newer rate approved first.");
    }

    /// <summary>Why payments break a limit of the bank account, or null. Payments of other runs on the same day count too.</summary>
    public static async Task<Error> OverLimit(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company, FinanceCompanyBankAccount bank, IReadOnlyCollection<FinancePayment> payments, DateOnly day, bool sending)
    {
        decimal total = 0;
        foreach (var payment in payments)
        {
            var worth = await InBank(db, ledger, company, bank, payment.CurrencyId, payment.Amount, day);
            if (worth.IsFailure) return worth.Error;
            if (worth.Value > bank.PaymentLimit) return Error.Conflict("FinanceLedger.PaymentLimit", $"Payment {payment.Order} is more than one payment from {bank.Name} may be: {bank.PaymentLimit:#,##0.00}.");
            total += worth.Value;
        }
        var ids = payments.Select(item => item.Id).ToList();
        var others = db.FinancePayments.Where(item => item.Run.BankAccountId == bank.Id && !ids.Contains(item.Id));
        // Sending counts what really goes out that day, so runs planned for different days cannot get around the limit together.
        var (start, end) = (day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        others = sending ? others.Where(item => item.SentAt >= start && item.SentAt < end && (item.Status == FinancePaymentStatus.Sent || item.Status == FinancePaymentStatus.Paid)) : others.Where(item => item.Run.PayDate == day && Going.Contains(item.Status));
        foreach (var other in await others.GroupBy(item => item.CurrencyId).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToListAsync())
        {
            var worth = await InBank(db, ledger, company, bank, other.Key, other.Amount, day);
            if (worth.IsFailure) return worth.Error;
            total += worth.Value;
        }
        return total <= bank.DailyLimit ? null : Error.Conflict("FinanceLedger.DailyLimit", $"With the other payments of {day:d MMMM yyyy}, {total:#,##0.00} would leave {bank.Name}. The most for one day is {bank.DailyLimit:#,##0.00}.");
    }

    /// <summary>Checks payments again before they go a step further: the bills, the holds, the bank details they were prepared with, and the limits.</summary>
    public static async Task<Error> Refused(ApplicationDbContext db, FinanceLedgerService ledger, FinancePaymentRun run, FinanceCompanyBankAccount bank, IReadOnlyCollection<FinancePayment> payments, DateOnly day, bool sending)
    {
        var bills = (await Look(db, run.CompanyId, payments.SelectMany(item => item.Items).Select(item => item.EntryLineId).Distinct().ToList(), run.Method, payments.Select(item => item.Id).ToList())).ToDictionary(item => item.Item.Id);
        var days = (await FinancePaymentSetup.Settings(db, run.CompanyId)).NewBankDetailDays;
        var asked = new Dictionary<Guid, decimal>();
        foreach (var payment in payments)
            foreach (var item in payment.Items)
            {
                var bill = bills.GetValueOrDefault(item.EntryLineId);
                asked[item.EntryLineId] = asked.GetValueOrDefault(item.EntryLineId) + item.Amount;
                var why = bill is null ? "A bill was not found." : Blocked(bill, run.Method, day, days)
                    ?? (run.Method != FinancePaymentMethod.Cheque && bill.Detail.Id != payment.BankDetailId ? "The supplier's bank details were replaced after this payment was prepared." : null)
                    ?? (asked[item.EntryLineId] > bill.Available ? $"Only {bill.Available:#,##0.00########} of a bill is still open." : null);
                if (why is not null) return Error.Conflict("FinanceLedger.PaymentBlocked", $"Payment {payment.Number}: {why} {(sending ? "Record it as not paid, then prepare it again." : "Leave it out, or put this right first.")}");
            }
        return await OverLimit(db, ledger, await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == run.CompanyId), bank, payments, day, sending);
    }
}

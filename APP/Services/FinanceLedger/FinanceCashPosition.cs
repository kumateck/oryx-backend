using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What is in the bank accounts and what open invoices and bills will bring and take in the next weeks, by currency. It is worked out
/// from what is recorded only: wages, taxes and loans are not in it until they are bills. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceCashPosition(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly FinancePaymentStatus[] UnderWay = [FinancePaymentStatus.Approved, FinancePaymentStatus.Sent];
    private static readonly FinanceAccountRole?[] Uses = [FinanceAccountRole.Customers, FinanceAccountRole.Suppliers, FinanceAccountRole.OtherCreditors];

    public async Task<Result<FinanceCashPositionDto>> Get(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var weeks = (await FinancePaymentSetup.Settings(db, companyId)).ForecastWeeks;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var banks = await db.FinanceBankAccounts.AsNoTracking().Include(item => item.Currency).Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved && item.ClosedAt == null).OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync();
        var payments = await db.FinancePayments.AsNoTracking().Where(item => item.CompanyId == companyId && UnderWay.Contains(item.Status)).Select(item => new { item.Run.BankAccountId, item.Run.PayDate, item.CurrencyId, item.Amount }).ToListAsync();
        var answer = new FinanceCashPositionDto { AsOf = today };
        foreach (var bank in banks)
        {
            var going = 0m;
            var known = true;
            foreach (var part in payments.Where(item => item.BankAccountId == bank.Id).GroupBy(item => item.CurrencyId))
            {
                var worth = await FinancePaymentRules.InBank(db, ledger, company, bank, part.Key, part.Sum(item => item.Amount), today);
                if (worth.IsFailure) known = false; else going += worth.Value;
            }
            var covered = await db.FinanceBankStatements.Where(item => item.BankAccountId == bank.Id).MaxAsync(item => (DateOnly?)item.ToDate);
            var balance = await FinanceBankBooks.Lines(db, bank, company.LedgerCurrencyId).Where(item => item.Date <= today).SumAsync(item => item.Amount);
            answer.Accounts.Add(new()
            {
                Id = bank.Id, Name = bank.Name, Currency = Option(bank.Currency), LedgerBalance = balance, StatementDate = covered, StatementBalance = covered is null ? null : await db.FinanceBankStatementLines.Where(item => item.BankAccountId == bank.Id && item.Date <= covered).SumAsync(item => item.Amount),
                PaymentsUnderWay = known ? going : null, Available = known ? balance - going : null, ReconciledTo = await FinanceBankBooks.SignedTo(db, bank.Id),
            });
        }

        var items = await db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && Uses.Contains(line.Account.Control)
                && line.Debit - line.Credit != (db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Sum(part => (decimal?)part.Amount) ?? 0))
            .Select(line => new { line.Id, line.CurrencyId, Customer = line.Account.Control == FinanceAccountRole.Customers, IsDebit = line.Debit > 0, Due = line.DueDate ?? line.Entry.Date, line.CurrencyAmount, Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Sum(part => (decimal?)part.CurrencyAmount) ?? 0 })
            .ToListAsync();
        var reserved = await db.FinancePaymentItems.Where(item => item.CompanyId == companyId && UnderWay.Contains(item.Payment.Status)).GroupBy(item => item.EntryLineId).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
        var used = banks.Select(item => item.CurrencyId).Concat(items.Select(item => item.CurrencyId)).Concat(payments.Select(item => item.CurrencyId)).Distinct().ToList();
        var currencies = await db.Currencies.AsNoTracking().Where(item => used.Contains(item.Id)).OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync();
        foreach (var currency in currencies)
        {
            var row = new FinanceCashForecastDto { Currency = Option(currency), Balance = answer.Accounts.Where(item => item.Currency.Id == currency.Id).Sum(item => item.LedgerBalance), Weeks = Enumerable.Range(0, weeks).Select(week => new FinanceCashWeekDto { Start = today.AddDays(7 * week) }).ToList() };
            foreach (var payment in payments.Where(item => item.CurrencyId == currency.Id)) row.Weeks[Math.Clamp((payment.PayDate.DayNumber - today.DayNumber) / 7, 0, weeks - 1)].OutInPayments += payment.Amount;
            foreach (var item in items.Where(item => item.CurrencyId == currency.Id))
            {
                var open = Math.Max(0, item.CurrencyAmount - Math.Abs(item.Taken) - reserved.GetValueOrDefault(item.Id));
                var days = item.Due.DayNumber - today.DayNumber;
                var week = days < 0 ? 0 : days / 7;
                if (item.Customer != item.IsDebit) { if (item.Customer) row.NotMatchedFromCustomers += open; else row.NotMatchedWithSuppliers += open; }
                else if (item.Customer)
                {
                    if (days < 0) row.LateFromCustomers += open;
                    if (week >= weeks) row.LaterIn += open; else row.Weeks[week].In += open;
                }
                else
                {
                    if (days < 0) row.LateToSuppliers += open;
                    if (week >= weeks) row.LaterOut += open; else row.Weeks[week].OutDue += open;
                }
            }
            var closing = row.Balance;
            foreach (var week in row.Weeks) week.Closing = closing += week.In - week.OutInPayments - week.OutDue;
            answer.Currencies.Add(row);
        }
        return answer;
    }

    private static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency currency) => new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };
}

using System.Security.Cryptography;
using System.Text;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Brings in bank statements. A file is accepted only when it fits what is already there: its lines and balances agree, and it starts
/// where the statements before it ended. So the lines of an account always add up to the balance the bank gives.
/// </summary>
public sealed class FinanceBankStatements(ApplicationDbContext db)
{
    private const int Shown = 20;

    public async Task<Result<Paginateable<List<FinanceBankStatementDto>>>> List(Guid companyId, Guid bankAccountId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceBankStatements.AsNoTracking().Where(item => item.CompanyId == companyId && item.BankAccountId == bankAccountId).OrderByDescending(item => item.ToDate).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceBankStatementDto
        {
            Id = item.Id, FileName = item.FileName, Format = item.Format, FromDate = item.FromDate, ToDate = item.ToDate, Opening = item.Opening, Closing = item.Closing, NewLines = item.NewLines, KnownLines = item.KnownLines,
            CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
        }), page, pageSize);
    }

    /// <summary>Reads a file and says what it would bring in, or why it cannot. Nothing is saved.</summary>
    public async Task<Result<FinanceStatementPreviewDto>> Preview(Guid companyId, Guid bankAccountId, ImportFinanceBankStatementRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var bank = await FinanceBankAccounts.InUse(db, companyId, bankAccountId);
        if (bank.IsFailure) return bank.Error;
        var (file, problem, fresh, known) = await Fit(bank.Value, request);
        return new FinanceStatementPreviewDto
        {
            Format = file.Format, Headings = file.Headings, Columns = file.Columns, Problem = problem, FromDate = file.FromDate, ToDate = file.ToDate, Opening = file.Opening, Closing = file.Closing, NewLines = fresh.Count(item => item.Order > 0), KnownLines = known,
            Lines = file.Lines.Take(Shown).Select(item => new FinanceStatementLineDto { Date = item.Date, Amount = item.Amount, Reference = item.Reference, Description = item.Description }).ToList(),
        };
    }

    public Task<Result<Guid>> Import(Guid companyId, Guid bankAccountId, ImportFinanceBankStatementRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanImportFinanceBankStatement, actor, companyId, async () =>
        {
            var bank = await FinanceBankAccounts.InUse(db, companyId, bankAccountId);
            if (bank.IsFailure) return bank.Error;
            if (FinanceBankAccounts.Text(request.FileName) is not { Length: <= 200 } name) return Error.Validation("FinanceLedger.FileName", "The file needs a name of at most 200 characters.");
            var (file, problem, fresh, known) = await Fit(bank.Value, request);
            if (problem is not null) return Error.Validation("FinanceLedger.Statement", problem);
            var statement = new FinanceBankStatement
            {
                Id = Guid.NewGuid(), CompanyId = companyId, BankAccountId = bankAccountId, FileName = name, Format = file.Format, Hash = FinancePaymentFiles.Hash(request.FileContent), Content = request.FileContent, FromDate = file.FromDate!.Value,
                ToDate = file.ToDate!.Value, Opening = file.Opening!.Value, Closing = file.Closing!.Value, NewLines = fresh.Count(item => item.Order > 0), KnownLines = known, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceBankStatements.Add(statement);
            foreach (var line in fresh) (line.Id, line.CompanyId, line.BankAccountId, line.StatementId) = (Guid.NewGuid(), companyId, bankAccountId, statement.Id);
            db.FinanceBankStatementLines.AddRange(fresh);
            await db.SaveChangesAsync();
            return statement.Id;
        });

    /// <summary>Reads the file and works out which of its lines are new. A file can repeat days an earlier one had, or go on in the middle of a day.</summary>
    private async Task<(FinanceStatementFile File, string Problem, List<FinanceBankStatementLine> Fresh, int Known)> Fit(FinanceCompanyBankAccount bank, ImportFinanceBankStatementRequest request)
    {
        var file = FinanceStatementFiles.Read(request.FileContent, request.Columns, request.Opening, request.Closing, request.CoversTo);
        (FinanceStatementFile, string, List<FinanceBankStatementLine>, int) No(string why) => (file, why, [], 0);
        if (file.Problem is not null) return No(file.Problem);
        if (file.AccountNumber is not null && !Same(file.AccountNumber, bank.AccountNumber)) return No($"This statement is for another account, not for {bank.Name}.");
        if (file.Currency is not null && FinanceBankBooks.Code(bank.Currency) is { } code && code != file.Currency) return No($"This statement is in {file.Currency}, and {bank.Name} is kept in {code}.");
        var (from, to) = (file.FromDate!.Value, file.ToDate!.Value);
        if (to > DateOnly.FromDateTime(DateTime.UtcNow)) return No("The statement goes on after today.");
        var hash = FinancePaymentFiles.Hash(request.FileContent);
        if (await db.FinanceBankStatements.AnyAsync(item => item.BankAccountId == bank.Id && item.Hash == hash)) return No("This file was already brought in.");
        var signed = await FinanceBankBooks.SignedTo(db, bank.Id);
        var covered = await db.FinanceBankStatements.Where(item => item.BankAccountId == bank.Id).MaxAsync(item => (DateOnly?)item.ToDate);
        if (covered is null)
        {
            var first = Marked(file, []);
            // The first statement starts with money that was there before. One line stands for it, on the day before.
            if (file.Opening != 0)
                first.Insert(0, new() { Order = 0, Date = from.AddDays(-1), Amount = file.Opening!.Value, Description = "Balance before the first statement", Fingerprint = Mark(from.AddDays(-1), file.Opening.Value, "opening", null, 1) });
            return (file, null, first, 0);
        }
        if (from < await db.FinanceBankStatements.Where(item => item.BankAccountId == bank.Id).MinAsync(item => item.FromDate)) return No("It starts before the first statement of this account. Statements are brought in from the oldest to the newest.");
        var lines = db.FinanceBankStatementLines.AsNoTracking().Where(item => item.BankAccountId == bank.Id);
        var (before, all) = (await lines.Where(item => item.Date < from).SumAsync(item => item.Amount), await lines.SumAsync(item => item.Amount));
        var upTo = await lines.Where(item => item.Date <= to).SumAsync(item => item.Amount);
        var present = await lines.Where(item => item.Date >= from && item.Date <= to).Select(item => new { item.Date, item.Amount, item.Reference, item.Description, item.Fingerprint }).ToListAsync();
        List<FinanceBankStatementLine> fresh = null;
        var known = 0;
        if (file.Opening == before)
        {
            var marks = present.Select(item => item.Fingerprint).ToHashSet();
            var marked = Marked(file, []);
            var added = marked.Where(item => !marks.Contains(item.Fingerprint)).ToList();
            if (upTo + added.Sum(item => item.Amount) == file.Closing) (fresh, known) = (added, marked.Count - added.Count);
        }
        if (fresh is null && from >= covered && file.Opening == all)
            // It goes on where the last one ended, on the same day. An equal line is then really another one.
            fresh = Marked(file, present.GroupBy(item => (item.Date, item.Amount, item.Reference, item.Description)).ToDictionary(group => group.Key, group => group.Count()));
        if (fresh is null)
            return No(file.Opening == before || file.Opening == all ? "Its lines are not the same as those already here for the same days. Check that it is a complete statement in the same format as before."
                : $"It starts with {file.Opening:#,##0.00}, but the statements already here give {before:#,##0.00} at the start of {from:d MMMM yyyy}. A statement in between may be missing.");
        if (signed is { } day && fresh.Any(item => item.Date <= day)) return No($"It brings new lines on or before {day:d MMMM yyyy}, and that time is already agreed. Open that reconciliation again first.");
        return fresh.Count == 0 && to <= covered ? No("Everything in this file is already here.") : (file, null, fresh, known);
    }

    /// <summary>The number in the file can carry the bank code in front or the currency behind it.</summary>
    private static bool Same(string file, string own)
    {
        var parts = file.Split('/').Select(FinanceBankAccounts.Clean).Append(FinanceBankAccounts.Clean(file.Replace("/", ""))).Where(item => item.Length >= 5);
        return parts.Any(item => item == own || item.EndsWith(own, StringComparison.Ordinal) || own.EndsWith(item, StringComparison.Ordinal) || item.Length == own.Length + 3 && item.StartsWith(own, StringComparison.Ordinal));
    }

    private static List<FinanceBankStatementLine> Marked(FinanceStatementFile file, Dictionary<(DateOnly, decimal, string, string), int> seen)
    {
        var lines = new List<FinanceBankStatementLine>();
        foreach (var line in file.Lines)
        {
            var same = (line.Date, line.Amount, line.Reference, line.Description);
            var turn = seen[same] = seen.GetValueOrDefault(same) + 1;
            lines.Add(new() { Order = lines.Count + 1, Date = line.Date, Amount = line.Amount, Reference = line.Reference, Description = line.Description, Fingerprint = Mark(line.Date, line.Amount, line.Reference, line.Description, turn) });
        }
        return lines;
    }

    private static string Mark(DateOnly date, decimal amount, string reference, string description, int turn) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{date:yyyy-MM-dd}|{amount:0.##########}|{reference}|{description}|{turn}"))));
}

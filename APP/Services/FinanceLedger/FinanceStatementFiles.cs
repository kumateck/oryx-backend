using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>A line as the file has it. Money that came in is above zero.</summary>
internal sealed record FinanceFileLine(DateOnly Date, decimal Amount, string Reference, string Description);

/// <summary>What a statement file says. When something is wrong, only <see cref="Problem"/> is sure.</summary>
internal sealed class FinanceStatementFile
{
    public FinanceStatementFormat Format { get; init; }
    public string Problem { get; set; }
    public List<string> Headings { get; init; } = [];
    public FinanceStatementColumns Columns { get; init; }
    /// <summary>The account and the currency the file is about, when it says so.</summary>
    public string AccountNumber { get; set; }
    public string Currency { get; set; }
    public decimal? Opening { get; set; }
    public decimal? Closing { get; set; }
    public DateOnly? ToDate { get; set; }
    public List<FinanceFileLine> Lines { get; init; } = [];
    public DateOnly? FromDate => Lines.Count > 0 ? Lines.Min(item => item.Date) : ToDate;
}

/// <summary>
/// Reads bank statements: CSV, MT940 and camt.053. It knows nothing of the database. A file it does not fully understand gives a
/// problem in words, never a guess, because a line read wrongly would look like money.
/// </summary>
internal static partial class FinanceStatementFiles
{
    private const int MostLines = 20_000;
    public const int MostCharacters = 5_000_000;

    public static FinanceStatementFile Read(string text, FinanceStatementColumns columns, decimal? opening, decimal? closing, DateOnly? coversTo)
    {
        text = (text ?? "").TrimStart('\uFEFF').ReplaceLineEndings("\n");
        FinanceStatementFile file;
        if (string.IsNullOrWhiteSpace(text)) return new() { Problem = "The file is empty." };
        if (text.Length > MostCharacters) return new() { Problem = "The file is too large. Ask the bank for a shorter period." };
        if (text.Contains('\0')) return new() { Problem = "This is not a text file. Choose a CSV, MT940 or camt.053 file, not a spreadsheet or a PDF." };
        try
        {
            file = text.TrimStart().StartsWith('<') ? Camt(text) : text.Contains(":60F:") || text.Contains(":60M:") ? Mt940(text) : Csv(text, columns, opening, closing);
        }
        // Amounts too large for a decimal, or dates that do not exist. The message of the error is not shown or logged, as it can hold the text.
        catch (Exception error) when (error is OverflowException or FormatException or ArgumentException) { return new() { Problem = "The file has an amount or a date ORYX cannot read." }; }
        if (file.Problem is not null) return file;
        if (file.Lines.Count > MostLines) file.Problem = $"The file has more than {MostLines:#,##0} lines. Ask the bank for a shorter period.";
        else if (file.Lines.Any(item => item.Date.Year is < 2000 or > 2100)) file.Problem = "The file has a date outside 2000 to 2100.";
        else if (file.Lines.Any(item => decimal.Round(item.Amount, 4) != item.Amount || Math.Abs(item.Amount) >= 1_000_000_000_000m)) file.Problem = "The file has an amount ORYX cannot keep.";
        if (file.Problem is not null) return file;
        if (file.Lines.Count > 0 && file.Lines.Max(item => item.Date) is var last && (file.ToDate is null || file.ToDate < last)) file.ToDate = last;
        if (coversTo is { } day) { if (day < file.ToDate) file.Problem = $"The file has lines up to {file.ToDate:d MMMM yyyy}, so it covers at least that day."; else file.ToDate = day; }
        if (file.Problem is null && file.ToDate is null) file.Problem = "The file has no lines and does not say which day it covers.";
        if (file.Problem is null && file.Opening + file.Lines.Sum(item => item.Amount) != file.Closing)
            file.Problem = $"The opening balance {file.Opening:#,##0.00} and the lines add up to {file.Opening + file.Lines.Sum(item => item.Amount):#,##0.00}, but the closing balance is {file.Closing:#,##0.00}.";
        return file;
    }

    private static readonly Dictionary<string, string[]> Known = new()
    {
        ["date"] = ["booking date", "transaction date", "posting date", "post date", "entry date", "txn date", "trans date", "date", "value date"], ["amount"] = ["amount", "transaction amount", "txn amount"],
        ["in"] = ["credit", "credits", "money in", "deposit", "deposits", "credit amount", "paid in", "cr"], ["out"] = ["debit", "debits", "money out", "withdrawal", "withdrawals", "debit amount", "paid out", "dr"],
        ["balance"] = ["balance", "running balance", "closing balance", "available balance", "book balance"], ["reference"] = ["reference", "ref", "ref no", "reference no", "reference number", "transaction id", "transaction reference", "cheque no", "cheque number"],
        ["description"] = ["description", "details", "transaction details", "narration", "narrative", "particulars", "remarks", "memo"],
    };

    private static FinanceStatementFile Csv(string text, FinanceStatementColumns chosen, decimal? opening, decimal? closing)
    {
        var rows = Rows(text, Separator(text));
        if (rows is null) return new() { Format = FinanceStatementFormat.Csv, Problem = "A quote mark in the file is not closed." };
        var head = rows.Take(40).ToList().FindIndex(row => Find(row, "date") is not null && (Find(row, "amount") ?? Find(row, "in") ?? Find(row, "out")) is not null);
        // Without headings it knows, it shows the first full row, so a person can say what each column is.
        var names = rows.Count == 0 ? [] : rows[head >= 0 ? head : rows.Take(40).ToList() is var first ? first.FindIndex(row => row.Count == first.Max(other => other.Count)) : 0];
        var columns = chosen ?? (head < 0 ? null : new FinanceStatementColumns
        {
            Date = Find(names, "date")!.Value, Amount = Find(names, "amount"), MoneyIn = Find(names, "amount") is null ? Find(names, "in") : null, MoneyOut = Find(names, "amount") is null ? Find(names, "out") : null,
            Balance = Find(names, "balance"), Reference = Find(names, "reference"), Description = Find(names, "description"),
        });
        var file = new FinanceStatementFile { Format = FinanceStatementFormat.Csv, Headings = [.. names], Columns = columns, Opening = opening, Closing = closing };
        if (columns is null) { file.Problem = "ORYX does not know the headings of this file. Say which column holds what."; return file; }
        if (columns.Date < 1 || columns.Amount is null && columns.MoneyIn is null && columns.MoneyOut is null || columns.Amount is not null && (columns.MoneyIn ?? columns.MoneyOut) is not null)
        {
            file.Problem = "Choose the column of the date, and one column for the amount or one for each direction.";
            return file;
        }
        string Cell(List<string> row, int? column) => column is { } at && at >= 1 && at <= row.Count ? row[at - 1].Trim() : "";
        var body = rows.Select((row, index) => (Row: row, Line: index + 1)).Skip(head >= 0 ? head + 1 : 0).Where(item => item.Row.Any(cell => cell.Trim() != "")).ToList();
        string Money(List<string> row) => Cell(row, columns.Amount) + Cell(row, columns.MoneyIn) + Cell(row, columns.MoneyOut);
        // Totals and opening rows have no date. A row with money and no date that is none of these is not skipped silently.
        var formats = columns.DateFormat is { Length: > 0 } format ? [format] : DateFormats;
        var data = body.Where(item => formats.Any(other => Day(Cell(item.Row, columns.Date), other) is not null)).ToList();
        if (data.Count == 0) { file.Problem = "No row has a date ORYX can read in the chosen column. Check the column and the way dates are written."; return file; }
        foreach (var (row, line) in body.Where(item => item.Line > data[0].Line && !data.Contains(item)))
            if (Money(row).Any(char.IsAsciiDigit) && !row.Any(cell => Summary().IsMatch(cell))) { file.Problem = $"Row {line} has an amount but no date ORYX can read."; return file; }
        var readings = formats.Select(other => (Format: other, Days: data.Select(item => Day(Cell(item.Row, columns.Date), other)).ToList())).Where(item => item.Days.All(day => day is not null)).ToList();
        if (readings.Count == 0) { file.Problem = "The dates in this file are written in more than one way."; return file; }
        if (readings.Skip(1).Any(item => !item.Days.SequenceEqual(readings[0].Days)))
        {
            file.Problem = $"The date \"{Cell(data[0].Row, columns.Date)}\" can be read in two ways. Say whether the day or the month comes first.";
            return file;
        }
        columns.DateFormat = readings[0].Format;
        var (balances, moves) = (new List<decimal?>(), new List<decimal>());
        for (var i = 0; i < data.Count; i++)
        {
            var (row, line) = data[i];
            decimal? amount;
            if (columns.Amount is not null) amount = Number(Cell(row, columns.Amount), columns.DecimalComma);
            else
            {
                var (came, went) = (Number(Cell(row, columns.MoneyIn), columns.DecimalComma, true), Number(Cell(row, columns.MoneyOut), columns.DecimalComma, true));
                // Some banks write money out as a minus in its own column.
                amount = came is null || went is null || came != 0 && went != 0 ? null : came.Value - Math.Abs(went.Value);
            }
            if (amount is null) { file.Problem = $"ORYX cannot read the amount in row {line}."; return file; }
            var balance = columns.Balance is null ? null : Number(Cell(row, columns.Balance), columns.DecimalComma);
            balances.Add(balance);
            moves.Add(amount.Value);
            if (amount == 0) continue;
            file.Lines.Add(new(readings[0].Days[i]!.Value, amount.Value, Tidy(Cell(row, columns.Reference), 200), Tidy(Cell(row, columns.Description), 1000)));
        }
        if (balances.All(item => item is not null))
        {
            var values = balances.Select(item => item!.Value).ToList();
            if (Runs(moves, values)) (file.Opening, file.Closing) = (values[0] - moves[0], values[^1]);
            else if (Runs([.. moves.AsEnumerable().Reverse()], [.. values.AsEnumerable().Reverse()])) (file.Opening, file.Closing) = (values[^1] - moves[^1], values[0]);
            else file.Problem = "The balance column does not follow from the amounts. Rows may be missing, or money in and money out are the wrong way round.";
        }
        if (file.Problem is null && (file.Opening is null || file.Closing is null)) file.Problem = "The file does not say its opening and closing balance. Enter both from the statement.";
        return file;
    }

    private static bool Runs(List<decimal> moves, List<decimal> balances) => Enumerable.Range(1, moves.Count - 1).All(i => balances[i - 1] + moves[i] == balances[i]);

    private static int? Find(List<string> row, string what)
    {
        foreach (var name in Known[what])
            if (row.FindIndex(cell => Heading().Replace(cell, " ").Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at) return at + 1;
        return null;
    }

    private static char Separator(string text)
    {
        var lines = text.Split('\n').Where(line => line.Trim() != "").Take(40).ToList();
        return new[] { ',', ';', '\t', '|' }.MaxBy(mark => lines.Sum(line => line.Count(letter => letter == mark)));
    }

    /// <summary>Rows and cells, with quotes read as spreadsheets write them. Null when a quote is not closed.</summary>
    private static List<List<string>> Rows(string text, char separator)
    {
        var (rows, row, cell, quoted) = (new List<List<string>>(), new List<string>(), new StringBuilder(), false);
        for (var i = 0; i < text.Length; i++)
        {
            var letter = text[i];
            if (quoted)
            {
                if (letter != '"') cell.Append(letter);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (letter == '"' && cell.ToString().Trim() == "") { quoted = true; cell.Clear(); }
            else if (letter == separator) { row.Add(cell.ToString()); cell.Clear(); }
            else if (letter == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row); row = []; }
            else cell.Append(letter);
        }
        if (quoted) return null;
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd", "d/M/yyyy", "M/d/yyyy", "d-M-yyyy", "M-d-yyyy", "d.M.yyyy", "d/M/yy", "M/d/yy", "d-MMM-yyyy", "d MMM yyyy", "d/MMM/yyyy", "d-MMM-yy", "d MMM yy", "d MMMM yyyy", "MMM d, yyyy", "MMM d yyyy",
    ];

    private static DateOnly? Day(string text, string format)
    {
        // A time after the date says nothing about the day.
        text = TimeOfDay().Replace(text, "");
        return DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var day) ? day : null;
    }

    /// <summary>An amount as banks write it: with thousands marks, brackets or a minus on either side, or DR and CR behind it.</summary>
    internal static decimal? Number(string text, bool decimalComma, bool emptyIsZero = false)
    {
        text = Spaces().Replace(text ?? "", "").ToUpperInvariant();
        if (text is "" or "-") return emptyIsZero ? 0 : null;
        var minus = false;
        if (text.StartsWith('(') && text.EndsWith(')')) (minus, text) = (true, text[1..^1]);
        else if (text.EndsWith("DR")) (minus, text) = (true, text[..^2]);
        else if (text.EndsWith("CR")) text = text[..^2];
        else if (text.EndsWith('-')) (minus, text) = (true, text[..^1]);
        if (text.StartsWith('-') && !minus) (minus, text) = (true, text[1..]);
        else if (text.StartsWith('+')) text = text[1..];
        var (thousands, point) = decimalComma ? ('.', ',') : (',', '.');
        var parts = text.Split(point);
        // A thousands mark stands before every three digits. "12,50" with a decimal point chosen is a comma as decimal mark, so it is refused.
        if (parts.Length > 2 || !(decimalComma ? DottedThousands() : CommaThousands()).IsMatch(parts[0]) || parts.Length == 2 && (parts[1].Length == 0 || !parts[1].All(char.IsAsciiDigit))) return null;
        return decimal.TryParse(parts[0].Replace(thousands.ToString(), "") + (parts.Length == 2 ? $".{parts[1]}" : ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? minus ? -value : value : null;
    }

    private static string Tidy(string text, int most)
    {
        text = Spaces().Replace(text ?? "", " ").Trim();
        return text == "" ? null : text.Length > most ? text[..most] : text;
    }

    private static FinanceStatementFile Mt940(string text)
    {
        var file = new FinanceStatementFile { Format = FinanceStatementFormat.Mt940 };
        var fields = new List<(string Tag, string Value)>();
        foreach (var line in text.Split('\n').Select(item => item.TrimEnd()))
        {
            var start = Tag().Match(line);
            if (start.Success) fields.Add((start.Groups[1].Value, line[start.Length..]));
            else if (fields.Count > 0 && line != "" && !line.StartsWith("-}") && line != "-" && !line.StartsWith('{')) fields[^1] = (fields[^1].Tag, $"{fields[^1].Value}\n{line}");
        }
        (DateOnly Date, decimal Amount, string Reference, string Description)? open = null;
        void Close() { if (open is { } line) file.Lines.Add(new(line.Date, line.Amount, Tidy(line.Reference, 200), Tidy(line.Description, 1000))); open = null; }
        foreach (var (tag, value) in fields)
        {
            if (tag == "86" && open is { } described) { open = described with { Description = $"{value} {described.Description}" }; continue; }
            Close();
            if (tag == "25")
            {
                var number = value.Split('\n')[0].Trim();
                if (file.AccountNumber is not null && file.AccountNumber != number) { file.Problem = "The file has statements of more than one account. Ask the bank for one file for each account."; return file; }
                file.AccountNumber = number;
            }
            else if (tag is "60F" or "60M" or "62F" or "62M")
            {
                var balance = Balance().Match(value.Trim());
                if (!balance.Success) { file.Problem = "ORYX cannot read a balance in this file."; return file; }
                var amount = Decimal(balance.Groups[4].Value) * (balance.Groups[1].Value == "D" ? -1 : 1);
                if (file.Currency is not null && file.Currency != balance.Groups[3].Value) { file.Problem = "The file has more than one currency."; return file; }
                file.Currency = balance.Groups[3].Value;
                if (tag[0] == '6' && tag[1] == '0')
                {
                    if (file.Opening is null) file.Opening = amount;
                    else if (file.Closing != amount) { file.Problem = "One statement in this file does not start where the one before it ended. A statement may be missing."; return file; }
                }
                else (file.Closing, file.ToDate) = (amount, Short(balance.Groups[2].Value));
            }
            else if (tag == "61")
            {
                var rows = value.Split('\n');
                var line = Movement().Match(rows[0].Trim());
                if (!line.Success) { file.Problem = "ORYX cannot read a line in this file."; return file; }
                var date = Short(line.Groups[1].Value);
                // The second date is the day the bank booked it, which is the day its balance changed. It has no year.
                if (line.Groups[2].Value is { Length: 4 } booked)
                {
                    var (month, day) = (int.Parse(booked[..2], CultureInfo.InvariantCulture), int.Parse(booked[2..], CultureInfo.InvariantCulture));
                    var year = date.Year + (date.Month == 12 && month == 1 ? 1 : date.Month == 1 && month == 12 ? -1 : 0);
                    date = new DateOnly(year, month, day);
                }
                // RC takes back money that came in, and RD money that went out.
                var amount = Decimal(line.Groups[4].Value) * (line.Groups[3].Value is "C" or "RD" ? 1 : -1);
                var (own, bank) = (line.Groups[6].Value.Trim(), line.Groups[7].Value.Trim());
                open = (date, amount, own is "" or "NONREF" ? bank : own, string.Join(' ', rows.Skip(1)));
            }
        }
        Close();
        if (file.Opening is null || file.Closing is null) file.Problem = "The file has no opening or closing balance.";
        return file;
    }

    private static decimal Decimal(string text) => decimal.Parse(text.EndsWith(',') ? text[..^1] : text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    private static DateOnly Short(string text) => DateOnly.ParseExact($"20{text}", "yyyyMMdd", CultureInfo.InvariantCulture);

    private static FinanceStatementFile Camt(string text)
    {
        var file = new FinanceStatementFile { Format = FinanceStatementFormat.Camt053 };
        XElement root;
        try
        {
            // No document types and no outside files: a statement needs neither, and both are ways to attack a reader.
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MostCharacters });
            root = XElement.Load(reader);
        }
        catch (XmlException) { file.Problem = "The file is not a complete XML file."; return file; }
        var statements = root.Descendants().Where(item => item.Name.LocalName == "Stmt").ToList();
        if (statements.Count == 0) { file.Problem = "This XML file is not a bank statement of the type camt.053."; return file; }
        foreach (var statement in statements)
        {
            var account = One(statement, "Acct");
            var number = Text(account, "Id", "IBAN") ?? Text(account, "Id", "Othr", "Id");
            if (file.AccountNumber is not null && file.AccountNumber != number) { file.Problem = "The file has statements of more than one account. Ask the bank for one file for each account."; return file; }
            file.AccountNumber = number;
            var balances = All(statement, "Bal").Select(item => (Kind: Text(item, "Tp", "CdOrPrtry", "Cd"), Amount: Signed(item), Currency: One(item, "Amt")?.Attribute("Ccy")?.Value, Day: Date(One(item, "Dt")))).ToList();
            var (first, last) = (balances.FirstOrDefault(item => item.Kind is "OPBD" or "PRCD"), balances.LastOrDefault(item => item.Kind == "CLBD"));
            if (first.Amount is null || last.Amount is null) { file.Problem = "The file has no opening or closing balance."; return file; }
            var currencies = balances.Select(item => item.Currency).Append(Text(account, "Ccy")).Append(file.Currency).OfType<string>().Distinct().ToList();
            if (currencies.Count > 1) { file.Problem = "The file has more than one currency."; return file; }
            file.Currency = currencies.FirstOrDefault();
            if (file.Opening is null) file.Opening = first.Amount;
            else if (file.Closing != first.Amount) { file.Problem = "One statement in this file does not start where the one before it ended. A statement may be missing."; return file; }
            (file.Closing, file.ToDate) = (last.Amount, last.Day ?? file.ToDate);
            foreach (var entry in All(statement, "Ntry"))
            {
                // Entries that are only expected are not in the balance.
                if ((Text(entry, "Sts", "Cd") ?? Text(entry, "Sts")) is not (null or "BOOK")) continue;
                var (amount, day) = (Signed(entry), Date(One(entry, "BookgDt")) ?? Date(One(entry, "ValDt")));
                if (amount is null || day is null) { file.Problem = "ORYX cannot read a line in this file."; return file; }
                var details = entry.Descendants().Where(item => item.Name.LocalName == "TxDtls").ToList();
                var references = details.SelectMany(item => new[] { Text(item, "Refs", "EndToEndId"), Text(item, "Refs", "ChqNb") }).Append(Text(entry, "NtryRef")).Append(Text(entry, "AcctSvcrRef")).Where(item => item is not (null or "" or "NOTPROVIDED"));
                var words = details.SelectMany(item => item.Descendants().Where(part => part.Name.LocalName is "Ustrd" or "Nm" && !part.HasElements).Select(part => part.Value)).Append(Text(entry, "AddtlNtryInf")).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct();
                if (amount != 0) file.Lines.Add(new(day.Value, amount.Value, Tidy(references.FirstOrDefault(), 200), Tidy(string.Join(' ', words), 1000)));
            }
        }
        return file;
    }

    private static IEnumerable<XElement> All(XElement from, string name) => from?.Elements().Where(item => item.Name.LocalName == name) ?? [];
    private static XElement One(XElement from, string name) => All(from, name).FirstOrDefault();
    private static string Text(XElement from, params string[] path)
    {
        var at = path.Aggregate(from, One);
        return at is null || at.HasElements ? null : at.Value.Trim();
    }

    private static decimal? Signed(XElement from) =>
        decimal.TryParse(Text(from, "Amt"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? Text(from, "CdtDbtInd") switch { "CRDT" => amount, "DBIT" => -amount, _ => null } : null;

    private static DateOnly? Date(XElement from) => (Text(from, "Dt") ?? Text(from, "DtTm")) is { Length: >= 10 } text && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    [GeneratedRegex(@"^\s*(sub ?|grand ?)?totals?\b|\bbalance\b|\bbrought forward\b|\bcarried forward\b", RegexOptions.IgnoreCase)] private static partial Regex Summary();
    [GeneratedRegex(@"[^A-Za-z0-9]+")] private static partial Regex Heading();
    [GeneratedRegex(@"[T ]\d{1,2}:\d{2}(:\d{2}(\.\d+)?)?( ?[AP]M)?Z?$", RegexOptions.IgnoreCase)] private static partial Regex TimeOfDay();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(\d+|\d{1,3}(,\d{3})+)$")] private static partial Regex CommaThousands();
    [GeneratedRegex(@"^(\d+|\d{1,3}(\.\d{3})+)$")] private static partial Regex DottedThousands();
    [GeneratedRegex(@"^:(\d{2}[A-Z]?):")] private static partial Regex Tag();
    [GeneratedRegex(@"^([CD])(\d{6})([A-Z]{3})(\d+,\d*)$")] private static partial Regex Balance();
    [GeneratedRegex(@"^(\d{6})(\d{4})?(RC|RD|C|D)[A-Z]?(\d+,\d*)([A-Z][A-Z0-9]{3})(.*?)(?://(.*))?$")] private static partial Regex Movement();
}

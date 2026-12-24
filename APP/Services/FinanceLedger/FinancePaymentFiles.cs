using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DOMAIN.Entities.FinanceLedger;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>One payment as the file shows it.</summary>
internal sealed record FinancePaymentFileLine(string Number, decimal Amount, string Currency, string AccountName, string AccountNumber, string BankName, string Branch, string Swift, string For);

/// <summary>Who pays, from where and when. Everything comes from saved records, so the same payments always give the same text.</summary>
internal sealed record FinancePaymentFileHead(string Id, string Company, string AccountNumber, string Swift, string Currency, DateOnly Day, DateTime Approved);

/// <summary>Writes the file a person takes to the bank. ORYX sends nothing by itself.</summary>
internal static class FinancePaymentFiles
{
    /// <summary>What a company can choose. Only what is built and tested stands here.</summary>
    public static readonly string[] Separators = [",", ";", "\t", "|"], DateFormats = ["yyyy-MM-dd", "yyyyMMdd", "dd/MM/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "MM/dd/yyyy"], MessageVersions = ["pain.001.001.03", "pain.001.001.09"];

    /// <summary>The standard CSV file, for a bank account without a set-up of its own.</summary>
    private static readonly FinancePaymentFileSetup Standard = new()
    {
        Format = FinancePaymentFileFormat.Csv, Separator = ",", DateFormat = "yyyy-MM-dd", HasHeadings = true, MessageVersion = "pain.001.001.03",
        Columns =
        [
            new() { Field = FinancePaymentFileField.Payment, Heading = "Payment" }, new() { Field = FinancePaymentFileField.Day, Heading = "Day" }, new() { Field = FinancePaymentFileField.FromAccount, Heading = "From account" }, new() { Field = FinancePaymentFileField.PayTo, Heading = "Pay to" },
            new() { Field = FinancePaymentFileField.Bank, Heading = "Bank" }, new() { Field = FinancePaymentFileField.Branch, Heading = "Branch" }, new() { Field = FinancePaymentFileField.Swift, Heading = "SWIFT" }, new() { Field = FinancePaymentFileField.AccountNumber, Heading = "Account number" },
            new() { Field = FinancePaymentFileField.Currency, Heading = "Currency" }, new() { Field = FinancePaymentFileField.Amount, Heading = "Amount" }, new() { Field = FinancePaymentFileField.For, Heading = "For" },
        ],
    };

    /// <summary>Why a set-up cannot be used, or null when it can.</summary>
    public static Error Wrong(AskFinancePaymentFileSetupRequest request)
    {
        if (request.Format == FinancePaymentFileFormat.Iso20022)
            return MessageVersions.Contains(request.MessageVersion) ? null : Error.Validation("FinanceLedger.FileVersion", $"Choose the version your bank reads: {string.Join(" or ", MessageVersions)}.");
        if (request.Format != FinancePaymentFileFormat.Csv) return Error.Validation("FinanceLedger.FileFormat", "Choose the format your bank reads.");
        if (!Separators.Contains(request.Separator)) return Error.Validation("FinanceLedger.FileSeparator", "Choose what stands between two columns: a comma, a semicolon, a tab or an upright line.");
        if (!DateFormats.Contains(request.DateFormat)) return Error.Validation("FinanceLedger.FileDate", $"Choose how dates are written: {string.Join(", ", DateFormats)}.");
        var columns = request.Columns ?? [];
        if (columns.Any(item => item is null || !Enum.IsDefined(item.Field)) || columns.DistinctBy(item => item.Field).Count() != columns.Count) return Error.Validation("FinanceLedger.FileColumns", "Choose each column once.");
        if (columns.All(item => item.Field != FinancePaymentFileField.AccountNumber) || columns.All(item => item.Field != FinancePaymentFileField.Amount)) return Error.Validation("FinanceLedger.FileColumns", "A bank cannot pay without the account number and the amount. Keep both columns.");
        return columns.Any(item => string.IsNullOrWhiteSpace(item.Heading) || item.Heading.Trim().Length > 50 || item.Heading.Any(char.IsControl)) ? Error.Validation("FinanceLedger.FileHeading", "Give every column a heading, within 50 characters.") : null;
    }

    /// <summary>Whether every payment can be read without doubt: without a currency column all of them must be in the currency of the bank account.</summary>
    public static bool NeedsCurrency(FinancePaymentFileSetup setup) => setup is { Format: FinancePaymentFileFormat.Csv } && setup.Columns.All(item => item.Field != FinancePaymentFileField.Currency);

    /// <summary>The file with one invented payment.</summary>
    public static string Example(FinancePaymentFileSetup setup) => Write(setup.Format, setup, new("PAY000001", "Example Company", "0099001122", "EXAMGHAC", "USD", new DateOnly(2026, 1, 31), new DateTime(2026, 1, 30, 9, 0, 0, DateTimeKind.Utc)),
        [new("PAY000001-01", 1250.5m, "USD", "Example Supplier", "11112222333", "Example Bank", "High Street", "EXAMGHAC", "INV-1")]);

    public static string Hash(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    public static string Name(string id, FinancePaymentFileFormat format) => $"{id}.{(format == FinancePaymentFileFormat.Csv ? "csv" : "xml")}";

    /// <summary>A set-up of null gives the standard file, exactly as it was before banks had set-ups.</summary>
    public static string Write(FinancePaymentFileFormat format, FinancePaymentFileSetup setup, FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines) =>
        format == FinancePaymentFileFormat.Csv ? Csv(setup ?? Standard, head, lines) : Xml((setup ?? Standard).MessageVersion, head, lines);

    private static string Csv(FinancePaymentFileSetup setup, FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines)
    {
        var text = new StringBuilder();
        void Row(Func<FinancePaymentFileColumn, string> value) => text.AppendJoin(setup.Separator, setup.Columns.Select(column => Cell(value(column), setup.Separator[0]))).Append("\r\n");
        if (setup.HasHeadings) Row(column => column.Heading);
        foreach (var line in lines) Row(column => Value(column.Field, setup.DateFormat, head, line));
        return text.ToString();
    }

    private static string Value(FinancePaymentFileField field, string dates, FinancePaymentFileHead head, FinancePaymentFileLine line) => field switch
    {
        FinancePaymentFileField.Payment => line.Number,
        FinancePaymentFileField.Day => head.Day.ToString(dates, CultureInfo.InvariantCulture),
        FinancePaymentFileField.FromAccount => head.AccountNumber,
        FinancePaymentFileField.PayTo => line.AccountName,
        FinancePaymentFileField.Bank => line.BankName,
        FinancePaymentFileField.Branch => line.Branch,
        FinancePaymentFileField.Swift => line.Swift,
        FinancePaymentFileField.AccountNumber => line.AccountNumber,
        FinancePaymentFileField.Currency => line.Currency,
        FinancePaymentFileField.Amount => Money(line.Amount),
        FinancePaymentFileField.For => line.For,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    /// <summary>A name that starts like a formula gets a quote mark in front, so a spreadsheet shows it and does not run it.</summary>
    private static string Cell(string value, char separator)
    {
        value ??= "";
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = $"'{value}";
        return value.IndexOfAny([separator, '"', '\n', '\r']) < 0 ? value : $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>ISO 20022 customer credit transfer, one payment block for each currency.</summary>
    private static string Xml(string version, FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines)
    {
        // Version 09 differs from 03, for what ORYX writes, in the name of the bank code and in the day standing one step deeper.
        XNamespace pain = $"urn:iso:std:iso:20022:tech:xsd:{version}";
        var newer = version == "pain.001.001.09";
        XElement Of(string name, params object[] content) => new(pain + name, content);
        XElement Account(string number) => IsInternational(number) ? Of("IBAN", number) : Of("Othr", Of("Id", number));
        XElement Bank(string swift, string name) => !string.IsNullOrWhiteSpace(swift) ? Of(newer ? "BICFI" : "BIC", swift) : !string.IsNullOrWhiteSpace(name) ? Of("Nm", name) : Of("Othr", Of("Id", "NOTPROVIDED"));
        object day = newer ? Of("Dt", $"{head.Day:yyyy-MM-dd}") : $"{head.Day:yyyy-MM-dd}";
        var blocks = lines.GroupBy(item => item.Currency).OrderBy(group => group.Key, StringComparer.Ordinal).Select((group, index) => Of("PmtInf",
            Of("PmtInfId", $"{head.Id}-{index + 1}"), Of("PmtMtd", "TRF"), Of("NbOfTxs", group.Count()), Of("CtrlSum", Money(group.Sum(item => item.Amount))), Of("ReqdExctnDt", day),
            Of("Dbtr", Of("Nm", Plain(head.Company, 70))), Of("DbtrAcct", Of("Id", Account(head.AccountNumber)), Of("Ccy", head.Currency)), Of("DbtrAgt", Of("FinInstnId", Bank(head.Swift, null))),
            group.Select(line => Of("CdtTrfTxInf", Of("PmtId", Of("EndToEndId", line.Number)), Of("Amt", new XElement(pain + "InstdAmt", new XAttribute("Ccy", line.Currency), Money(line.Amount))),
                Of("CdtrAgt", Of("FinInstnId", Bank(line.Swift, Plain(string.IsNullOrWhiteSpace(line.Branch) ? line.BankName : $"{line.BankName}, {line.Branch}", 140)))), Of("Cdtr", Of("Nm", Plain(line.AccountName, 70))),
                Of("CdtrAcct", Of("Id", Account(line.AccountNumber))), Of("RmtInf", Of("Ustrd", Plain(string.IsNullOrWhiteSpace(line.For) ? line.Number : line.For, 140)))))));
        var root = Of("Document", Of("CstmrCdtTrfInitn", Of("GrpHdr", Of("MsgId", head.Id), Of("CreDtTm", head.Approved.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)), Of("NbOfTxs", lines.Count),
            Of("CtrlSum", Money(lines.Sum(item => item.Amount))), Of("InitgPty", Of("Nm", Plain(head.Company, 70)))), blocks));
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{root.ToString(SaveOptions.None).ReplaceLineEndings("\n")}\n";
    }

    /// <summary>A number with two letters and two check digits in front is international; every other one is the bank's own.</summary>
    private static bool IsInternational(string number) => number.Length >= 15 && char.IsAsciiLetter(number[0]) && char.IsAsciiLetter(number[1]) && char.IsAsciiDigit(number[2]) && char.IsAsciiDigit(number[3]);

    private static string Plain(string value, int most)
    {
        var text = new string((value ?? "").Where(letter => !char.IsControl(letter)).ToArray()).Trim();
        return text.Length > most ? text[..most].TrimEnd() : text;
    }
}

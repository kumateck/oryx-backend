using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>One payment as the file shows it.</summary>
internal sealed record FinancePaymentFileLine(string Number, decimal Amount, string Currency, string AccountName, string AccountNumber, string BankName, string Branch, string Swift, string For);

/// <summary>Who pays, from where and when. Everything comes from saved records, so the same payments always give the same text.</summary>
internal sealed record FinancePaymentFileHead(string Id, string Company, string AccountNumber, string Swift, string Currency, DateOnly Day, DateTime Approved);

/// <summary>Writes the file a person takes to the bank. ORYX sends nothing by itself.</summary>
internal static class FinancePaymentFiles
{
    private static readonly XNamespace Pain = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.03";

    public static string Hash(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    public static string Name(string id, FinancePaymentFileFormat format) => $"{id}.{(format == FinancePaymentFileFormat.Csv ? "csv" : "xml")}";

    public static string Write(FinancePaymentFileFormat format, FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines) => format == FinancePaymentFileFormat.Csv ? Csv(head, lines) : Xml(head, lines);

    private static string Csv(FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines)
    {
        var text = new StringBuilder("Payment,Day,From account,Pay to,Bank,Branch,SWIFT,Account number,Currency,Amount,For\r\n");
        foreach (var line in lines)
            text.AppendJoin(',', new[] { line.Number, $"{head.Day:yyyy-MM-dd}", head.AccountNumber, line.AccountName, line.BankName, line.Branch, line.Swift, line.AccountNumber, line.Currency, Money(line.Amount), line.For }.Select(Cell)).Append("\r\n");
        return text.ToString();
    }

    /// <summary>A name that starts like a formula gets a quote mark in front, so a spreadsheet shows it and does not run it.</summary>
    private static string Cell(string value)
    {
        value ??= "";
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = $"'{value}";
        return value.IndexOfAny([',', '"', '\n', '\r']) < 0 ? value : $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>ISO 20022 customer credit transfer, one payment block for each currency.</summary>
    private static string Xml(FinancePaymentFileHead head, IReadOnlyList<FinancePaymentFileLine> lines)
    {
        var blocks = lines.GroupBy(item => item.Currency).OrderBy(group => group.Key, StringComparer.Ordinal).Select((group, index) => Of("PmtInf",
            Of("PmtInfId", $"{head.Id}-{index + 1}"), Of("PmtMtd", "TRF"), Of("NbOfTxs", group.Count()), Of("CtrlSum", Money(group.Sum(item => item.Amount))), Of("ReqdExctnDt", $"{head.Day:yyyy-MM-dd}"),
            Of("Dbtr", Of("Nm", Plain(head.Company, 70))), Of("DbtrAcct", Of("Id", Account(head.AccountNumber)), Of("Ccy", head.Currency)), Of("DbtrAgt", Of("FinInstnId", Bank(head.Swift, null))),
            group.Select(line => Of("CdtTrfTxInf", Of("PmtId", Of("EndToEndId", line.Number)), Of("Amt", new XElement(Pain + "InstdAmt", new XAttribute("Ccy", line.Currency), Money(line.Amount))),
                Of("CdtrAgt", Of("FinInstnId", Bank(line.Swift, Plain(string.IsNullOrWhiteSpace(line.Branch) ? line.BankName : $"{line.BankName}, {line.Branch}", 140)))), Of("Cdtr", Of("Nm", Plain(line.AccountName, 70))),
                Of("CdtrAcct", Of("Id", Account(line.AccountNumber))), Of("RmtInf", Of("Ustrd", Plain(string.IsNullOrWhiteSpace(line.For) ? line.Number : line.For, 140)))))));
        var root = Of("Document", Of("CstmrCdtTrfInitn", Of("GrpHdr", Of("MsgId", head.Id), Of("CreDtTm", head.Approved.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)), Of("NbOfTxs", lines.Count),
            Of("CtrlSum", Money(lines.Sum(item => item.Amount))), Of("InitgPty", Of("Nm", Plain(head.Company, 70)))), blocks));
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{root.ToString(SaveOptions.None).ReplaceLineEndings("\n")}\n";
    }

    private static XElement Of(string name, params object[] content) => new(Pain + name, content);

    /// <summary>A number with two letters and two check digits in front is international; every other one is the bank's own.</summary>
    private static XElement Account(string number) => number.Length >= 15 && char.IsAsciiLetter(number[0]) && char.IsAsciiLetter(number[1]) && char.IsAsciiDigit(number[2]) && char.IsAsciiDigit(number[3])
        ? Of("IBAN", number) : Of("Othr", Of("Id", number));

    private static XElement Bank(string swift, string name) => !string.IsNullOrWhiteSpace(swift) ? Of("BIC", swift) : !string.IsNullOrWhiteSpace(name) ? Of("Nm", name) : Of("Othr", Of("Id", "NOTPROVIDED"));

    private static string Plain(string value, int most)
    {
        var text = new string((value ?? "").Where(letter => !char.IsControl(letter)).ToArray()).Trim();
        return text.Length > most ? text[..most].TrimEnd() : text;
    }
}

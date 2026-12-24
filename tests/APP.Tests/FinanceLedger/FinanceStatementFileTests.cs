using System.Globalization;
using System.Text;
using System.Xml.Linq;
using APP.Services.FinanceLedger;
using DOMAIN.Entities.FinanceLedger;
using Xunit;

namespace APP.Tests.FinanceLedger;

/// <summary>Reading statement files and writing payment files. Every number and name is invented.</summary>
public sealed class FinanceStatementFileTests
{
    private static FinanceStatementFile Read(string text, FinanceStatementColumns columns = null, decimal? opening = null, decimal? closing = null, DateOnly? to = null) => FinanceStatementFiles.Read(text, columns, opening, closing, to);
    private static DateOnly Day(int month, int day) => new(2026, month, day);

    [Fact]
    public void Csv_from_different_banks_is_read_the_same()
    {
        var plain = Read("Transaction Date,Narration,Ref No,Debit,Credit,Balance\n13/01/2026,\"Smith, Co\",A1,,100.00,\"1,100.00\"\n14/01/2026,Fee,,(5.00),,\"1,095.00\"\n");
        Assert.Null(plain.Problem);
        Assert.Equal((1_000m, 1_095m, Day(1, 13), Day(1, 14)), (plain.Opening, plain.Closing, plain.FromDate, plain.ToDate));
        Assert.Equal([new(Day(1, 13), 100, "A1", "Smith, Co"), new FinanceFileLine(Day(1, 14), -5, null, "Fee")], plain.Lines);
        // Newest first, semicolons, a time after the date, and a title and totals around the rows.
        var other = Read("\uFEFFAccount statement;;;\nBooking date;Details;Amount;Running balance\n2026-01-14 09:12;Fee;-5.00;1,095.00\n2026-01-13 16:40:01;Smith;100.00;1,100.00\nTotal;;95.00;\n");
        Assert.Null(other.Problem);
        Assert.Equal((1_000m, 1_095m), (other.Opening, other.Closing));
        var comma = Read("Datum;Text;Betrag\n13.01.2026;Smith;1.234,50\n", new() { Date = 1, Description = 2, Amount = 3, DecimalComma = true }, 0, 1_234.50m, Day(1, 31));
        Assert.Equal((null, 1_234.50m, Day(1, 31)), (comma.Problem, comma.Lines.Single().Amount, comma.ToDate));
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("A,B\n1,2\n", "headings")]
    [InlineData("Date,Amount\n01/02/2026,5\n", "two ways")]
    [InlineData("Date,Amount\n2026-01-02,five\n", "amount in row 2")]
    [InlineData("Date,Amount\n2026-01-02,\"12,50\"\n", "amount in row 2")]
    [InlineData("Date,Amount\n2026-01-02,5\n,7\n", "no date")]
    [InlineData("Date,Amount\n2026-01-02,5\n", "Enter both")]
    [InlineData("Date,Amount,Balance\n2026-01-02,5,105\n2026-01-03,5,111\n", "does not follow")]
    [InlineData("Date,Debit,Credit\n2026-01-02,5,5\n", "amount in row 2")]
    [InlineData("Date,Amount\n\"2026-01-02,5\n", "quote")]
    [InlineData("<Document><Other/></Document>", "camt.053")]
    [InlineData("<Document><Stmt>", "complete XML")]
    [InlineData("<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///etc/hosts\">]><Document>&a;</Document>", "complete XML")]
    [InlineData(":25:123456\n:60F:C260101USD100,\n:61:2601020102D5,NMSCREF\n:62F:C260102USD96,\n", "closing balance is 96")]
    [InlineData(":25:123456\n:60F:C260101USD100,\n:61:rubbish\n:62F:C260102USD96,\n", "cannot read a line")]
    [InlineData(":25:123456\n:60F:C260101USD100,\n:61:2602300230D4,NMSCREF\n:62F:C260102USD96,\n", "cannot read")]
    public void A_file_it_does_not_fully_understand_gives_a_reason(string text, string problem) => Assert.Contains(problem, Read(text).Problem);

    [Fact]
    public void Mt940_uses_the_booking_day_and_joins_pages()
    {
        const string text = "{1:F01TEST}{4:\r\n:20:ONE\r\n:25:EXBKGHAC/0099123456\r\n:28C:1/1\r\n:60F:C251231GHS1000,50\r\n:61:2512310102D200,NCHK000123//B-9\r\nextra\r\n:86:Cheque paid\r\n to Seller\r\n:62M:C260102GHS800,5\r\n-}{4:\r\n:20:ONE\r\n:25:EXBKGHAC/0099123456\r\n:60M:C260102GHS800,50\r\n:61:260103C50,NTRFNONREF//BANK7\r\n:61:260103RC50,NTRFX1\r\n:62F:C260105GHS800,50\r\n-}";
        var file = Read(text);
        Assert.Null(file.Problem);
        Assert.Equal(("EXBKGHAC/0099123456", "GHS", 1_000.50m, 800.50m, Day(1, 5)), (file.AccountNumber, file.Currency, file.Opening, file.Closing, file.ToDate));
        Assert.Equal([new(Day(1, 2), -200, "000123", "Cheque paid to Seller extra"), new(Day(1, 3), 50, "BANK7", null), new FinanceFileLine(Day(1, 3), -50, "X1", null)], file.Lines);
        Assert.Contains("may be missing", Read(text.Replace(":60M:C260102GHS800,50", ":60M:C260102GHS700,50")).Problem);
        Assert.Contains("more than one account", Read(text.Replace("0099123456\r\n:60M", "0099999999\r\n:60M")).Problem);
    }

    [Fact]
    public void Camt_reads_booked_entries_only()
    {
        static string Balance(string kind, string amount, string day) => $"<Bal><Tp><CdOrPrtry><Cd>{kind}</Cd></CdOrPrtry></Tp><Amt Ccy=\"USD\">{amount}</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>{day}</Dt></Dt></Bal>";
        static string Entry(string amount, string side, string status, string more) => $"<Ntry><Amt Ccy=\"USD\">{amount}</Amt><CdtDbtInd>{side}</CdtDbtInd><Sts>{status}</Sts><BookgDt><Dt>2026-01-03</Dt></BookgDt>{more}</Ntry>";
        var file = Read("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.02\"><BkToCstmrStmt><Stmt><Acct><Id><Othr><Id>0099123456</Id></Othr></Id><Ccy>USD</Ccy></Acct>"
            + Balance("OPBD", "100.00", "2026-01-02") + Balance("CLBD", "130.00", "2026-01-04") + Entry("50.00", "CRDT", "BOOK", "<NtryDtls><TxDtls><Refs><EndToEndId>INV-7</EndToEndId></Refs><RmtInf><Ustrd>For goods</Ustrd></RmtInf></TxDtls></NtryDtls>")
            + Entry("20.00", "DBIT", "BOOK", "<AcctSvcrRef>FEE1</AcctSvcrRef><AddtlNtryInf>Fee</AddtlNtryInf>") + Entry("999.00", "CRDT", "PDNG", "") + "</Stmt></BkToCstmrStmt></Document>");
        Assert.Null(file.Problem);
        Assert.Equal(("0099123456", "USD", Day(1, 4)), (file.AccountNumber, file.Currency, file.ToDate));
        Assert.Equal([new(Day(1, 3), 50, "INV-7", "For goods"), new FinanceFileLine(Day(1, 3), -20, "FEE1", "Fee")], file.Lines);
    }

    [Theory]
    [InlineData("1,234.50", false, 1234.50)]
    [InlineData("1.234,50", true, 1234.50)]
    [InlineData("(12.00)", false, -12.0)]
    [InlineData("12.00-", false, -12.0)]
    [InlineData("12.00 DR", false, -12.0)]
    [InlineData("12.00 CR", false, 12.0)]
    [InlineData("- 12", false, -12.0)]
    [InlineData("1,23.00", false, null)]
    [InlineData("1.2.3", false, null)]
    [InlineData("--5", false, null)]
    [InlineData("1e3", false, null)]
    public void Amounts_are_read_as_banks_write_them(string text, bool comma, double? value) => Assert.Equal((decimal?)value, FinanceStatementFiles.Number(text, comma));

    [Fact]
    public void A_payment_file_is_always_the_same_and_runs_no_formula()
    {
        var culture = CultureInfo.CurrentCulture;
        FinancePaymentFileHead head = new("PAY000001", "Example & Sons", "0099123456", null, "GHS", Day(1, 5), new(2026, 1, 4, 10, 0, 0, DateTimeKind.Utc));
        List<FinancePaymentFileLine> lines = [new("PAY000001-01", 1_234.5m, "GHS", "=HYPERLINK(1)", "GH12EXBK000000012345", "Supplier Bank", "Main", null, "B-1, B-2"), new("PAY000001-02", 10, "USD", "Seller <Ltd>", "444555666", "Supplier Bank", null, "EXBKGHAC", null)];
        try
        {
            var first = Enum.GetValues<FinancePaymentFileFormat>().Select(format => FinancePaymentFiles.Write(format, null, head, lines)).ToList();
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(first, Enum.GetValues<FinancePaymentFileFormat>().Select(format => FinancePaymentFiles.Write(format, null, head, lines)));
            Assert.Contains("PAY000001-01,2026-01-05,0099123456,'=HYPERLINK(1),Supplier Bank,Main,,GH12EXBK000000012345,GHS,1234.50,\"B-1, B-2\"\r\n", first[0]);
            var file = XDocument.Load(new MemoryStream(Encoding.UTF8.GetBytes(first[1])));
            XNamespace name = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.03";
            Assert.Equal(["2", "1", "1"], file.Descendants(name + "NbOfTxs").Select(item => item.Value));
            Assert.Equal(["1244.50", "1234.50", "10.00"], file.Descendants(name + "CtrlSum").Select(item => item.Value));
            Assert.Equal("GH12EXBK000000012345", file.Descendants(name + "IBAN").Single().Value);
            Assert.Contains("Seller <Ltd>", file.Descendants(name + "Nm").Select(item => item.Value));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void A_payment_file_follows_the_set_up_of_the_bank_in_every_choice_offered()
    {
        var culture = CultureInfo.CurrentCulture;
        FinancePaymentFileHead head = new("PAY000001", "Example", "0099123456", "EXBKGHAC", "GHS", Day(2, 5), new(2026, 1, 4, 10, 0, 0, DateTimeKind.Utc));
        List<FinancePaymentFileLine> lines = [new("PAY000001-01", 1_234.5m, "GHS", "=SUM(1)", "444555666", "A,B;C|D\tE", null, "EXBKGHAC", "\"Quoted\"")];
        FinancePaymentFileSetup Csv(string separator, string date, bool headings = false) => new()
        {
            Separator = separator, DateFormat = date, HasHeadings = headings,
            Columns = [new() { Field = FinancePaymentFileField.Amount, Heading = "+Amount" }, new() { Field = FinancePaymentFileField.Bank, Heading = $"Bank{separator}name" }, new() { Field = FinancePaymentFileField.PayTo, Heading = "Name" }, new() { Field = FinancePaymentFileField.Day, Heading = "Date" }, new() { Field = FinancePaymentFileField.For, Heading = "Text" }],
        };
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            foreach (var separator in FinancePaymentFiles.Separators)
                Assert.Equal(string.Join(separator, "'+Amount", $"\"Bank{separator}name\"", "Name", "Date", "Text") + "\r\n" + string.Join(separator, "1234.50", "\"A,B;C|D\tE\"", "'=SUM(1)", "05/02/2026", "\"\"\"Quoted\"\"\"") + "\r\n",
                    FinancePaymentFiles.Write(FinancePaymentFileFormat.Csv, Csv(separator, "dd/MM/yyyy", true), head, lines));
            Assert.Equal(["2026-02-05", "20260205", "05/02/2026", "05-02-2026", "05.02.2026", "02/05/2026"], FinancePaymentFiles.DateFormats.Select(date => FinancePaymentFiles.Write(FinancePaymentFileFormat.Csv, Csv(";", date), head, lines).Split(';')[^2]));
            foreach (var (version, code, day) in new[] { ("pain.001.001.03", "BIC", "2026-02-05"), ("pain.001.001.09", "BICFI", "2026-02-05") })
            {
                var file = XDocument.Parse(FinancePaymentFiles.Write(FinancePaymentFileFormat.Iso20022, new() { Format = FinancePaymentFileFormat.Iso20022, MessageVersion = version }, head, lines));
                XNamespace name = $"urn:iso:std:iso:20022:tech:xsd:{version}";
                Assert.All(file.Descendants(), item => Assert.Equal(name, item.Name.Namespace));
                Assert.Equal(2, file.Descendants(name + code).Count());
                Assert.Equal((day, version.EndsWith("09")), (file.Descendants(name + "ReqdExctnDt").Single().Value, file.Descendants(name + "Dt").Any()));
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}

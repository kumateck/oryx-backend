using System.Net.Mail;
using APP.Services.Documents;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using Microsoft.Extensions.Logging;
using SHARED;
using F = APP.Services.Documents.DocumentText;

namespace APP.Services.CommercialTransactions;

public sealed partial class CommercialTransactionService
{
    /// <summary>
    /// Sends the approved PFI and packing lists to the customer, by email with both as PDFs or another way. The invoice stays
    /// inside the company. An email that cannot be sent leaves the transaction unsent.
    /// </summary>
    public Task<Result<CommercialTransactionCreatedDto>> SendPfi(Guid id, SendCommercialTransactionPfiRequest request) =>
        Step(id, request is null ? null : new CommercialTransactionStepRequest { Version = request.Version }, PermissionKeys.CanSendProformaInvoice, async transaction =>
        {
            if (transaction.Status != CommercialTransactionStatus.Documented)
                return Error.Conflict("CommercialTransaction.Send", "Only an approved PFI that has not been sent yet can be sent.");
            if (await ChangedLists(transaction) is { } changed) return changed;
            var message = request.Message?.Trim();
            if (message?.Length > 500) return Error.Validation("CommercialTransaction.SendMessage", "Keep the message within 500 characters.");
            if (request.ByEmail)
            {
                var address = request.Email?.Trim();
                if (string.IsNullOrEmpty(address) || address.Length > 254 || !MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
                    return Error.Validation("CommercialTransaction.Email", "Enter the customer's email address.");
                if (email is null || pdf is null || !email.IsConfigured)
                    return Error.Validation("CommercialTransaction.EmailSetup", "Email is not set up on this server. Print the PFI and packing list, send them another way and record that.");
                var detail = await Get(id);
                if (detail.IsFailure) return detail.Error;
                try
                {
                    var mail = CommercialDocuments.ForCustomer(detail.Value, message);
                    email.SendMail(detail.Value.CustomerName, address, mail.Subject, mail.RenderBody(), mail.Attachments(pdf));
                }
                catch (Exception problem)
                {
                    log?.LogError(problem, "The PFI of commercial transaction {Transaction} could not be emailed", id);
                    return Error.Failure("CommercialTransaction.EmailFailed", "The email could not be sent, so nothing was recorded. Try again or send it another way.");
                }
                transaction.PfiSentTo = address;
            }
            else
            {
                if (string.IsNullOrEmpty(message)) return Error.Validation("CommercialTransaction.SendMessage", "Say how the PFI and packing list were sent to the customer.");
                transaction.PfiSentTo = message;
            }
            (transaction.PfiSentAt, transaction.PfiSentById, transaction.Status) = (Now, context.CurrentActorId, CommercialTransactionStatus.PfiSent);
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.PfiCode });
        });
}

/// <summary>
/// What the customer receives: the PFI (as costing/components/commercial-document-print.tsx prints it) and each packing list.
/// The invoice is never part of it.
/// </summary>
public static class CommercialDocuments
{
    public static DocumentEmail ForCustomer(CommercialTransactionDetailDto detail, string message) => new()
    {
        Subject = $"Proforma invoice {detail.PfiCode} and packing list",
        Salutation = detail.CustomerName, SignedBy = "Sales",
        Message =
        [
            $"Please find our proforma invoice {detail.PfiCode} and its packing list.",
            "Kindly send us your purchase order for the same products, packs and prices.",
            .. string.IsNullOrWhiteSpace(message) ? Array.Empty<string>() : [message],
        ],
        Document = Proforma(detail), FileName = detail.PfiCode,
        Enclosures = detail.PackingLists.Select(list => (PackingList(detail, list), $"Packing list {list.Reference}")).ToList(),
    };

    private static string Money(decimal? amount, CommercialLineDto line) => F.Money(amount, F.Currency(line.CurrencySymbol, line.CurrencyName));

    public static DocumentSheet Proforma(CommercialTransactionDetailDto detail) => new()
    {
        Title = "Proforma Invoice", Reference = detail.PfiCode, ToName = detail.CustomerName, ToLines = [detail.CustomerAddress, detail.CustomerPhone, detail.CustomerEmail],
        Facts = [("Date", F.Date(detail.PfiGeneratedAt)), ("Commercial transaction", detail.Code), ("Priced on", F.Date(detail.PricedAt))],
        Columns = [new("#", "5%"), new("PL Ref", "14%"), new("Product"), new("Packing style", "16%"), new("Packs", "9%", true), new("Price per pack", "14%", true), new("Amount", "15%", true)],
        Rows = detail.Lines.Select((line, index) => (IReadOnlyList<DocumentCell>)
        [
            (index + 1).ToString(), line.PackingListReference, new DocumentCell(line.ProductName, line.ProductCode), line.PackingStyle, F.Entered(line.Packs),
            Money(line.UnitPrice, line) + (line.DiscountPercent > 0 ? $" less {F.Entered(line.DiscountPercent)}%" : ""), Money(line.Amount, line),
        ]).ToList(),
        Totals = detail.Totals.Select(total => new DocumentTotal("Total", F.Money(total.Amount, F.Currency(total.CurrencySymbol, total.CurrencyName)))).ToList(),
        Signatures = ["Prepared by", "Authorised by"],
    };

    public static DocumentSheet PackingList(CommercialTransactionDetailDto detail, CommercialTransactionPackingListDto list)
    {
        var lines = detail.Lines.Where(line => line.PackingListId == list.Id).ToList();
        return new DocumentSheet
        {
            Title = "Packing List", Reference = list.Reference, ToName = detail.CustomerName, ToLines = [detail.CustomerAddress],
            Facts = [("PFI", detail.PfiCode), ("Date", F.Date(detail.PfiGeneratedAt)), ("Total packs", F.Entered(lines.Sum(line => line.Packs)))],
            Columns = [new("#", "5%"), new("Product"), new("Packing style", "18%"), new("Batch", "15%"), new("Mfg date", "13%"), new("Exp date", "13%"), new("Packs", "10%", true)],
            Rows = lines.SelectMany(line => line.Batches.Select(batch => (line, batch))).Select((row, index) => (IReadOnlyList<DocumentCell>)
            [
                (index + 1).ToString(), new DocumentCell(row.line.ProductName, row.line.ProductCode), row.line.PackingStyle, row.batch.BatchNumber,
                F.MonthYear(row.batch.ManufacturingDate) ?? F.Missing, F.MonthYear(row.batch.ExpiryDate) ?? F.Missing, F.Entered(row.batch.Packs),
            ]).ToList(),
            Signatures = ["Prepared by", "Checked by"],
        };
    }
}

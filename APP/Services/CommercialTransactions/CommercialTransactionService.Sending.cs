using System.Net.Mail;
using APP.Services.Documents;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Reviews;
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
                    var mail = CommercialDocuments.ForCustomer(detail.Value, message, await SignatureImages(detail.Value));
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

    /// <summary>The saved signatures on the emailed documents, ready to embed. One that cannot be read leaves its line without an image.</summary>
    private async Task<IReadOnlyDictionary<string, string>> SignatureImages(CommercialTransactionDetailDto detail)
    {
        var images = new Dictionary<string, string>();
        if (files is null) return images;
        foreach (var reference in detail.PfiSigners.Concat(detail.PackingLists.SelectMany(list => list.Signers)).Select(signer => signer.Signature)
                     .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct())
        {
            var type = Path.GetExtension(reference).ToLowerInvariant() switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => null };
            if (type is null) continue;
            var file = await files.GetBlobAsync("signature", reference);
            if (file.IsFailure) { log?.LogWarning("Signature {Reference} could not be read for an email", reference); continue; }
            await using var stream = file.Value.Stream;
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            images[reference] = $"data:{type};base64,{Convert.ToBase64String(copy.ToArray())}";
        }
        return images;
    }
}

/// <summary>
/// What the customer receives: the PFI (as costing/components/commercial-document-print.tsx prints it) and each packing list.
/// The invoice is never part of it.
/// </summary>
public static class CommercialDocuments
{
    public static DocumentEmail ForCustomer(CommercialTransactionDetailDto detail, string message, IReadOnlyDictionary<string, string> images = null) => new()
    {
        Subject = $"Proforma invoice {detail.PfiCode[4..]} and packing list",
        Salutation = detail.CustomerName, SignedBy = "Sales",
        Message =
        [
            $"Please find our proforma invoice {detail.PfiCode[4..]} and its packing list.",
            "Kindly send us your purchase order for the same products, packs and prices.",
            .. string.IsNullOrWhiteSpace(message) ? Array.Empty<string>() : [message],
        ],
        Document = Proforma(detail, images), // The number holds slashes, which a file name cannot.
        FileName = detail.PfiCode.Replace('/', '-'),
        Enclosures = detail.PackingLists.Select(list => (PackingList(detail, list, images), $"Packing list {list.Reference}")).ToList(),
    };

    private static DocumentSignature Line(string label, DocumentSignerRole role, IEnumerable<DocumentSignerDto> signers, IReadOnlyDictionary<string, string> images)
    {
        var signer = signers.FirstOrDefault(item => item.Role == role);
        return new(label, signer?.Name, signer?.Signature is { } reference ? images?.GetValueOrDefault(reference) : null, F.Date(signer?.SignedAt));
    }

    private static string Money(decimal? amount, CommercialLineDto line) => F.Money(amount, F.Currency(line.CurrencySymbol, line.CurrencyName));

    /// <summary>"PFI-ENT/NT/2351126" reads "PFI No. ENT/NT/2351126" on paper.</summary>
    private static string Number(string code) => code?.StartsWith("PFI-", StringComparison.Ordinal) == true ? $"PFI No. {code[4..]}" : code;

    private static string To(CommercialTransactionDetailDto detail) =>
        string.IsNullOrWhiteSpace(detail.CustomerAddress) ? detail.CustomerName : $"{detail.CustomerName}\n{detail.CustomerAddress}";

    /// <summary>What the client's own PFI shows, with the customer's contact and the transaction's number. The auditor and the head of control sign by hand.</summary>
    public static DocumentSheet Proforma(CommercialTransactionDetailDto detail, IReadOnlyDictionary<string, string> images = null) => new()
    {
        Title = "Proforma Invoice", Reference = Number(detail.PfiCode), Landscape = true,
        Facts = [("To", To(detail)), ("Contact", string.Join('\n', new[] { detail.CustomerPhone, detail.CustomerEmail }.Where(line => !string.IsNullOrWhiteSpace(line)))),
            ("Date", F.Date(detail.PfiGeneratedAt)), ("Commercial transaction", detail.Code)],
        Columns = [new("Shippers", "10%", true), new("Loose", "8%", true), new("Pack size", "14%"), new("Packs / bottles", "11%", true), new("Description"),
            new("Unit price", "13%", true), new("Amount", "16%", true)],
        Rows = detail.Lines.Select(line => (IReadOnlyList<DocumentCell>)
        [
            line.PacksPerShipper is { } full ? F.Entered(Math.Floor(line.Packs / full)) : F.Missing,
            line.PacksPerShipper is { } per && line.Packs % per > 0 ? F.Entered(line.Packs % per) : F.Missing,
            line.PackingStyle, F.Entered(line.Packs), line.ProductName,
            Money(line.UnitPrice, line) + (line.DiscountPercent > 0 ? $" less {F.Entered(line.DiscountPercent)}%" : ""), Money(line.Amount, line),
        ]).ToList(),
        Totals = detail.Totals.Select(total => new DocumentTotal("Total FOB", F.Money(total.Amount, F.Currency(total.CurrencySymbol, total.CurrencyName)))).ToList(),
        Terms = detail.PaymentTerms,
        Signatures = [Line("Manager", DocumentSignerRole.Approved, detail.PfiSigners, images), "Auditor", "Head of Control"],
    };

    public static DocumentSheet PackingList(CommercialTransactionDetailDto detail, CommercialTransactionPackingListDto list, IReadOnlyDictionary<string, string> images = null)
    {
        var lines = detail.Lines.Where(line => line.PackingListId == list.Id).ToList();
        return new DocumentSheet
        {
            Title = "Packing List", Reference = list.Reference, ToName = detail.CustomerName, ToLines = [detail.CustomerAddress],
            Facts = [("PFI No.", detail.PfiCode?[4..]), ("Date", F.Date(detail.PfiGeneratedAt)), ("Total packs", F.Entered(lines.Sum(line => line.Packs)))],
            Columns = [new("#", "5%"), new("Product"), new("Packing style", "18%"), new("Batch", "15%"), new("Mfg date", "13%"), new("Exp date", "13%"), new("Packs", "10%", true)],
            Rows = lines.SelectMany(line => line.Batches.Select(batch => (line, batch))).Select((row, index) => (IReadOnlyList<DocumentCell>)
            [
                (index + 1).ToString(), new DocumentCell(row.line.ProductName, row.line.ProductCode), row.line.PackingStyle, row.batch.BatchNumber,
                F.MonthYear(row.batch.ManufacturingDate) ?? F.Missing, F.MonthYear(row.batch.ExpiryDate) ?? F.Missing, F.Entered(row.batch.Packs),
            ]).ToList(),
            Signatures = [Line("Prepared by", DocumentSignerRole.Prepared, list.Signers, images), Line("Checked by", DocumentSignerRole.Checked, list.Signers, images),
                Line("Approved by", DocumentSignerRole.Approved, list.Signers, images)],
        };
    }
}

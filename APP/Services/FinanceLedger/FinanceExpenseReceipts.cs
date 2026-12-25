using System.Security.Cryptography;
using APP.Services.Authorization;
using APP.Services.Storage;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Photos and scans of receipts and bills. They are private: only this service opens them, after checking who asks.</summary>
public sealed class FinanceExpenseReceipts(ApplicationDbContext db, IBlobStorageService storage)
{
    public const int Largest = 10 * 1024 * 1024;
    private static readonly Error NoReceipt = Error.NotFound("FinanceLedger.Receipt", "The receipt was not found.");

    /// <summary>The kind of file by its first bytes. The name and the type a browser sends are not trusted.</summary>
    internal static (string Type, string Ending)? KindOf(ReadOnlySpan<byte> file) =>
        file.StartsWith("%PDF-"u8) ? ("application/pdf", ".pdf")
        : file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? ("image/jpeg", ".jpg")
        : file.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? ("image/png", ".png")
        : file.Length > 12 && file.StartsWith("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8) ? ("image/webp", ".webp")
        : file.Length > 12 && file[4..8].SequenceEqual("ftyp"u8) && (file[8..12].SequenceEqual("heic"u8) || file[8..12].SequenceEqual("heix"u8) || file[8..12].SequenceEqual("mif1"u8)) ? ("image/heic", ".heic") : null;

    public async Task<Result<FinanceExpenseReceiptDto>> Add(Guid companyId, IFormFile file, Guid actor)
    {
        if (file is null || file.Length is 0 or > Largest) return Error.Validation("FinanceLedger.Receipt", "Choose a file of at most 10 MB.");
        // The file goes to the store before the record, so nobody without the right may get this far.
        if (!(await CurrentPermissionSet.Load(db, actor)).Contains(PermissionKeys.CanUploadFinanceExpenseReceipt))
            return Error.Forbidden("FinanceLedger.Permission", $"You need {PermissionKeys.CanUploadFinanceExpenseReceipt} for this action.");
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy);
        var bytes = copy.ToArray();
        if (KindOf(bytes) is not { } kind) return Error.Validation("FinanceLedger.Receipt", "Choose a PDF or a photo (JPG, PNG, WebP or HEIC).");
        var name = Path.GetFileNameWithoutExtension(file.FileName ?? "").Trim();
        name = (name.Length == 0 ? "Receipt" : name.Length > 190 ? name[..190] : name) + kind.Ending;
        var receipt = new FinanceExpenseReceipt
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Name = name, ContentType = kind.Type, Size = bytes.Length, Fingerprint = Convert.ToHexString(SHA256.HashData(bytes)), CreatedAt = DateTime.UtcNow, CreatedById = actor,
        };
        copy.Position = 0;
        var stored = await storage.UploadBlobAsync(FinanceExpenseReceipt.Bucket, new FormFile(copy, 0, bytes.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = kind.Type }, ObjectName(receipt));
        if (stored.IsFailure) return Error.Failure("FinanceLedger.Receipt", "The file could not be stored. Try again in a moment.");
        var saved = await FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanUploadFinanceExpenseReceipt, actor, companyId, async () =>
        {
            db.FinanceExpenseReceipts.Add(receipt);
            await db.SaveChangesAsync();
            return receipt.Id;
        });
        return saved.IsFailure ? saved.Error : new FinanceExpenseReceiptDto { Id = receipt.Id, Name = receipt.Name, ContentType = receipt.ContentType, Size = receipt.Size };
    }

    private static string ObjectName(FinanceExpenseReceipt receipt) => $"{receipt.CompanyId}/{receipt.Id}";

    /// <summary>Opens a receipt for the person who added it, the person whose claim it is on, or someone who may see all documents of that kind.</summary>
    public async Task<Result<(Stream File, string ContentType, string Name)>> Open(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var receipt = await db.FinanceExpenseReceipts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (receipt is null) return NoReceipt;
        if (receipt.CreatedById != actor)
        {
            var on = await db.FinanceExpenseDocuments.AsNoTracking().Where(item => item.ReceiptId == id || item.Lines.Any(line => line.ReceiptId == id))
                .Select(item => new { item.Kind, IsMine = item.Employee.UserId == actor }).ToListAsync();
            var grants = await CurrentPermissionSet.Load(db, actor);
            if (!on.Any(item => item.IsMine || grants.Contains(FinanceExpenseViews.KeyFor(item.Kind)))) return NoReceipt;
        }
        var file = await storage.GetBlobAsync(FinanceExpenseReceipt.Bucket, ObjectName(receipt));
        if (file.IsFailure) return Error.Failure("FinanceLedger.Receipt", "The file could not be read. Try again in a moment.");
        return (file.Value.Stream, receipt.ContentType, receipt.Name);
    }
}

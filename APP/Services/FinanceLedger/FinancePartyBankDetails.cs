using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Where suppliers are paid. There is one way in and no setting that skips it: one person asks, another calls the supplier and
/// approves, and the first payment waits some days. The number in use never changes; a new one takes its place.
/// </summary>
public sealed class FinancePartyBankDetails(ApplicationDbContext db, IOptions<FinanceLedgerOptions> options)
{
    private static readonly Error NoDetail = Error.NotFound("FinanceLedger.BankDetail", "The bank details were not found.");

    /// <summary>The first day a payment can go to these details.</summary>
    internal static DateOnly UsableFrom(DateTime approvedAt, FinanceLedgerOptions options) => DateOnly.FromDateTime(approvedAt).AddDays(Math.Max(0, options.NewBankDetailDays));

    public async Task<Result<Paginateable<List<FinancePartyBankDetailDto>>>> List(Guid companyId, Guid? partyId, FinanceDecision? status, bool endedToo, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var rows = db.FinancePartyBankDetails.AsNoTracking().Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status) && (endedToo || item.EndedAt == null));
        if (!string.IsNullOrEmpty(search)) rows = rows.Where(item => item.Party.Name.ToLower().Contains(search) || item.BankName.ToLower().Contains(search));
        var found = await FinanceLedgerPages.Of(rows.OrderBy(item => item.Status).ThenBy(item => item.Party.Name).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinancePartyBankDetailDto
        {
            Id = item.Id, PartyId = item.PartyId, Party = item.Party.Name, Method = item.Method, Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
            BankName = item.BankName, Branch = item.Branch, Swift = item.Swift, AccountName = item.AccountName, MaskedNumber = item.AccountNumber, Evidence = item.Evidence, CalledPerson = item.CalledPerson, CalledOn = item.CalledOn,
            Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason, EndedAt = item.EndedAt, EndReason = item.EndReason,
        }), page, pageSize);
        foreach (var item in found.Data)
        {
            if (item.Status != FinanceDecision.Rejected && item.EndedAt is null) item.Warnings = await Warnings(companyId, item.PartyId, item.MaskedNumber);
            if (item.Status == FinanceDecision.Approved) item.UsableFrom = UsableFrom(item.DecidedAt!.Value, options.Value);
            item.MaskedNumber = FinanceBankAccounts.Mask(item.MaskedNumber);
        }
        return found;
    }

    /// <summary>The same number under another name is a known sign of fraud, so the approver sees it. The employee is not named.</summary>
    private async Task<List<string>> Warnings(Guid companyId, Guid partyId, string number)
    {
        var warnings = (await db.FinancePartyBankDetails.Where(item => item.CompanyId == companyId && item.PartyId != partyId && item.AccountNumber == number && item.Status != FinanceDecision.Rejected)
            .Select(item => item.Party.Name).Distinct().OrderBy(name => name).Take(5).ToListAsync()).Select(name => $"{name} has the same number.").ToList();
        if (await db.FinanceBankAccounts.AnyAsync(item => item.CompanyId == companyId && item.AccountNumber == number)) warnings.Add("It is a bank account of this company.");
        if (await db.Employees.AnyAsync(item => item.BankAccountNumber != null && item.BankAccountNumber.Replace(" ", "").Replace("-", "").ToUpper() == number)) warnings.Add("An employee has the same number.");
        return warnings;
    }

    public async Task<Result<FinanceBankNumberDto>> Number(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var number = await db.FinancePartyBankDetails.Where(item => item.Id == id && item.CompanyId == companyId).Select(item => item.AccountNumber).FirstOrDefaultAsync();
        return number is null ? NoDetail : new FinanceBankNumberDto { AccountNumber = number };
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinancePartyBankDetailRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinancePartyBankDetail, actor, companyId, async () =>
        {
            if (request.Method is not (FinancePaymentMethod.Transfer or FinancePaymentMethod.MobileMoney)) return Error.Validation("FinanceLedger.Method", "Choose a bank account or mobile money. A cheque needs no bank details.");
            var phone = request.Method == FinancePaymentMethod.MobileMoney;
            if (FinanceBankAccounts.Wrong(request.BankName, request.Branch, request.AccountNumber, request.Swift, phone) is { } wrong) return wrong;
            if (FinanceBankAccounts.Text(request.AccountName) is not { Length: <= 100 } owner) return Error.Validation("FinanceLedger.AccountName", "Enter the name on the account, within 100 characters.");
            if (FinanceBankAccounts.Text(request.Evidence) is not { Length: <= 500 } evidence) return Error.Validation("FinanceLedger.Evidence", "Say what the details are based on, such as a signed letter and its date, within 500 characters.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the account.");
            if (!await db.FinanceParties.AnyAsync(item => item.Id == request.PartyId && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Party", "Choose a supplier of this company.");
            var same = db.FinancePartyBankDetails.Where(item => item.PartyId == request.PartyId && item.Method == request.Method && item.CurrencyId == request.CurrencyId && item.EndedAt == null);
            if (await same.AnyAsync(item => item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.BankDetailWaiting", "New details for this supplier already wait for approval. Decide those first.");
            var number = FinanceBankAccounts.Clean(phone ? request.AccountNumber.Trim().TrimStart('+') : request.AccountNumber);
            var detail = new FinancePartyBankDetail
            {
                Id = Guid.NewGuid(), CompanyId = companyId, PartyId = request.PartyId, Method = request.Method, CurrencyId = request.CurrencyId, BankName = request.BankName.Trim(), Branch = FinanceBankAccounts.Text(request.Branch),
                Swift = FinanceBankAccounts.Text(request.Swift)?.ToUpperInvariant(), AccountName = owner, AccountNumber = number, Evidence = evidence, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinancePartyBankDetails.Add(detail);
            await db.SaveChangesAsync();
            return detail.Id;
        });

    /// <summary>The second person called the supplier on a number known before the request. The details used so far end now.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, ApproveFinancePartyBankDetailRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinancePartyBankDetail, actor, companyId, async () =>
        {
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            var detail = found.Value;
            if (detail.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve bank details you entered.");
            if (FinanceBankAccounts.Text(request.CalledPerson) is not { Length: <= 200 } called) return Error.Validation("FinanceLedger.Called", "Call the supplier on a number you had before this request, and enter who confirmed the details.");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (request.CalledOn > today || request.CalledOn < DateOnly.FromDateTime(detail.CreatedAt)) return Error.Validation("FinanceLedger.CalledOn", "The call is made after the request, and not later than today.");
            var now = DateTime.UtcNow;
            foreach (var old in await db.FinancePartyBankDetails.Where(item => item.PartyId == detail.PartyId && item.Method == detail.Method && item.CurrencyId == detail.CurrencyId && item.Status == FinanceDecision.Approved && item.EndedAt == null).ToListAsync())
                (old.EndedAt, old.EndedById, old.EndReason) = (now, actor, "Replaced by newer details");
            // The old one must end first: only one can be in use.
            await db.SaveChangesAsync();
            (detail.Status, detail.DecidedAt, detail.DecidedById, detail.CalledPerson, detail.CalledOn) = (FinanceDecision.Approved, now, actor, called, request.CalledOn);
            await db.SaveChangesAsync();
            return id;
        });

    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinancePartyBankDetail, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            (found.Value.Status, found.Value.DecidedAt, found.Value.DecidedById, found.Value.DecisionReason) = (FinanceDecision.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Stops the use of details at once. It takes one person, because it can only prevent a payment.</summary>
    public Task<Result<Guid>> End(Guid companyId, Guid id, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEndFinancePartyBankDetail, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var detail = await db.FinancePartyBankDetails.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (detail is null) return NoDetail;
            if (detail.Status != FinanceDecision.Approved || detail.EndedAt is not null) return Error.Conflict("FinanceLedger.BankDetailOff", "These details are not in use.");
            (detail.EndedAt, detail.EndedById, detail.EndReason) = (DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Result<FinancePartyBankDetail>> Waiting(Guid companyId, Guid id)
    {
        var detail = await db.FinancePartyBankDetails.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (detail is null) return NoDetail;
        return detail.Status == FinanceDecision.AwaitingApproval ? detail : Error.Conflict("FinanceLedger.Decided", "These details are already decided.");
    }
}

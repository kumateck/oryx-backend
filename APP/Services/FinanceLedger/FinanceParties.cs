using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The customers and suppliers of one company's books. Facts bring their own; a person adds one for an entry by hand.</summary>
public sealed class FinanceParties(ApplicationDbContext db)
{
    public async Task<Result<Paginateable<List<FinancePartyDto>>>> List(Guid companyId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var names = db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId);
        if (!string.IsNullOrEmpty(search)) names = names.Where(item => item.Name.ToLower().Contains(search));
        return await FinanceLedgerPages.Of(names.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new FinancePartyDto { Id = item.Id, Name = item.Name, PaymentDays = item.PaymentDays, Version = item.Version }), page, pageSize);
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinancePartyRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceParty, actor, companyId, async () =>
        {
            if (await Wrong(companyId, null, request.Name, request.PaymentDays) is { } wrong) return wrong;
            var id = Guid.NewGuid();
            db.FinanceParties.Add(new FinanceParty
            {
                Id = id, CompanyId = companyId, Key = FinanceParty.ByHand + id, Name = request.Name.Trim(), PaymentDays = request.PaymentDays, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            });
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>A changed number of payment days counts for new documents. A due date already given stays.</summary>
    public Task<Result<Guid>> Edit(Guid companyId, Guid id, EditFinancePartyRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceParty, actor, companyId, async () =>
        {
            var party = await db.FinanceParties.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (party is null) return Error.NotFound("FinanceLedger.Party", "The customer or supplier was not found.");
            if (party.Version != request.Version) return Error.Conflict("FinanceLedger.Changed", "Someone changed this customer or supplier. Refresh and try again.");
            if (await Wrong(companyId, id, request.Name, request.PaymentDays) is { } wrong) return wrong;
            (party.Name, party.PaymentDays, party.UpdatedAt, party.UpdatedById) = (request.Name.Trim(), request.PaymentDays, DateTime.UtcNow, actor);
            party.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Error> Wrong(Guid companyId, Guid? id, string value, int days)
    {
        var name = value?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200) return Error.Validation("FinanceLedger.PartyName", "Enter the name, within 200 characters.");
        if (days is < 0 or > 365) return Error.Validation("FinanceLedger.PaymentDays", "Enter payment days from 0 to 365.");
        return await db.FinanceParties.AnyAsync(item => item.CompanyId == companyId && item.Id != id && item.Name.ToLower() == name.ToLower())
            ? Error.Conflict("FinanceLedger.PartyName", $"{name} is already on the list.") : null;
    }
}

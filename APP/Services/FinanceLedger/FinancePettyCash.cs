using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The petty cash boxes of one company: who keeps them, what the books say they hold and what a count should find.</summary>
public sealed class FinancePettyCash(ApplicationDbContext db)
{
    private static readonly Error NoBox = Error.NotFound("FinanceLedger.PettyCash", "The petty cash box was not found.");

    /// <summary>
    /// What the books say a box holds, and what went in or out that is not in the books yet. Money spent, or given back by staff, moved
    /// when it was written down; money between the box and the bank moves once it is approved, and an advance once it is paid.
    /// </summary>
    internal static async Task<(decimal InBooks, decimal Ledger, decimal NotInBooks)> State(ApplicationDbContext db, Guid boxId)
    {
        var moves = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PettyCash && move.ItemId == boxId);
        var open = await db.FinanceExpenseDocuments.AsNoTracking().Where(item => item.BoxId == boxId && (item.Status == FinanceExpenseStatus.Submitted || item.Status == FinanceExpenseStatus.Approved)
                && !db.FinanceEvents.Any(fact => fact.CompanyId == item.CompanyId && fact.SourceKey == "expense:" + item.Id.ToString() && fact.Status == FinanceEventStatus.Posted))
            .Select(item => new { item.Kind, item.Status, item.Amount, item.Expected, item.PaidOn, Lines = item.Lines.Sum(line => line.Amount) }).ToListAsync();
        var waiting = open.Sum(item => item.Kind switch
        {
            FinanceExpenseKind.PettyCashVoucher => -item.Lines,
            FinanceExpenseKind.AdvanceReturn => item.Amount!.Value,
            FinanceExpenseKind.Advance when item.PaidOn is not null => -item.Amount!.Value,
            FinanceExpenseKind.PettyCashTopUp when item.Status == FinanceExpenseStatus.Approved => item.Amount!.Value,
            FinanceExpenseKind.PettyCashBanking when item.Status == FinanceExpenseStatus.Approved => -item.Amount!.Value,
            FinanceExpenseKind.PettyCashCount when item.Status == FinanceExpenseStatus.Approved => item.Amount!.Value - item.Expected!.Value,
            _ => 0,
        });
        return (await moves.SumAsync(move => move.CurrencyAmount), await moves.SumAsync(move => move.Amount), waiting);
    }

    public async Task<Result<List<FinancePettyCashBoxDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var boxes = await db.FinancePettyCashBoxes.AsNoTracking().Include(item => item.Currency).Include(item => item.Keeper).Where(item => item.CompanyId == companyId)
            .OrderBy(item => item.ClosedAt != null).ThenBy(item => item.Name).ToListAsync();
        var rows = new List<FinancePettyCashBoxDto>();
        foreach (var box in boxes) rows.Add(await Row(box));
        return rows;
    }

    public async Task<Result<FinancePettyCashBoxDto>> Box(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var box = await db.FinancePettyCashBoxes.AsNoTracking().Include(item => item.Currency).Include(item => item.Keeper).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        return box is null ? NoBox : await Row(box);
    }

    private async Task<FinancePettyCashBoxDto> Row(FinancePettyCashBox box)
    {
        var (books, ledger, waiting) = await State(db, box.Id);
        return new FinancePettyCashBoxDto
        {
            Id = box.Id, Name = box.Name, Currency = new() { Id = box.Currency.Id, Name = box.Currency.Name, Symbol = box.Currency.Symbol }, FixedAmount = box.FixedAmount, PaymentLimit = box.PaymentLimit,
            KeeperId = box.KeeperId, Keeper = $"{box.Keeper.FirstName} {box.Keeper.LastName}", IsClosed = box.ClosedAt is not null, Version = box.Version,
            InBooks = books, Ledger = ledger, NotInBooks = waiting, InBox = books + waiting,
            LastCount = await db.FinanceExpenseDocuments.Where(item => item.BoxId == box.Id && item.Kind == FinanceExpenseKind.PettyCashCount && item.Status == FinanceExpenseStatus.Approved).MaxAsync(item => (DateOnly?)item.Date),
        };
    }

    /// <summary>The people of the company, one of whom keeps a box.</summary>
    public async Task<Result<List<FinanceOptionDto>>> Keepers(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceCompanyMembers.AsNoTracking().Where(item => item.CompanyId == companyId && !item.User.IsDisabled).OrderBy(item => item.User.FirstName).ThenBy(item => item.User.LastName)
            .Select(item => new FinanceOptionDto { Id = item.UserId, Name = item.User.FirstName + " " + item.User.LastName }).ToListAsync();
    }

    /// <param name="id">Empty for a new box.</param>
    public Task<Result<Guid>> Save(Guid companyId, Guid? id, SaveFinancePettyCashBoxRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, id is null ? PermissionKeys.CanCreateFinancePettyCashBox : PermissionKeys.CanEditFinancePettyCashBox, actor, companyId, async () =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100) return Error.Validation("FinanceLedger.PettyCash", "Name the box, within 100 characters.");
            if (await db.FinancePettyCashBoxes.AnyAsync(item => item.CompanyId == companyId && item.Id != id && item.Name.ToLower() == name.ToLower()))
                return Error.Conflict("FinanceLedger.PettyCash", $"{name} is already on the list.");
            if (FinanceExpenseSetup.Limit(request.FixedAmount) is not null) return Error.Validation("FinanceLedger.PettyCash", "Enter the fixed amount of the box, above zero with at most 2 decimals.");
            if (FinanceExpenseSetup.Limit(request.PaymentLimit) is { } wrong) return wrong;
            var box = id is null ? new FinancePettyCashBox { Id = Guid.NewGuid(), CompanyId = companyId, CurrencyId = request.CurrencyId, CreatedAt = DateTime.UtcNow, CreatedById = actor }
                : await db.FinancePettyCashBoxes.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (box is null) return NoBox;
            if (id is not null && box.Version != request.Version) return FinanceExpenseSetup.Changed;
            if (box.CurrencyId != request.CurrencyId) return Error.Conflict("FinanceLedger.PettyCash", "A box keeps its currency. Add another box for another currency.");
            if (id is null && !await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose a currency from the list.");
            if (!request.IsClosed && !await db.FinanceCompanyMembers.AnyAsync(item => item.CompanyId == companyId && item.UserId == request.KeeperId && !item.User.IsDisabled))
                return Error.Validation("FinanceLedger.PettyCash", "Choose a keeper who has access to this company.");
            if (id is not null && box.KeeperId != request.KeeperId && await Undecided(box.Id))
                return Error.Conflict("FinanceLedger.PettyCash", "Decide what waits for this box before another person keeps it, and count the cash together.");
            if (request.IsClosed && box.ClosedAt is null)
            {
                var (books, _, waiting) = await State(db, box.Id);
                if (books != 0 || waiting != 0 || await Undecided(box.Id)) return Error.Conflict("FinanceLedger.PettyCash", "Only an empty box can be closed. Take the cash to the bank and decide what waits first.");
            }
            (box.Name, box.FixedAmount, box.PaymentLimit, box.KeeperId) = (name, request.FixedAmount, request.PaymentLimit, request.KeeperId);
            box.ClosedAt = request.IsClosed ? box.ClosedAt ?? DateTime.UtcNow : null;
            if (id is null) db.FinancePettyCashBoxes.Add(box);
            else { box.Version++; (box.UpdatedAt, box.UpdatedById) = (DateTime.UtcNow, actor); }
            await db.SaveChangesAsync();
            return box.Id;
        });

    private Task<bool> Undecided(Guid box) => db.FinanceExpenseDocuments.AnyAsync(item => item.BoxId == box && item.Status == FinanceExpenseStatus.Submitted);
}

using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The cost centres of a company. An entry line and an amount of a fact can name one; see docs/finance-ledger.md.</summary>
public sealed class FinanceCostCentres(ApplicationDbContext db)
{
    public async Task<Result<List<FinanceCostCentreDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Code).Select(item => new FinanceCostCentreDto
        {
            Id = item.Id, Code = item.Code, Name = item.Name, DepartmentId = item.DepartmentId, Department = item.Department == null ? null : item.Department.Name,
            ManagerId = item.ManagerId, Manager = item.Manager == null ? null : item.Manager.FirstName + " " + item.Manager.LastName, IsClosed = item.ClosedAt != null, Version = item.Version,
        }).ToListAsync();
    }

    public async Task<Result<FinanceCostCentreChoicesDto>> Choices(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return new FinanceCostCentreChoicesDto
        {
            Departments = await db.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            People = await db.FinanceCompanyMembers.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.User.FirstName).ThenBy(item => item.User.LastName)
                .Select(item => new FinanceOptionDto { Id = item.UserId, Name = item.User.FirstName + " " + item.User.LastName }).ToListAsync(),
        };
    }

    /// <summary>The open cost centre that counts the work of a department, for facts and checks that only know the department.</summary>
    public static Task<Guid?> OfDepartment(ApplicationDbContext db, Guid companyId, Guid? departmentId) => departmentId is null ? Task.FromResult<Guid?>(null)
        : db.FinanceCostCentres.Where(item => item.CompanyId == companyId && item.DepartmentId == departmentId && item.ClosedAt == null).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceCostCentreRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCostCentre, actor, companyId, async () =>
        {
            var code = request.Code?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code) || code.Length > 20 || !code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '.'))
                return Error.Validation("FinanceLedger.CostCentreCode", "Enter a code of up to 20 letters, digits, dots or dashes.");
            if (await db.FinanceCostCentres.AnyAsync(item => item.CompanyId == companyId && item.Code == code))
                return Error.Conflict("FinanceLedger.CostCentreCode", $"Cost centre {code} already exists.");
            if (await Wrong(companyId, null, request.Name, request.DepartmentId, request.ManagerId) is { } wrong) return wrong;
            var centre = new FinanceCostCentre
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Code = code, Name = request.Name.Trim(), DepartmentId = request.DepartmentId, ManagerId = request.ManagerId,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceCostCentres.Add(centre);
            await db.SaveChangesAsync();
            return centre.Id;
        });

    public Task<Result<Guid>> Edit(Guid companyId, Guid id, EditFinanceCostCentreRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceCostCentre, actor, companyId, async () =>
        {
            var centre = await db.FinanceCostCentres.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (centre is null) return Error.NotFound("FinanceLedger.CostCentre", "The cost centre was not found.");
            if (centre.Version != request.Version) return Error.Conflict("FinanceLedger.Changed", "Someone changed this cost centre. Refresh and try again.");
            if (await Wrong(companyId, centre, request.Name, request.DepartmentId, request.ManagerId) is { } wrong) return wrong;
            if (request.IsClosed && centre.ClosedAt is null && await db.FinanceEntryLines.AnyAsync(line => line.CostCentreId == id && line.Entry.Status == FinanceEntryStatus.AwaitingApproval))
                return Error.Conflict("FinanceLedger.CostCentreWaiting", "An entry waiting for approval uses this cost centre. Decide it first.");
            (centre.Name, centre.DepartmentId, centre.ManagerId, centre.UpdatedAt, centre.UpdatedById) = (request.Name.Trim(), request.DepartmentId, request.ManagerId, DateTime.UtcNow, actor);
            if (!request.IsClosed) (centre.ClosedAt, centre.ClosedById) = (null, null);
            else if (centre.ClosedAt is null) (centre.ClosedAt, centre.ClosedById) = (DateTime.UtcNow, actor);
            centre.Version++;
            await db.SaveChangesAsync();
            await FinanceEvents.TryWaitingNow(db, companyId);
            return id;
        });

    /// <summary>Why the cost centres on these lines cannot be used, or nothing. A person must name one where the account asks for it; a fact without one still posts.</summary>
    internal static async Task<Error> Refused(ApplicationDbContext db, Guid companyId, List<CreateFinanceEntryLineRequest> lines, List<FinanceAccount> accounts, bool byHand)
    {
        FinanceAccount Of(CreateFinanceEntryLineRequest line) => accounts.Single(item => item.Id == line.AccountId);
        if (byHand && lines.FirstOrDefault(line => line.CostCentreId is null && Of(line) is { NeedsCostCentre: true, Control: null }) is { } bare)
            return Error.Validation("FinanceLedger.CostCentre", $"Choose the cost centre on the line for {Of(bare).Name}.");
        var wanted = lines.Select(line => line.CostCentreId).OfType<Guid>().Distinct().ToList();
        if (wanted.Count == 0) return null;
        if (lines.Any(line => line.CostCentreId is not null && Of(line).Control is not null))
            return Error.Validation("FinanceLedger.CostCentre", "A line on an account for customers or suppliers takes no cost centre.");
        var known = await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId && wanted.Contains(item.Id)).ToListAsync();
        if (known.Count != wanted.Count) return Error.Validation("FinanceLedger.CostCentre", "Choose a cost centre of this company.");
        return known.FirstOrDefault(item => item.ClosedAt is not null) is { } closed
            ? Error.Validation("FinanceLedger.CostCentreClosed", $"Cost centre {closed.Code} {closed.Name} is closed.") : null;
    }

    private async Task<Error> Wrong(Guid companyId, FinanceCostCentre own, string value, Guid? department, Guid? manager)
    {
        var name = value?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200) return Error.Validation("FinanceLedger.CostCentreName", "Enter the name, within 200 characters.");
        if (department is not null && department != own?.DepartmentId)
        {
            if (!await db.Departments.AnyAsync(item => item.Id == department)) return Error.Validation("FinanceLedger.Department", "Choose a department from the list.");
            if (await db.FinanceCostCentres.Where(item => item.CompanyId == companyId && item.DepartmentId == department).Select(item => item.Code + " " + item.Name).FirstOrDefaultAsync() is { } taken)
                return Error.Conflict("FinanceLedger.Department", $"{taken} already counts the work of this department.");
        }
        return manager is not null && manager != own?.ManagerId && !await FinanceLedgerWork.IsMember(db, companyId, manager)
            ? Error.Validation("FinanceLedger.Manager", "Choose a person with access to this company.") : null;
    }
}

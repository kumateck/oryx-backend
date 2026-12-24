using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What projects cost, from posted entries only, and how much of it is an asset.</summary>
public sealed class FinanceProjects(ApplicationDbContext db)
{
    private static readonly Error NoProject = Error.NotFound("FinanceLedger.Project", "The project was not found.");

    private static IQueryable<FinanceExpenseMove> Moves(ApplicationDbContext db, Guid project) =>
        db.FinanceExpenseMoves.AsNoTracking().Where(move => move.Register == FinanceExpenseRegister.Project && move.ItemId == project);

    /// <summary>What a project cost so far and what is already paid ahead for it, in the ledger currency.</summary>
    internal static async Task<decimal> CostOf(ApplicationDbContext db, Guid project) => await Moves(db, project).SumAsync(move => move.Amount) + await Ahead(db, project);

    private static Task<decimal> Ahead(ApplicationDbContext db, Guid project) => db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost
        && db.FinancePrepaidCosts.Any(item => item.Id == move.ItemId && item.Line.ProjectId == project)).SumAsync(move => move.Amount);

    /// <summary>Why a project cannot be finished yet: a document with its costs is not in the books, or a prepaid cost is not used up.</summary>
    internal static async Task<Error> Unfinished(ApplicationDbContext db, Guid project)
    {
        var open = await db.FinanceExpenseLines.AsNoTracking().Where(line => line.ProjectId == project && (line.Document.Status == FinanceExpenseStatus.Submitted || line.Document.Status == FinanceExpenseStatus.Approved)
                && !db.FinanceEvents.Any(fact => fact.CompanyId == line.CompanyId && fact.SourceKey == "expense:" + line.DocumentId.ToString() && fact.Status == FinanceEventStatus.Posted))
            .Select(line => new { line.Document.Kind, line.Document.Number }).FirstOrDefaultAsync();
        if (open is not null) return Error.Conflict("FinanceLedger.Project", $"{FinanceExpenseDocument.NumberOf(open.Kind, open.Number)} has costs of this project and is not in the books yet.");
        return await Ahead(db, project) == 0 ? null : Error.Conflict("FinanceLedger.Project", "A prepaid cost of this project is not used up yet. End it first.");
    }

    public async Task<Result<Paginateable<List<FinanceProjectDto>>>> List(Guid companyId, bool? closed, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var projects = db.FinanceProjects.AsNoTracking().Where(item => item.CompanyId == companyId && (closed == null || item.ClosedAt != null == closed));
        if (!string.IsNullOrEmpty(search)) projects = projects.Where(item => (item.Code + " " + item.Name).ToLower().Contains(search));
        return await FinanceLedgerPages.Of(projects.OrderBy(item => item.ClosedAt != null).ThenBy(item => item.Code).Select(item => new FinanceProjectDto
        {
            Id = item.Id, Code = item.Code, Name = item.Name, RndProjectId = item.RndProjectId, RndProject = item.RndProject == null ? null : item.RndProject.Code, Budget = item.Budget, SpentBefore = item.SpentBefore, CapitaliseFrom = item.CapitaliseFrom,
            CapitalAccount = item.CapitalAccount == null ? null : item.CapitalAccount.Number + " " + item.CapitalAccount.Name, IsClosed = item.ClosedAt != null, Version = item.Version,
            Cost = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.Project && move.ItemId == item.Id).Sum(move => move.Amount),
            Expensed = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.Project && move.ItemId == item.Id && move.Account.Type == FinanceAccountType.Expense).Sum(move => move.Amount),
            Capital = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.Project && move.ItemId == item.Id && move.AccountId == item.CapitalAccountId).Sum(move => move.Amount),
        }), page, pageSize);
    }

    public async Task<Result<FinanceProjectDetailDto>> Project(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var item = await db.FinanceProjects.AsNoTracking().IgnoreAutoIncludes().Include(row => row.RndProject).Include(row => row.CapitalAccount).FirstOrDefaultAsync(row => row.Id == id && row.CompanyId == companyId);
        if (item is null) return NoProject;
        var costs = (await Moves(db, id).GroupBy(move => new { Category = move.Line == null ? null : move.Line.Category.Name, move.AccountId, move.Account.Number, move.Account.Name, move.Account.Type })
            .Select(group => new { group.Key, Amount = group.Sum(move => move.Amount) }).ToListAsync()).Where(row => row.Amount != 0).ToList();
        return new FinanceProjectDetailDto
        {
            Id = item.Id, Code = item.Code, Name = item.Name, RndProjectId = item.RndProjectId, RndProject = item.RndProject is null ? null : $"{item.RndProject.Code} {item.RndProject.Title}", Budget = item.Budget, SpentBefore = item.SpentBefore,
            CapitaliseFrom = item.CapitaliseFrom, CapitalAccount = item.CapitalAccount is null ? null : $"{item.CapitalAccount.Number} {item.CapitalAccount.Name}", IsClosed = item.ClosedAt is not null, Version = item.Version,
            Cost = costs.Sum(row => row.Amount), Expensed = costs.Where(row => row.Key.Type == FinanceAccountType.Expense).Sum(row => row.Amount), Capital = costs.Where(row => row.Key.AccountId == item.CapitalAccountId).Sum(row => row.Amount),
            ByType = costs.OrderBy(row => row.Key.Number, StringComparer.Ordinal).ThenBy(row => row.Key.Category).Select(row => new FinanceProjectCostDto
            {
                Category = row.Key.Category ?? "Moved when the project ended", Account = $"{row.Key.Number} {row.Key.Name}", IsAsset = row.Key.Type == FinanceAccountType.Asset, Amount = row.Amount,
            }).ToList(),
        };
    }

    /// <summary>Research projects that no project here follows yet.</summary>
    public async Task<Result<List<FinanceOptionDto>>> Research(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.RndProjects.AsNoTracking().IgnoreAutoIncludes().Where(item => !db.FinanceProjects.Any(project => project.CompanyId == companyId && project.RndProjectId == item.Id)).OrderBy(item => item.Code)
            .Select(item => new FinanceOptionDto { Id = item.Id, Name = item.Code + " " + item.Title }).Take(500).ToListAsync();
    }

    /// <param name="id">Empty for a new project.</param>
    public Task<Result<Guid>> Save(Guid companyId, Guid? id, SaveFinanceProjectRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, id is null ? PermissionKeys.CanCreateFinanceProject : PermissionKeys.CanEditFinanceProject, actor, companyId, async () =>
        {
            var (code, name) = (request.Code?.Trim(), request.Name?.Trim());
            if (string.IsNullOrEmpty(code) || code.Length > 30 || string.IsNullOrEmpty(name) || name.Length > 200)
                return Error.Validation("FinanceLedger.Project", "Enter a code within 30 characters and a name within 200.");
            if (await db.FinanceProjects.AnyAsync(item => item.CompanyId == companyId && item.Id != id && item.Code.ToLower() == code.ToLower())) return Error.Conflict("FinanceLedger.Project", $"Project {code} is already on the list.");
            if ((FinanceExpenseSetup.Limit(request.Budget) ?? FinanceExpenseSetup.Limit(request.SpentBefore)) is not null) return Error.Validation("FinanceLedger.Project", "Enter a budget and what was spent before above zero with at most 2 decimals, or leave them empty.");
            if (request.RndProjectId is { } research && (!await db.RndProjects.AnyAsync(item => item.Id == research) || await db.FinanceProjects.AnyAsync(item => item.CompanyId == companyId && item.Id != id && item.RndProjectId == research)))
                return Error.Validation("FinanceLedger.Project", "Choose a research project that no other project here follows.");
            var project = id is null ? new FinanceProject { Id = Guid.NewGuid(), CompanyId = companyId, CreatedAt = DateTime.UtcNow, CreatedById = actor }
                : await db.FinanceProjects.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (project is null) return NoProject;
            if (id is not null && project.Version != request.Version) return FinanceExpenseSetup.Changed;
            if (project.ClosedAt is not null) return Error.Conflict("FinanceLedger.Project", "A finished project cannot change.");
            (project.Code, project.Name, project.RndProjectId, project.Budget, project.SpentBefore) = (code, name, request.RndProjectId, request.Budget, request.SpentBefore);
            if (id is null) db.FinanceProjects.Add(project);
            else { project.Version++; (project.UpdatedAt, project.UpdatedById) = (DateTime.UtcNow, actor); }
            await db.SaveChangesAsync();
            return project.Id;
        });
}

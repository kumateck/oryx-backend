using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What people may read of the regulations and licences.</summary>
public sealed class EhsComplianceViews(ApplicationDbContext db)
{
    private const int LargestPage = 100;
    private static DateTime Today => DateTime.UtcNow.Date;

    public async Task<Result<Paginateable<IEnumerable<EhsRegulationLineDto>>>> Regulations(EhsRegulationQuery query, Guid actor)
    {
        if (!(await EhsAccess.For(db, actor)).Holds(PermissionKeys.CanViewEhsRegulations)) return EhsWork.Refused(PermissionKeys.CanViewEhsRegulations);
        var found = db.EhsRegulations.AsNoTracking();
        if (query.Ended is { } ended) found = found.Where(item => ended == (item.EndedAt != null));
        if (query.TypeId is { } type) found = found.Where(item => item.Types.Any(link => link.TypeId == type));
        if (query.GoverningBodyId is { } body) found = found.Where(item => item.GoverningBodyId == body);
        if (query.SiteId is { } site) found = found.Where(item => item.Sites.Count == 0 || item.Sites.Any(link => link.SiteId == site));
        if (query.ResponsibleId is { } person) found = found.Where(item => item.ResponsibleId == person);
        if (Words(query.Search) is { } words) found = found.Where(item => item.Reference.ToLower().Contains(words) || item.Title.ToLower().Contains(words));
        // The status follows from the checks and licences by one rule in code, so it is not asked of the database. A company has some hundreds of these at most.
        var today = Today;
        var lines = (await WithParts(found).ToListAsync()).Select(item => Fill(new EhsRegulationLineDto(), item, today)).Where(item => (query.Status is null || item.Status == query.Status) && (!query.CheckDue || item.CheckDue));
        return Page(lines.OrderBy(item => item.Ended).ThenBy(item => item.Reference, StringComparer.OrdinalIgnoreCase), query.Page, query.PageSize);
    }

    public async Task<Result<EhsRegulationDto>> Regulation(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var regulation = await WithParts(db.EhsRegulations.AsNoTracking()).Include(item => item.Assessments).ThenInclude(item => item.CreatedBy).FirstOrDefaultAsync(item => item.Id == id);
        if (regulation is null || !access.Holds(PermissionKeys.CanViewEhsRegulations)) return EhsRegulations.NoRegulation;
        var shown = Fill(new EhsRegulationDto(), regulation, Today);
        (shown.Requirements, shown.Notes, shown.EndedAt, shown.Version, shown.Used) = (regulation.Requirements, regulation.Notes, regulation.EndedAt, regulation.Version, await EhsRegulations.Used(db, id));
        if (access.Holds(PermissionKeys.CanViewEhsLicences)) shown.ExpiredLicences = EhsRegulations.Expired(regulation, Today).Select(item => item.Name).Order().ToList();
        var checks = regulation.Assessments.Select(item => item.Id).ToList();
        var files = await FilesOf(access, db.EhsFiles.Where(item => item.AssessmentId != null && checks.Contains(item.AssessmentId.Value)));
        shown.Assessments = EhsRegulations.Newest(regulation).Select(item => new EhsAssessmentDto
        {
            Id = item.Id, Day = DateOnly.FromDateTime(item.Day), Result = item.Result, Comment = item.Comment, NextCheck = DateOnly.FromDateTime(item.NextCheck), By = NameOf(item.CreatedBy), At = item.CreatedAt,
            MayAddFiles = access.Holds(PermissionKeys.CanAddEhsFile) && access.Holds(PermissionKeys.CanAssessEhsRegulation) && EhsRegulations.TakesFiles(regulation, item, actor), Files = files[item.Id].ToList(),
        }).ToList();
        shown.Files = (await FilesOf(access, db.EhsFiles.Where(item => item.RegulationId == id)))[id].ToList();
        return shown;
    }

    public async Task<Result<List<EhsHistoryDto>>> RegulationHistory(Guid id, Guid actor) =>
        (await EhsAccess.For(db, actor)).Holds(PermissionKeys.CanViewEhsRegulations) && await db.EhsRegulations.AnyAsync(item => item.Id == id)
            ? await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.RegulationId == id)) : EhsRegulations.NoRegulation;

    public async Task<Result<EhsRegulationOptionsDto>> RegulationOptions() => new EhsRegulationOptionsDto
    {
        Sites = await Sites(), Types = await Choices(EhsListKind.RegulationType), GoverningBodies = await Choices(EhsListKind.GoverningBody), People = await People(PermissionKeys.CanViewEhsRegulations),
    };

    public async Task<Result<Paginateable<IEnumerable<EhsLicenceLineDto>>>> Licences(EhsLicenceQuery query, Guid actor)
    {
        if (!(await EhsAccess.For(db, actor)).Holds(PermissionKeys.CanViewEhsLicences)) return EhsWork.Refused(PermissionKeys.CanViewEhsLicences);
        var found = db.EhsLicences.AsNoTracking();
        if (query.Ended is { } ended) found = found.Where(item => ended == (item.EndedAt != null));
        if (query.RegulationId is { } regulation) found = found.Where(item => item.RegulationId == regulation);
        if (query.IssuedById is { } body) found = found.Where(item => item.IssuedById == body);
        if (query.SiteId is { } site) found = found.Where(item => item.Sites.Count == 0 || item.Sites.Any(link => link.SiteId == site));
        if (query.ResponsibleId is { } person) found = found.Where(item => item.ResponsibleId == person);
        if (Words(query.Search) is { } words) found = found.Where(item => item.Name.ToLower().Contains(words) || item.Terms.Any(term => term.DocumentNumber.ToLower().Contains(words)));
        var (today, warn) = (Today, (await EhsSetup.Rules(db)).WarnLicenceDaysBefore);
        var lines = (await WithParts(found).ToListAsync()).Select(item => Fill(new EhsLicenceLineDto(), item, today, warn)).Where(item => query.Status is null || item.Status == query.Status);
        // What ran out or runs out first is what somebody must look at first.
        return Page(lines.OrderBy(item => item.Ended).ThenBy(item => item.EndsOn ?? DateOnly.MaxValue).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase), query.Page, query.PageSize);
    }

    public async Task<Result<EhsLicenceDto>> Licence(Guid id, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        var licence = await WithParts(db.EhsLicences.AsNoTracking()).Include(item => item.Terms).ThenInclude(item => item.CreatedBy).Include(item => item.Terms).ThenInclude(item => item.WithdrawnBy).FirstOrDefaultAsync(item => item.Id == id);
        if (licence is null || !access.Holds(PermissionKeys.CanViewEhsLicences)) return EhsLicences.NoLicence;
        var shown = Fill(new EhsLicenceDto(), licence, Today, (await EhsSetup.Rules(db)).WarnLicenceDaysBefore);
        (shown.Notes, shown.RenewalNote, shown.EndedAt, shown.Version, shown.Used) = (licence.Notes, licence.RenewalNote, licence.EndedAt, licence.Version, await EhsLicences.Used(db, id));
        var ids = licence.Terms.Select(item => item.Id).ToList();
        var files = await FilesOf(access, db.EhsFiles.Where(item => item.LicenceTermId != null && ids.Contains(item.LicenceTermId.Value)));
        var standing = EhsTerms.Standing(licence.Terms).ToList();
        shown.Terms = licence.Terms.OrderByDescending(item => item.FirstDay).ThenByDescending(item => item.CreatedAt).Select(item => new EhsLicenceTermDto
        {
            Id = item.Id, DocumentNumber = item.DocumentNumber, FirstDay = DateOnly.FromDateTime(item.FirstDay), LastDay = Day(item.LastDay), Current = EhsTerms.Counts(item, Today), GapDaysBefore = Gap(standing, item),
            RecordedBy = NameOf(item.CreatedBy), RecordedAt = item.CreatedAt, WithdrawnAt = item.WithdrawnAt, WithdrawnBy = NameOf(item.WithdrawnBy), WithdrawReason = item.WithdrawReason, Files = files[item.Id].ToList(),
        }).ToList();
        return shown;
    }

    public async Task<Result<List<EhsHistoryDto>>> LicenceHistory(Guid id, Guid actor) =>
        (await EhsAccess.For(db, actor)).Holds(PermissionKeys.CanViewEhsLicences) && await db.EhsLicences.AnyAsync(item => item.Id == id)
            ? await EhsReportViews.Lines(db, db.EhsHistory.Where(item => item.LicenceId == id)) : EhsLicences.NoLicence;

    public async Task<Result<EhsLicenceOptionsDto>> LicenceOptions() => new EhsLicenceOptionsDto
    {
        Sites = await Sites(), GoverningBodies = await Choices(EhsListKind.GoverningBody), People = await People(PermissionKeys.CanViewEhsLicences),
        Regulations = await db.EhsRegulations.AsNoTracking().Where(item => item.EndedAt == null).OrderBy(item => item.Reference).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Reference + ": " + item.Title }).ToListAsync(),
    };

    private static IQueryable<EhsRegulation> WithParts(IQueryable<EhsRegulation> regulations) => regulations.Include(item => item.GoverningBody).Include(item => item.Responsible).Include(item => item.Types).ThenInclude(item => item.Type)
        .Include(item => item.Sites).ThenInclude(item => item.Site).Include(item => item.Assessments).Include(item => item.Licences).ThenInclude(item => item.Terms).AsSplitQuery();

    private static IQueryable<EhsLicence> WithParts(IQueryable<EhsLicence> licences) => licences.Include(item => item.Regulation).Include(item => item.IssuedBy).Include(item => item.Responsible)
        .Include(item => item.Sites).ThenInclude(item => item.Site).Include(item => item.Terms).AsSplitQuery();

    private static T Fill<T>(T line, EhsRegulation regulation, DateTime today) where T : EhsRegulationLineDto
    {
        var last = EhsRegulations.Last(regulation);
        (line.Id, line.Reference, line.Title, line.ResponsibleId, line.Responsible) = (regulation.Id, regulation.Reference, regulation.Title, regulation.ResponsibleId, NameOf(regulation.Responsible));
        line.Types = regulation.Types.Where(item => item.Type is not null).OrderBy(item => item.Type.Order).Select(item => Choice(item.TypeId, item.Type.Name)).ToList();
        line.GoverningBody = regulation.GoverningBody is { } body ? Choice(body.Id, body.Name) : null;
        line.Sites = regulation.Sites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => Choice(item.SiteId, item.Site.Name)).ToList();
        (line.Status, line.LastChecked, line.NextCheck, line.CheckDue, line.Ended) = (EhsRegulations.StatusOf(regulation, today), Day(last?.Day), Day(last?.NextCheck), EhsRegulations.CheckDue(regulation, today), regulation.EndedAt is not null);
        return line;
    }

    private static T Fill<T>(T line, EhsLicence licence, DateTime today, int warnDays) where T : EhsLicenceLineDto
    {
        var read = EhsTerms.Read(licence.Terms, today, warnDays);
        (line.Id, line.Name, line.ResponsibleId, line.Responsible) = (licence.Id, licence.Name, licence.ResponsibleId, NameOf(licence.Responsible));
        line.Regulation = licence.Regulation is { } regulation ? Choice(regulation.Id, $"{regulation.Reference}: {regulation.Title}") : null;
        line.IssuedBy = licence.IssuedBy is { } body ? Choice(body.Id, body.Name) : null;
        line.Sites = licence.Sites.Where(item => item.Site is not null).OrderBy(item => item.Site.Name).Select(item => Choice(item.SiteId, item.Site.Name)).ToList();
        (line.Status, line.DocumentNumber, line.EndsOn, line.StartsOn) = (read.Status, read.Shown?.DocumentNumber, Day(read.EndsOn), read.Status == EhsLicenceStatus.NotValidYet ? Day(read.Shown.FirstDay) : null);
        (line.RenewalAppliedOn, line.Ended) = (Day(licence.RenewalAppliedOn), licence.EndedAt is not null);
        return line;
    }

    /// <summary>The days between a term and the one before it, among those that were not withdrawn.</summary>
    private static int Gap(List<EhsLicenceTerm> standing, EhsLicenceTerm term) => standing.IndexOf(term) is > 0 and var place && standing[place - 1].LastDay is { } before ? (term.FirstDay - before).Days - 1 : 0;

    /// <summary>The files this person may open, by the part of the record they were added to.</summary>
    private async Task<ILookup<Guid, EhsReportFileDto>> FilesOf(EhsAccess access, IQueryable<EhsFile> files)
    {
        files = files.Where(item => access.Holds(PermissionKeys.CanViewEhsFile) && (access.SeesInjuries || !item.ShowsInjury));
        var owners = await files.AsNoTracking().Select(item => new { item.Id, Owner = item.AssessmentId ?? item.LicenceTermId ?? item.RegulationId }).ToDictionaryAsync(item => item.Id, item => item.Owner ?? Guid.Empty);
        return (await EhsReportViews.Files(files)).ToLookup(item => owners.GetValueOrDefault(item.Id));
    }

    private Task<List<EhsChoiceDto>> Sites() => db.Sites.AsNoTracking().OrderBy(item => item.Name).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync();
    private Task<List<EhsTypeChoiceDto>> Choices(EhsListKind kind) => db.EhsListItems.AsNoTracking().Where(item => item.Kind == kind).OrderBy(item => item.Order).ThenBy(item => item.Name).Select(item => new EhsTypeChoiceDto { Id = item.Id, Name = item.Name, Active = item.Active }).ToListAsync();
    private Task<List<EhsPersonChoiceDto>> People(string viewKey) => EhsRegulations.CanLookAfter(db, viewKey).AsNoTracking().OrderBy(item => item.FirstName).ThenBy(item => item.LastName)
        .Select(item => new EhsPersonChoiceDto { Id = item.Id, Name = item.FirstName + " " + item.LastName, Department = item.Department.Name }).ToListAsync();

    private static Paginateable<IEnumerable<T>> Page<T>(IEnumerable<T> lines, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, LargestPage);
        var all = lines.ToList();
        return PaginationHelper.Page(all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), page, pageSize, all.Count);
    }

    private static string Words(string search) => string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLower();
    private static DateOnly? Day(DateTime? time) => time is { } value ? DateOnly.FromDateTime(value) : null;
    private static EhsChoiceDto Choice(Guid id, string name) => new() { Id = id, Name = name };
    private static string NameOf(User user) => user is null ? null : $"{user.FirstName} {user.LastName}".Trim();
}

using APP.Services.Ehs;
using APP.Services.FinanceLedger;
using APP.Services.Kpis;
using APP.Tests.Ehs;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Reports.Kpis;
using DOMAIN.Entities.Sites;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;

namespace APP.Tests.Kpis;

public abstract class EhsKpiRules
{
    private protected EhsFixture Ehs;
    private static readonly DateTime Month = new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    private static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }
    private static Dictionary<string, KpiDto> ByCode(KpiReportDto report) => report.Groups.SelectMany(group => group.Kpis).ToDictionary(item => item.Code);

    private async Task<KpiReportDto> Ask(Guid? site, int months = 1) { await using var db = Ehs.Db(); return Good(await new EhsKpis(db).Get(new() { Year = 2026, Month = 5, Months = months, SiteId = site })); }

    private async Task Hours(Guid person, Guid site, int month, EhsWorkers workers, decimal hours)
    {
        await using var db = Ehs.Db(person);
        Good(await new EhsHoursBook(db).Save(new() { Year = 2026, Month = month, SiteId = site, Workers = workers, Hours = hours, People = 1000 }, person));
    }

    private async Task Hurt(Guid reporter, Guid site, Action<EhsPerson> what, EhsWorkRelated related = EhsWorkRelated.Yes, EhsReportStatus status = EhsReportStatus.InProgress, bool employee = true)
    {
        await using var db = Ehs.Db();
        var report = new EhsReport { Id = Guid.NewGuid(), Kind = EhsReportKind.Incident, Number = $"K-{Guid.NewGuid():N}"[..20], Title = "Example", HappenedAt = Month.AddDays(9), SiteId = site, ReportedById = reporter, WorkRelated = related, Status = status, SomebodyHurt = true };
        var person = new EhsPerson { Id = Guid.NewGuid(), ReportId = report.Id, Role = EhsPersonRole.Involved, EmployeeId = employee ? await Ehs.Employee("Hurt") : null, Name = employee ? null : "Outsider" };
        what(person);
        db.AddRange(report, person);
        await db.SaveChangesAsync();
    }

    protected async Task Injury_rates_count_only_what_the_standards_count()
    {
        var person = await Ehs.Person(PermissionKeys.CanRecordEhsHours); var site = await Ehs.Site();
        await Hours(person, site, 5, EhsWorkers.Employees, 100_000); await Hours(person, site, 5, EhsWorkers.Contractors, 20_000);
        await Hurt(person, site, item => { item.Outcome = EhsInjuryOutcome.LostTime; item.DaysAway = 10; });
        await Hurt(person, site, item => { item.Outcome = EhsInjuryOutcome.RestrictedWork; item.DaysRestricted = 4; });
        await Hurt(person, site, item => { item.Outcome = EhsInjuryOutcome.MedicalTreatment; item.Contractor = true; }, employee: false);
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.FirstAid);
        // None of these count: a visitor, an incident outside work, a cancelled report, and one nobody decided on.
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.LostTime, employee: false);
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.LostTime, EhsWorkRelated.No);
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.LostTime, status: EhsReportStatus.Cancelled);
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.LostTime, EhsWorkRelated.NotYetKnown);

        var report = await Ask(site); var kpis = ByCode(report);
        foreach (var (code, value) in new (string, decimal)[] { ("HoursWorked", 120_000), ("Fatalities", 0), ("LostTimeInjuries", 1), ("RecordableInjuries", 3), ("FirstAidInjuries", 1), ("LostDays", 10),
            ("RecordableRate", 25), ("LostTimeRate", 8.33m), ("DaysAwayRestrictedRate", 16.67m), ("SeverityRate", 83.33m), ("FatalityRate", 0), ("DaysSinceLostTime", 21) })
            Assert.True(kpis[code].Value == value, $"{code} is {kpis[code].Value}, not {value}");
        Assert.Equal((3m, 120_000m), (kpis["RecordableRate"].Top, kpis["RecordableRate"].Bottom));
        Assert.Contains(report.Warnings, item => item.StartsWith("1 injured person is not counted"));
        Assert.DoesNotContain(report.Warnings, item => item.Contains("no injury is recorded"));
        await Hurt(person, site, _ => { });
        Assert.Contains((await Ask(site)).Warnings, item => item.StartsWith("1 incident says that somebody was hurt"));

        // A death counts as recordable and as lost time, and never as days lost or as restricted work.
        await Hurt(person, site, item => { item.Fatal = true; item.DaysAway = 0; });
        kpis = ByCode(await Ask(site));
        Assert.Equal((1m, 2m, 4m, 10m), (kpis["Fatalities"].Value, kpis["LostTimeInjuries"].Value, kpis["RecordableInjuries"].Value, kpis["LostDays"].Value));
        Assert.Equal(16.67m, kpis["DaysAwayRestrictedRate"].Value);

        // An injury at a site without any hours would make the rate of the whole company too high, so there is none.
        var other = await Ehs.Site();
        Assert.NotNull(ByCode(await Ask(null))["RecordableRate"].Value);
        await Hurt(person, other, item => item.Outcome = EhsInjuryOutcome.MedicalTreatment);
        var company = ByCode(await Ask(null))["RecordableRate"];
        Assert.Null(company.Value); Assert.Contains("May 2026", company.Missing);

        // Without the hours of every month there is no rate, because it would be too high.
        kpis = ByCode(await Ask(site, 3));
        Assert.Null(kpis["RecordableRate"].Value); Assert.Contains("Mar 2026", kpis["RecordableRate"].Missing); Assert.Contains("Apr 2026", kpis["RecordableRate"].Missing);
        Assert.Equal(4, kpis["RecordableInjuries"].Value);
        await Hours(person, site, 3, EhsWorkers.Employees, 100_000); await Hours(person, site, 4, EhsWorkers.Employees, 100_000);
        Assert.Equal(12.5m, ByCode(await Ask(site, 3))["RecordableRate"].Value);
    }

    protected async Task An_incident_at_several_sites_counts_once_at_its_main_site()
    {
        var person = await Ehs.Person(PermissionKeys.CanRecordEhsHours); var site = await Ehs.Site(); var other = await Ehs.Site();
        await Hours(person, site, 5, EhsWorkers.Employees, 100_000); await Hours(person, other, 5, EhsWorkers.Employees, 100_000);
        var before = ByCode(await Ask(null));
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.MedicalTreatment);
        await using (var db = Ehs.Db())
        {
            db.EhsReportSites.Add(new() { Id = Guid.NewGuid(), SiteId = other, ReportId = (await db.EhsReports.SingleAsync(item => item.SiteId == site)).Id });
            await db.SaveChangesAsync();
        }
        var (main, second, all) = (ByCode(await Ask(site)), ByCode(await Ask(other)), ByCode(await Ask(null)));
        Assert.Equal((1m, 10m, 1m), (main["RecordableInjuries"].Value, main["RecordableRate"].Value, main["Incidents"].Value));
        Assert.Equal((0m, 0m, 0m), (second["RecordableInjuries"].Value, second["RecordableRate"].Value, second["Incidents"].Value));
        Assert.Equal((before["RecordableInjuries"].Value + 1, before["Incidents"].Value + 1), (all["RecordableInjuries"].Value, all["Incidents"].Value));
    }

    protected async Task The_rate_base_is_a_rule_of_the_company()
    {
        var person = await Ehs.Person(PermissionKeys.CanEditEhsRules, PermissionKeys.CanRecordEhsHours); var site = await Ehs.Site();
        await Hours(person, site, 5, EhsWorkers.Employees, 100_000);
        await Hurt(person, site, item => item.Outcome = EhsInjuryOutcome.MedicalTreatment);
        var rules = Good(await Ehs.Setup(person).GetRules());
        Assert.Equal(1_000_000, rules.InjuryRateHours);
        rules.InjuryRateHours = 500_000;
        Assert.Equal("Ehs.RateHours", (await Ehs.Setup(person).UpdateRules(rules, person)).Error.Code);
        rules.InjuryRateHours = 200_000;
        rules = Good(await Ehs.Setup(person).UpdateRules(rules, person));
        var rate = ByCode(await Ask(site))["RecordableRate"];
        Assert.Equal(2, rate.Value); Assert.Contains("200,000", rate.Name);
        // An older screen that does not know the rule leaves it as it is.
        rules.InjuryRateHours = null;
        rules = Good(await Ehs.Setup(person).UpdateRules(rules, person));
        Assert.Equal(200_000, rules.InjuryRateHours);
        rules.InjuryRateHours = 1_000_000; Good(await Ehs.Setup(person).UpdateRules(rules, person));
    }

    protected async Task Hours_are_recorded_corrected_and_checked()
    {
        var person = await Ehs.Person(PermissionKeys.CanRecordEhsHours); var stranger = await Ehs.Person(PermissionKeys.CanViewEhsHours); var site = await Ehs.Site();
        SaveEhsHoursRequest Request(int version, decimal hours = 160, int month = 5) => new() { Year = 2026, Month = month, SiteId = site, Hours = hours, People = 1, Note = "  From payroll ", Version = version };
        async Task<Result<int>> Save(SaveEhsHoursRequest request, Guid by) { await using var db = Ehs.Db(by); return await new EhsHoursBook(db).Save(request, by); }
        Assert.Equal("Ehs.Permission", (await Save(Request(0), stranger)).Error.Code);
        Assert.Equal("Ehs.HoursWorked", (await Save(Request(0, 745), person)).Error.Code);
        Assert.Equal("Ehs.Month", (await Save(Request(0, month: 13), person)).Error.Code);
        Assert.Equal(1, Good(await Save(Request(0), person)));
        Assert.Equal("Ehs.Changed", (await Save(Request(0, 100), person)).Error.Code);
        Assert.Equal(2, Good(await Save(Request(1, 150), person)));
        await using var db = Ehs.Db();
        var row = Assert.Single(Good(await new EhsHoursBook(db).Year(2026)).Hours, item => item.SiteId == site);
        Assert.Equal((150m, 1, "From payroll", 2), (row.Hours, row.People, row.Note, row.Version));
        Assert.Equal(0, Good(await new EhsHoursBook(db).Clocked(2026, 5)).Hours);
    }

    protected async Task The_outcome_of_an_injury_is_kept_private_and_must_make_sense()
    {
        var officer = await Ehs.Person(PermissionKeys.CanEditInjuryDetails, PermissionKeys.CanViewInjuryDetails, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident);
        var id = await Ehs.Report(officer, status: EhsReportStatus.InProgress);
        async Task<Result<Guid>> Save(SaveEhsInvolvedRequest request, Guid? person = null)
        {
            await using (var db = Ehs.Db()) request.Version = (await db.EhsReports.SingleAsync(item => item.Id == id)).Version;
            return await Ehs.Reports(officer).SaveInvolved(id, person, request, officer);
        }
        Assert.Equal("Ehs.DaysAway", (await Save(new() { Name = "Someone", Outcome = EhsInjuryOutcome.FirstAid, DaysAway = 2 })).Error.Code);
        Assert.Equal("Ehs.DaysRestricted", (await Save(new() { Name = "Someone", Outcome = EhsInjuryOutcome.MedicalTreatment, DaysRestricted = 2 })).Error.Code);
        Good(await Save(new() { Name = "Someone", Contractor = true, Outcome = EhsInjuryOutcome.LostTime, DaysAway = 6 }));
        await using var read = Ehs.Db();
        var person = await read.EhsPeople.SingleAsync(item => item.ReportId == id);
        Assert.True(person.Contractor); Assert.True((await read.EhsReports.SingleAsync(item => item.Id == id)).SomebodyHurt);
        Assert.True((await read.EhsHistory.SingleAsync(item => item.ReportId == id && item.NewValue.Contains("6 days away"))).Private);
        // An older screen that does not send them leaves them as they are.
        Good(await Save(new() { Name = "Someone else" }, person.Id));
        await using var again = Ehs.Db();
        var kept = await again.EhsPeople.SingleAsync(item => item.ReportId == id);
        Assert.Equal((EhsInjuryOutcome.LostTime, 6, true), (kept.Outcome, kept.DaysAway, kept.Contractor));
    }

    protected async Task Prevention_and_compliance_are_counted()
    {
        var person = await Ehs.Person(); var site = await Ehs.Site(); var due = Month.AddDays(14);
        await using (var db = Ehs.Db())
        {
            var report = new EhsReport { Id = Guid.NewGuid(), Kind = EhsReportKind.Incident, Number = $"K-{Guid.NewGuid():N}"[..20], Title = "Example", HappenedAt = Month.AddDays(2), SiteId = site, ReportedById = person };
            db.Add(report);
            EhsAction Work(DateTime? done, EhsActionStatus status) => new() { Id = Guid.NewGuid(), Number = $"K-{Guid.NewGuid():N}"[..20], ReportId = report.Id, Title = "Do", ResponsibleId = person, DueDate = due, DoneAt = done, Status = status };
            db.AddRange(Work(due.AddHours(20), EhsActionStatus.Done), Work(due.AddDays(3), EhsActionStatus.Closed), Work(null, EhsActionStatus.Open), Work(due.AddMonths(2), EhsActionStatus.Done), Work(null, EhsActionStatus.Cancelled));
            var type = await Ehs.Choice(EhsListKind.RegulationType, "Fire");
            foreach (var results in new EhsAssessmentResult[][] { [EhsAssessmentResult.NotMet, EhsAssessmentResult.Met], [EhsAssessmentResult.Partly], [] })
            {
                var rule = new EhsRegulation { Id = Guid.NewGuid(), Title = "Rule", Reference = Guid.NewGuid().ToString(), ReferenceKey = Guid.NewGuid().ToString(), ResponsibleId = person, CreatedAt = Month };
                rule.Sites.Add(new() { Id = Guid.NewGuid(), RegulationId = rule.Id, SiteId = site });
                rule.Assessments.AddRange(results.Select((result, place) => new EhsAssessment { Id = Guid.NewGuid(), RegulationId = rule.Id, Result = result, Day = Month.AddDays(place + 1), NextCheck = Month.AddYears(1) }));
                db.Add(rule);
            }
            foreach (var last in new DateTime?[] { null, Month.AddDays(5) })
            {
                var licence = new EhsLicence { Id = Guid.NewGuid(), Name = "Licence", ResponsibleId = person, CreatedAt = Month };
                licence.Sites.Add(new() { Id = Guid.NewGuid(), LicenceId = licence.Id, SiteId = site });
                licence.Terms.Add(new() { Id = Guid.NewGuid(), LicenceId = licence.Id, DocumentNumber = "1", FirstDay = Month, LastDay = last });
                db.Add(licence);
            }
            await db.SaveChangesAsync();
            // Saving stamps the day of creation itself, so it is put back to the month looked at.
            foreach (var item in db.EhsRegulations.Local) item.CreatedAt = Month;
            foreach (var item in db.EhsLicences.Local) item.CreatedAt = Month;
            await db.SaveChangesAsync();
        }
        var kpis = ByCode(await Ask(site));
        Assert.Equal((1m, 4m), (kpis["ActionsOnTime"].Top, kpis["ActionsOnTime"].Bottom)); Assert.Equal(2, kpis["ActionsOverdue"].Value);
        Assert.Equal((1m, 2m), (kpis["RegulationsMet"].Top, kpis["RegulationsMet"].Bottom)); Assert.Contains("1 never checked", kpis["RegulationsMet"].Note);
        Assert.Equal(50, kpis["LicencesValid"].Value);
        Assert.Equal(1, kpis["Incidents"].Value); Assert.Null(kpis["InspectionsOnTime"].Value); Assert.Null(kpis["DaysToClose"].Value);
    }

    protected async Task The_global_report_needs_the_other_keys_for_finance_and_safety()
    {
        async Task<KpiReportDto> Global(Guid person)
        {
            await using var db = Ehs.Db(person); var options = Options.Create(new FinanceLedgerOptions { Enabled = true });
            var finance = new FinancialKpis(db, new FinanceOpenItems(db, new FinanceEvents(db, new FinanceLedgerService(db), options, NullLogger<FinanceEvents>.Instance)));
            return Good(await new GlobalKpis(db, finance, new EhsKpis(db), options).Get(new() { Year = 2026, Month = 5, Months = 1, CompanyId = Guid.NewGuid() }, person));
        }
        await using (var db = Ehs.Db())
        {
            Employee Staff(DateTime from, DateTime? to, Gender gender) => new() { Id = Guid.NewGuid(), FirstName = "Kpi", LastName = "Staff", DateEmployed = from, ExitDate = to, Gender = gender, Status = to is null ? EmployeeStatus.Active : EmployeeStatus.Inactive };
            db.AddRange(Staff(Month.AddYears(-1), null, Gender.Female), Staff(Month.AddYears(-1), Month.AddDays(10), Gender.Male), Staff(Month.AddDays(3), null, Gender.Male));
            await db.SaveChangesAsync();
        }
        var bare = await Global(await Ehs.Person(PermissionKeys.CanViewGlobalKpiReport));
        Assert.All(bare.Groups.Where(group => group.Name is "Finance" or "Health and safety"), group => { Assert.Empty(group.Kpis); Assert.Contains("permission", group.Missing); });
        Assert.Equal(["Finance", "Health and safety", "Quality", "Production", "Supply and delivery", "People"], bare.Groups.Select(group => group.Name));
        Assert.DoesNotContain(bare.Gaps, item => item.Standard.StartsWith("GRI"));
        var kpis = ByCode(bare);
        Assert.Null(kpis["LotAcceptance"].Value); Assert.NotNull(kpis["LotAcceptance"].Missing);
        Assert.True(kpis["Turnover"].Value > 0); Assert.True(kpis["Headcount"].Value >= 2); Assert.True(kpis["WomenShare"].Value is > 0 and < 100);

        var full = await Global(await Ehs.Person(PermissionKeys.CanViewGlobalKpiReport, PermissionKeys.CanViewEhsKpiReport, PermissionKeys.CanViewFinancialKpiReport));
        Assert.Equal(7, full.Groups.Single(group => group.Name == "Health and safety").Kpis.Count);
        // The key alone does not open a company: only its members see its figures.
        var finance = full.Groups.Single(group => group.Name == "Finance");
        Assert.Empty(finance.Kpis); Assert.NotNull(finance.Missing);
    }
}

public class EhsKpiTests : EhsKpiRules
{
    public EhsKpiTests() => Ehs = new EhsFixture();

    [Fact] public Task Injuries() => Injury_rates_count_only_what_the_standards_count();
    [Fact] public Task Base() => The_rate_base_is_a_rule_of_the_company();
    [Fact] public Task Sites() => An_incident_at_several_sites_counts_once_at_its_main_site();
    [Fact] public Task Missing_hours() => Hours_are_recorded_corrected_and_checked();
    [Fact] public Task Outcomes() => The_outcome_of_an_injury_is_kept_private_and_must_make_sense();
    [Fact] public Task Prevention() => Prevention_and_compliance_are_counted();
    [Fact] public Task Global() => The_global_report_needs_the_other_keys_for_finance_and_safety();
}

public class EhsKpiPostgresTests : EhsKpiRules, IClassFixture<EhsDatabase>
{
    public EhsKpiPostgresTests(EhsDatabase database) => Ehs = database.Options is null ? null : new EhsFixture(database.Options);

    [EhsPostgresFact] public Task Injuries() => Injury_rates_count_only_what_the_standards_count();
    [EhsPostgresFact] public Task Base() => The_rate_base_is_a_rule_of_the_company();
    [EhsPostgresFact] public Task Sites() => An_incident_at_several_sites_counts_once_at_its_main_site();
    [EhsPostgresFact] public Task Missing_hours() => Hours_are_recorded_corrected_and_checked();
    [EhsPostgresFact] public Task Outcomes() => The_outcome_of_an_injury_is_kept_private_and_must_make_sense();
    [EhsPostgresFact] public Task Prevention() => Prevention_and_compliance_are_counted();
    [EhsPostgresFact] public Task Global() => The_global_report_needs_the_other_keys_for_finance_and_safety();
}

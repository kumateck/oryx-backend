using APP.Services.Ehs;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Reports.Kpis;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static DOMAIN.Entities.Reports.Kpis.KpiBetter;
using static DOMAIN.Entities.Reports.Kpis.KpiUnit;

namespace APP.Services.Kpis;

/// <summary>
/// Injury rates, prevention and compliance, as totals without names. Injuries count when the incident is work related and the
/// person is an employee or a contractor under the company's control. See docs/kpi-reports.md for every definition.
/// </summary>
public sealed class EhsKpis(ApplicationDbContext db)
{
    internal const string Hours = "HoursWorked", Fatalities = "Fatalities", LostTime = "LostTimeInjuries", Recordable = "RecordableInjuries", FirstAid = "FirstAidInjuries", LostDays = "LostDays",
        RecordableRate = "RecordableRate", LostTimeRate = "LostTimeRate", DaysAwayRate = "DaysAwayRestrictedRate", Severity = "SeverityRate", FatalityRate = "FatalityRate", DaysSince = "DaysSinceLostTime",
        Incidents = "Incidents", Observations = "Observations", ObservationRate = "ObservationRate", ClosingDays = "DaysToClose", Inspections = "InspectionsOnTime", Audits = "AuditsOnTime",
        ActionsOnTime = "ActionsOnTime", ActionsLate = "ActionsOverdue", Regulations = "RegulationsMet", Licences = "LicencesValid", Certificates = "CertificatesValid";

    private const string Injuries = "Injuries", Prevention = "Prevention and follow-up", Compliance = "Compliance";
    private const string Gri = "GRI 403-9", Osha = "OSHA 29 CFR 1904", Ilo = "ILO, statistics of occupational injuries", Iso = "ISO 45001, 9.1", IsoCompliance = "ISO 45001 and ISO 14001, 9.1.2";

    private static KpiDefinition[] Definitions(int per)
    {
        var hours = per == 200_000 ? "200,000" : "1,000,000";
        KpiDefinition Rate(string code, string name, string top, string standard, string group = Injuries, KpiBetter better = Lower) =>
            new(code, group, $"{name}, per {hours} hours", KpiUnit.Rate, better, top, "Hours worked", $"{top} × {hours} ÷ hours worked", standard);
        return
        [
            new(Hours, Injuries, "Hours worked", KpiUnit.Hours, Neither, null, null, "Hours of employees and contractors", Gri),
            new(Fatalities, Injuries, "Fatalities", Count, Lower, null, null, "People who died from a work-related injury", Gri),
            new(LostTime, Injuries, "Lost-time injuries", Count, Lower, null, null, "Deaths and injuries with at least one day away from work", Ilo),
            new(Recordable, Injuries, "Recordable injuries", Count, Lower, null, null, "Deaths, lost time, restricted work and medical treatment beyond first aid", $"{Gri}; {Osha}"),
            new(FirstAid, Injuries, "First-aid injuries", Count, Neither, null, null, "Injuries that needed first aid only. They are not recordable", Osha),
            new(LostDays, Injuries, "Days lost", Count, Lower, null, null, "Calendar days away from work, for the injuries of this period", Ilo),
            Rate(RecordableRate, "Recordable injury rate (TRIR)", "Recordable injuries", $"{Gri}; {Osha}"),
            Rate(LostTimeRate, "Lost-time injury frequency rate (LTIFR)", "Lost-time injuries", Ilo),
            Rate(DaysAwayRate, "Days away or restricted rate (DART)", "Injuries with days away or restricted work", Osha),
            Rate(Severity, "Severity rate", "Days lost", Ilo),
            Rate(FatalityRate, "Fatality rate", "Fatalities", Gri),
            new(DaysSince, Injuries, "Days since the last lost-time injury", Days, Higher, null, null, "Days from the last lost-time injury to the last day of the period", "Common practice"),
            new(Incidents, Prevention, "Incidents reported", Count, Neither, null, null, "Incidents that happened in the period", Iso),
            new(Observations, Prevention, "Observations reported", Count, Higher, null, null, "Observations made in the period", Iso),
            Rate(ObservationRate, "Observation rate", "Observations", "Leading indicator, common practice", Prevention, Higher),
            new(ClosingDays, Prevention, "Days to close an incident", Days, Lower, null, null, "Median days from report to closing, for incidents closed in the period", Iso),
            new(ActionsOnTime, Prevention, "Actions done on time", Percent, Higher, "Done by the due date", "Actions that were due", "Actions done by their due date ÷ actions due in the period", Iso),
            new(ActionsLate, Prevention, "Actions overdue", Count, Lower, null, null, "Actions past their due date and not done on the last day", Iso),
            new(Inspections, Prevention, "Inspections on time", Percent, Higher, "Submitted by the due date", "Inspections that were due", "Inspections submitted by their due date ÷ inspections due in the period", Iso),
            new(Audits, Prevention, "EHS audits on time", Percent, Higher, "Submitted by the last planned day", "Audits that were due", "Audits submitted by their last planned day ÷ audits due in the period", "ISO 45001, 9.2"),
            new(Regulations, Compliance, "Regulations met", Percent, Higher, "Met at the last check", "Regulations checked", "Regulations fully met at their last check ÷ regulations checked", IsoCompliance),
            new(Licences, Compliance, "Licences valid", Percent, Higher, "Valid on the last day", "Licences needed", "Licences valid ÷ licences needed, on the last day", IsoCompliance),
            new(Certificates, Compliance, "Safety certificates valid", Percent, Higher, "Valid on the last day", "Certificates held by current staff", "Valid certificates ÷ certificates held, on the last day", "ISO 45001, 7.2"),
        ];
    }

    internal Task<List<KpiChoiceDto>> Sites() => db.Sites.AsNoTracking().OrderBy(item => item.Name).Select(item => new KpiChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync();

    public async Task<Result<KpiReportDto>> Get(EhsKpiQuery query)
    {
        var read = KpiPeriod.Read(query);
        if (read.IsFailure) return read.Error;
        var scope = query.SiteId is { } site ? await db.Sites.Where(item => item.Id == site).Select(item => item.Name).FirstOrDefaultAsync() : "All sites";
        if (scope is null) return Error.NotFound("Kpi.Site", "This site was not found.");
        var (period, before) = read.Value;
        var per = (await EhsSetup.Rules(db)).InjuryRateHours;
        var report = KpiSheet.Report(period, before, scope);
        var now = await Figures(period, query.SiteId, per, report.Warnings);
        report.Groups = KpiSheet.Groups(Definitions(per), now, await Figures(before, query.SiteId, per, null));
        report.Gaps =
        [
            new() { Name = "Work-related illness", Standard = "GRI 403-10", Needs = "A record of illnesses, apart from injuries." },
            new() { Name = "Injuries with lasting effects", Standard = Gri, Needs = "Whether somebody fully recovered within six months." },
            new() { Name = "Energy, water, emissions and waste", Standard = "GRI 302, 303, 305 and 306; ISO 14001", Needs = "Meter readings, fuel used and waste taken away, by site and month." },
            new() { Name = "Permits to work", Standard = "ISO 45001, 8.1", Needs = "Permits for hot work, heights and confined spaces." },
        ];
        return report;
    }

    /// <param name="warnings">Filled for the period itself only, not for the one it is compared with.</param>
    private async Task<Dictionary<string, KpiFigure>> Figures(KpiPeriod period, Guid? site, int per, List<string> warnings)
    {
        var (start, end, asOf) = (period.Start, period.End, period.AsOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var reports = db.EhsReports.AsNoTracking().Where(item => item.Status != EhsReportStatus.Cancelled && (site == null || item.SiteId == site));
        var hurt = (await db.EhsPeople.AsNoTracking().Where(item => item.Role == EhsPersonRole.Involved && (item.EmployeeId != null || item.Contractor) && item.Report.Kind == EhsReportKind.Incident
                && item.Report.Status != EhsReportStatus.Cancelled && item.Report.WorkRelated != EhsWorkRelated.No && (site == null || item.Report.SiteId == site) && item.Report.HappenedAt >= start && item.Report.HappenedAt < end)
            .Select(item => new { item.Report.WorkRelated, item.Report.SiteId, Site = item.Report.Site.Name, item.Fatal, item.Outcome, item.DaysAway, Contractor = item.EmployeeId == null, Injured = item.Fatal || item.Outcome != EhsInjuryOutcome.NotClassified || item.Injuries.Any() })
            .ToListAsync()).Where(item => item.Injured).ToList();
        var counted = hurt.Where(item => item.WorkRelated == EhsWorkRelated.Yes).ToList();
        var fatal = counted.Count(item => item.Fatal);
        int Living(params EhsInjuryOutcome[] outcomes) => counted.Count(item => !item.Fatal && outcomes.Contains(item.Outcome));
        var lost = fatal + Living(EhsInjuryOutcome.LostTime);
        var restricted = lost + Living(EhsInjuryOutcome.RestrictedWork);
        var recordable = restricted + Living(EhsInjuryOutcome.MedicalTreatment);
        var days = counted.Where(item => !item.Fatal).Sum(item => item.DaysAway);

        var (hours, noHours, contractorHours) = await Worked(period, site, counted.Select(item => (item.SiteId, item.Site)).Distinct());
        KpiFigure Rate(decimal top) => noHours is null ? KpiFigure.Ratio(top, hours, per, missing: "No hours worked are recorded.") : new(null, top, Missing: noHours);
        var observations = await reports.CountAsync(item => item.Kind == EhsReportKind.Observation && item.HappenedAt >= start && item.HappenedAt < end);

        if (warnings is not null)
        {
            var (undecided, unclassified) = (hurt.Count(item => item.WorkRelated == EhsWorkRelated.NotYetKnown), counted.Count(item => !item.Fatal && item.Outcome == EhsInjuryOutcome.NotClassified));
            var unnamed = await reports.CountAsync(item => item.Kind == EhsReportKind.Incident && item.SomebodyHurt && item.WorkRelated != EhsWorkRelated.No && item.HappenedAt >= start && item.HappenedAt < end
                && !item.People.Any(person => person.Role == EhsPersonRole.Involved && (person.Fatal || person.Outcome != EhsInjuryOutcome.NotClassified || person.Injuries.Any())));
            if (unnamed > 0) warnings.Add($"{unnamed} {(unnamed == 1 ? "incident says" : "incidents say")} that somebody was hurt, but no injury is recorded for anybody, so {(unnamed == 1 ? "it is" : "they are")} not in the injury figures.");
            if (undecided > 0) warnings.Add($"{undecided} injured {People(undecided)} not counted, because nobody decided yet whether the incident was work related.");
            if (unclassified > 0) warnings.Add($"{unclassified} injured {People(unclassified)} not in the rates, because the outcome is missing (first aid, medical treatment, restricted work or lost time).");
            if (!contractorHours && counted.Any(item => item.Contractor)) warnings.Add("Contractors were hurt, but no contractor hours are recorded, so the rates are too high.");
            if (site is not null) warnings.Add("Safety certificates are not kept by site, so that figure covers the whole company.");
        }

        var last = await db.EhsPeople.AsNoTracking().Where(item => item.Role == EhsPersonRole.Involved && (item.EmployeeId != null || item.Contractor) && (item.Fatal || item.Outcome == EhsInjuryOutcome.LostTime)
                && item.Report.Kind == EhsReportKind.Incident && item.Report.Status != EhsReportStatus.Cancelled && item.Report.WorkRelated == EhsWorkRelated.Yes && (site == null || item.Report.SiteId == site) && item.Report.HappenedAt < end)
            .MaxAsync(item => (DateTime?)item.Report.HappenedAt);
        var closing = await reports.Where(item => item.Kind == EhsReportKind.Incident && item.Status == EhsReportStatus.Closed && item.ClosedAt >= start && item.ClosedAt < end)
            .Select(item => new { item.CreatedAt, item.ClosedAt }).ToListAsync();
        var actions = await db.EhsActions.AsNoTracking().Where(item => item.Status != EhsActionStatus.Cancelled && item.DueDate < end && item.DueDate < asOf
                && (site == null || item.Report.SiteId == site || item.Inspection.Sites.Any(link => link.SiteId == site) || item.Regulation.Sites.Any(link => link.SiteId == site) || item.Licence.Sites.Any(link => link.SiteId == site))
                && (item.DueDate >= start || item.DoneAt == null && item.ClosedAt == null || item.DoneAt >= end || item.ClosedAt >= end))
            .Select(item => new { item.DueDate, Done = item.DoneAt ?? item.ClosedAt }).ToListAsync();
        var due = actions.Where(item => item.DueDate >= start).ToList();
        var closed = KpiFigure.Median(closing.Select(item => (decimal)(item.ClosedAt.Value - item.CreatedAt).TotalDays));

        return new()
        {
            [Hours] = noHours is null && hours > 0 ? KpiFigure.Of(hours) : KpiFigure.None(noHours ?? "No hours worked are recorded.", hours > 0 ? $"{hours:N0} hours are recorded so far." : null),
            [Fatalities] = KpiFigure.Of(fatal), [LostTime] = KpiFigure.Of(lost), [Recordable] = KpiFigure.Of(recordable), [FirstAid] = KpiFigure.Of(Living(EhsInjuryOutcome.FirstAid)), [LostDays] = KpiFigure.Of(days),
            [RecordableRate] = Rate(recordable), [LostTimeRate] = Rate(lost), [DaysAwayRate] = Rate(restricted - fatal), [Severity] = Rate(days), [FatalityRate] = Rate(fatal),
            [DaysSince] = last is { } day ? KpiFigure.Of((asOf - day.Date).Days) : KpiFigure.None("No lost-time injury is recorded."),
            [Incidents] = KpiFigure.Of(await reports.CountAsync(item => item.Kind == EhsReportKind.Incident && item.HappenedAt >= start && item.HappenedAt < end)),
            [Observations] = KpiFigure.Of(observations), [ObservationRate] = Rate(observations),
            [ClosingDays] = closed is { } median ? KpiFigure.Of(Math.Round(median, 1), $"{closing.Count} incidents were closed.") : KpiFigure.None("No incident was closed in this period."),
            [ActionsOnTime] = KpiFigure.Share(due.Count(item => item.Done is { } done && done.Date <= item.DueDate.Date), due.Count, missing: "No action was due in this period."),
            [ActionsLate] = KpiFigure.Of(actions.Count(item => item.Done is null || item.Done >= end)),
            [Inspections] = await OnTime(EhsInspectionKind.Inspection, period, asOf, site, "No inspection was due in this period."),
            [Audits] = await OnTime(EhsInspectionKind.Audit, period, asOf, site, "No audit was due in this period."),
            [Regulations] = await Met(end, asOf, site), [Licences] = await Valid(end, asOf, site), [Certificates] = await Certified(end, asOf),
        };
    }

    private static string People(int count) => count == 1 ? "person is" : "people are";

    /// <summary>
    /// The hours of the period. A month without them would make every rate too high, so then there is no rate: every site that has
    /// employee hours, or an injury that counts, in the period needs them in each month that has begun.
    /// </summary>
    private async Task<(decimal Hours, string Missing, bool Contractors)> Worked(KpiPeriod period, Guid? site, IEnumerable<(Guid Id, string Name)> hurtAt)
    {
        var rows = await db.EhsHours.AsNoTracking().Where(item => item.Month >= period.Start && item.Month < period.End && (site == null || item.SiteId == site))
            .Select(item => new { item.Month, item.SiteId, Site = item.Site.Name, item.Workers, item.Hours }).ToListAsync();
        var employees = rows.Where(item => item.Workers == EhsWorkers.Employees).ToList();
        var total = rows.Sum(item => item.Hours);
        var contractors = rows.Any(item => item.Workers == EhsWorkers.Contractors && item.Hours > 0);
        if (employees.Count == 0) return (total, "The hours worked are not recorded for this period.", contractors);
        var months = new List<DateTime>();
        for (var month = period.Start; month < period.End && month <= DateTime.UtcNow; month = month.AddMonths(1)) months.Add(month);
        var recorded = employees.Select(item => (item.SiteId, item.Month)).ToHashSet();
        var gaps = employees.Select(item => (Id: item.SiteId, Name: item.Site)).Union(hurtAt).SelectMany(place => months.Where(month => !recorded.Contains((place.Id, month))).Select(month => (Month: month, Site: place.Name)))
            .OrderBy(item => item.Month).ThenBy(item => item.Site).ToList();
        if (gaps.Count == 0) return (total, null, contractors);
        var named = string.Join(", ", gaps.Take(3).Select(item => FormattableString.Invariant($"{item.Month:MMM yyyy} ({item.Site})")));
        return (total, $"Hours worked are missing for {named}{(gaps.Count > 3 ? $" and {gaps.Count - 3} more" : null)}.", contractors);
    }

    private async Task<KpiFigure> OnTime(EhsInspectionKind kind, KpiPeriod period, DateTime asOf, Guid? site, string missing)
    {
        var (start, end) = (period.Start, period.End);
        // One that is due today or later is not late yet, so it counts only once it is submitted.
        var due = await db.EhsInspections.AsNoTracking().Where(item => item.Kind == kind && item.Status != EhsInspectionStatus.Cancelled && item.DueDate >= start && item.DueDate < end
            && (item.DueDate < asOf || item.SubmittedAt != null) && (site == null || item.Sites.Any(link => link.SiteId == site))).Select(item => new { item.DueDate, item.SubmittedAt }).ToListAsync();
        return KpiFigure.Share(due.Count(item => item.SubmittedAt is { } submitted && submitted.Date <= item.DueDate.Date), due.Count, missing: missing);
    }

    private async Task<KpiFigure> Met(DateTime end, DateTime asOf, Guid? site)
    {
        var inForce = await db.EhsRegulations.AsNoTracking().Where(item => item.CreatedAt < end && (item.EndedAt == null || item.EndedAt >= end) && (site == null || !item.Sites.Any() || item.Sites.Any(link => link.SiteId == site)))
            .Select(item => item.Assessments.Where(check => check.Day < end).OrderByDescending(check => check.Day).ThenByDescending(check => check.CreatedAt)
                .Select(check => new { check.Result, check.NextCheck }).FirstOrDefault()).ToListAsync();
        var read = inForce.Where(item => item is not null).ToList();
        var (never, late) = (inForce.Count - read.Count, read.Count(item => item.NextCheck < asOf));
        var note = string.Join(" ", new[] { never > 0 ? $"{never} never checked." : null, late > 0 ? $"{late} past the next check." : null }.Where(item => item is not null));
        return KpiFigure.Share(read.Count(item => item.Result == EhsAssessmentResult.Met), read.Count, note == "" ? null : note, "No regulation was checked yet.");
    }

    private async Task<KpiFigure> Valid(DateTime end, DateTime asOf, Guid? site)
    {
        var licences = await db.EhsLicences.AsNoTracking().Include(item => item.Terms).Where(item => item.CreatedAt < end && (item.EndedAt == null || item.EndedAt >= end) && (site == null || !item.Sites.Any() || item.Sites.Any(link => link.SiteId == site))).ToListAsync();
        return KpiFigure.Share(licences.Count(item => item.Terms.Any(term => EhsTerms.Counts(term, asOf))), licences.Count, missing: "No licence is recorded.");
    }

    private async Task<KpiFigure> Certified(DateTime end, DateTime asOf)
    {
        // The newest certificate of a person for a skill replaces the ones before it.
        var held = await db.TrainingRecords.AsNoTracking().Where(item => item.Skill.IsSafetyCertificate && item.WithdrawnAt == null && item.CompletedOn < end
                && item.Employee.Status != EmployeeStatus.Inactive && (item.Employee.ExitDate == null || item.Employee.ExitDate >= end))
            .Select(item => new { item.EmployeeId, item.SkillId, item.CompletedOn, item.ExpiresOn }).ToListAsync();
        var newest = held.GroupBy(item => (item.EmployeeId, item.SkillId)).Select(group => group.MaxBy(item => item.CompletedOn)).ToList();
        return KpiFigure.Share(newest.Count(item => item.ExpiresOn is null || item.ExpiresOn >= asOf), newest.Count, missing: "No safety certificate is recorded.");
    }
}

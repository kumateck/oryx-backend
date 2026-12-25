using DOMAIN.Entities.Ehs;

namespace APP.Services.Ehs;

/// <summary>What the terms of a licence say on a day. Pages, warnings and the status of a regulation all ask here, so they never disagree.</summary>
internal static class EhsTerms
{
    /// <param name="Shown">The term that counts today, or else the last one that did, or the first one to come.</param>
    /// <param name="EndsOn">The last day it counts without a gap, or the day it ran out. Nothing when it does not run out or did not start.</param>
    internal sealed record Reading(EhsLicenceStatus Status, EhsLicenceTerm Shown, DateTime? EndsOn);

    internal static IEnumerable<EhsLicenceTerm> Standing(IEnumerable<EhsLicenceTerm> terms) => terms.Where(item => item.WithdrawnAt is null).OrderBy(item => item.FirstDay);

    internal static bool Counts(EhsLicenceTerm term, DateTime day) => term.WithdrawnAt is null && term.FirstDay <= day && (term.LastDay is null || term.LastDay >= day);

    internal static Reading Read(IEnumerable<EhsLicenceTerm> all, DateTime today, int warnDays)
    {
        var terms = Standing(all).ToList();
        if (terms.Count == 0) return new(EhsLicenceStatus.None, null, null);
        var current = terms.FindIndex(item => Counts(item, today));
        if (current < 0)
        {
            // Between two terms it does not count either, whatever is still to come.
            var over = terms.LastOrDefault(item => item.LastDay < today);
            return over is null ? new(EhsLicenceStatus.NotValidYet, terms[0], null) : new(EhsLicenceStatus.Expired, over, over.LastDay);
        }
        // A later term counts only when it continues this one: after a gap the company was still without a licence.
        var last = terms[current].LastDay;
        foreach (var next in terms.Skip(current + 1))
        {
            if (last is null || next.FirstDay > last.Value.AddDays(1)) break;
            last = next.LastDay;
        }
        return new(last is not null && last <= today.AddDays(warnDays) ? EhsLicenceStatus.EndsSoon : EhsLicenceStatus.Valid, terms[current], last);
    }
}

using System.Data;
using System.Globalization;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What a company decides about the daily comparison.</summary>
public sealed class FinanceDailySettings : IFinanceSettingSource
{
    public static readonly FinanceSetting
        Hour = new("daily.check-hour", "Daily work", "When daily records are compared", "The hour of the day, in UTC, from which ORYX compares daily records with the books.", FinanceSettingKind.Number, "2", Lowest: 0, Highest: 23, Unit: "o'clock"),
        Wait = new("daily.wait-hours", "Daily work", "When waiting is reported", "How long a record may wait before the comparison lists it.", FinanceSettingKind.Number, "1", Lowest: 0, Highest: 720, Unit: "hours"),
        OpenBatch = new("daily.open-batch-days", "Daily work", "When an unfinished batch is reported", "How long a batch may wait for the rest of its output before the comparison lists it.", FinanceSettingKind.Number, "14", Lowest: 1, Highest: 365, Unit: "days");

    public IEnumerable<FinanceSetting> All() => [Hour, Wait, OpenBatch];

    internal static async Task<int> Number(ApplicationDbContext db, Guid companyId, FinanceSetting setting) =>
        int.Parse(await FinanceSettings.Value(db, companyId, setting.Key, setting.Default), CultureInfo.InvariantCulture);
}

/// <summary>
/// Compares daily records with the facts kept for them. A record written around the ordinary save, such as by a repair in the
/// database, has no fact; this finds it. It only reads daily work, and a person brings in what is missing.
/// </summary>
public sealed class FinanceDailyChecks(ApplicationDbContext db)
{
    /// <summary>The most findings one kind of problem lists.</summary>
    internal const int Most = 500;

    // ---- Running it ----

    public async Task<Result<Guid>> Run(Guid companyId, Guid actor)
    {
        // The right is asked for under the lock like every change; the comparison itself reads one moment without holding it.
        var allowed = await FinanceLedgerWork.Write<bool>(db, PermissionKeys.CanRunFinanceDailyCheck, actor, companyId, async () =>
            await FinanceDailyWork.Connected(db, companyId) ? true : Error.Conflict("FinanceLedger.DailyOff", "No area of daily work is connected."));
        return allowed.IsFailure ? allowed.Error : await Compare(companyId, actor, DateTime.UtcNow);
    }

    /// <summary>The nightly run, once a day for each connected company. False when none is due.</summary>
    public async Task<bool> RunNext(DateTime now)
    {
        var day = DateOnly.FromDateTime(now);
        var due = await db.FinanceDailyLinks.AsNoTracking().Where(link => link.SwitchedOffAt == null && link.FromDate <= day && !db.FinanceDailyChecks.Any(check => check.CompanyId == link.CompanyId && check.Day == day && check.RanById == null))
            .Select(link => link.CompanyId).Distinct().OrderBy(id => id).ToListAsync();
        foreach (var company in due)
        {
            if (now.Hour < await FinanceDailySettings.Number(db, company, FinanceDailySettings.Hour)) continue;
            try { await Compare(company, null, now); }
            // Another server was first tonight.
            catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { db.ChangeTracker.Clear(); }
            return true;
        }
        return false;
    }

    private async Task<Guid> Compare(Guid companyId, Guid? actor, DateTime now)
    {
        // One moment for records and facts, which are saved together, so work saved meanwhile is never half seen.
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var check = new FinanceDailyCheck { Id = Guid.NewGuid(), CompanyId = companyId, Day = DateOnly.FromDateTime(now), RanAt = now, RanById = actor };
        var links = await db.FinanceDailyLinks.AsNoTracking().Where(item => item.CompanyId == companyId && item.SwitchedOffAt == null).ToListAsync();
        foreach (var link in links)
            foreach (var kind in Kinds(link.Area))
            {
                var (compared, missing) = await Look(kind, companyId, Since(link), null);
                check.Compared += compared;
                Add(check, missing.Select(item => new FinanceDailyFinding
                {
                    Problem = item.Known ? FinanceDailyProblem.QuantityDiffers : FinanceDailyProblem.Missing, Area = item.Fact.Area, Kind = kind, SourceId = item.Fact.SourceId, Reference = item.Fact.Reference,
                    Date = DateOnly.FromDateTime(item.At), Explanation = item.Known ? $"The books know {-item.Fact.Says.Quantity:+#,##0.######;-#,##0.######} compared with the record." : "The books never heard of this record.",
                }));
            }
        await Waiting(check, now);
        await LeftOpen(check, now);
        db.FinanceDailyChecks.Add(check);
        await db.SaveChangesAsync();
        if (moment is not null) await moment.CommitAsync();
        db.ChangeTracker.Clear();
        return check.Id;
    }

    private static void Add(FinanceDailyCheck check, IEnumerable<FinanceDailyFinding> found)
    {
        var list = found.Take(Most + 1).ToList();
        check.More |= list.Count > Most;
        check.Findings.AddRange(list.Take(Most));
    }

    /// <summary>Work from before the connection belongs to the opening balances.</summary>
    private static DateTime Since(FinanceDailyLink link)
    {
        var from = link.FromDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return from > link.SwitchedOnAt ? from : link.SwitchedOnAt;
    }

    /// <summary>Kept but not read, not posted, or left to a person.</summary>
    private async Task Waiting(FinanceDailyCheck check, DateTime now)
    {
        var before = now.AddHours(-await FinanceDailySettings.Number(db, check.CompanyId, FinanceDailySettings.Wait));
        var facts = db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == check.CompanyId);
        foreach (var (status, problem) in new[] { (FinanceDailyStatus.Waiting, FinanceDailyProblem.NotRead), (FinanceDailyStatus.NeedsPerson, FinanceDailyProblem.NeedsPerson) })
            Add(check, (await facts.Where(item => item.Status == status && (status == FinanceDailyStatus.NeedsPerson || item.CreatedAt <= before)).OrderBy(item => item.CreatedAt).Take(Most + 1).ToListAsync())
                .Select(item => new FinanceDailyFinding { Problem = problem, Area = item.Area, Kind = item.Kind, SourceId = item.SourceId, Reference = item.Reference, Date = item.Date, Explanation = item.Reason ?? "ORYX has not read it yet." }));
        var waiting = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == check.CompanyId && item.Status == FinanceEventStatus.Waiting && item.CreatedAt <= before).OrderBy(item => item.CreatedAt)
            .Select(item => new { item.Id, item.SourceKey, item.Reference, item.Description, item.Date, item.WaitReason }).ToListAsync();
        // Only what came from daily work; the page of waiting facts shows the others.
        var sent = waiting.Count == 0 ? [] : (await facts.Where(item => item.Status == FinanceDailyStatus.Sent || item.Status == FinanceDailyStatus.Settled).Select(item => new { item.Area, item.Kind, item.Facts }).ToListAsync())
            .SelectMany(item => item.Facts.Select(key => (Key: key, item.Area, item.Kind))).GroupBy(item => item.Key).ToDictionary(group => group.Key, group => group.First());
        Add(check, waiting.Where(item => sent.ContainsKey(item.SourceKey)).Select(item => new FinanceDailyFinding
        {
            Problem = FinanceDailyProblem.NotPosted, Area = sent[item.SourceKey].Area, Kind = sent[item.SourceKey].Kind, SourceId = item.Id, Reference = item.Reference ?? item.Description, Date = item.Date, Explanation = item.WaitReason ?? "It is not posted yet.",
        }));
    }

    /// <summary>Batches that should give more, but gave nothing for a while. Their cost stays in work in progress.</summary>
    private async Task LeftOpen(FinanceDailyCheck check, DateTime now)
    {
        var before = DateOnly.FromDateTime(now).AddDays(-await FinanceDailySettings.Number(db, check.CompanyId, FinanceDailySettings.OpenBatch));
        var start = FinanceDailyKeys.ProductionBatch(Guid.Empty).Split(':')[0] + ":";
        var outputs = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == check.CompanyId && item.Type == FinanceEventType.BatchCompleted && item.Status == FinanceEventStatus.Posted).Select(item => new { item.Date, item.Stock }).ToListAsync();
        Add(check, outputs.Where(item => item.Stock?.Batch?.Key.StartsWith(start, StringComparison.Ordinal) == true).GroupBy(item => item.Stock.Batch.Key).Where(group => group.All(item => item.Stock.MoreToCome) && group.Max(item => item.Date) < before)
            .OrderBy(group => group.Max(item => item.Date)).Select(group => new FinanceDailyFinding
            {
                Problem = FinanceDailyProblem.BatchLeftOpen, Area = FinanceDailyArea.FinishedGoods, SourceId = Guid.Parse(group.Key[start.Length..]), Reference = group.First().Stock.Batch.Number, Date = group.Max(item => item.Date),
                Explanation = "More of this batch was expected, but nothing came since. Its remaining cost is still in work in progress.",
            }));
    }

    // ---- What was found ----

    public async Task<Result<FinanceDailyCheckDto>> Latest(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var check = await db.FinanceDailyChecks.AsNoTracking().Include(item => item.RanBy).Where(item => item.CompanyId == companyId).OrderByDescending(item => item.RanAt).FirstOrDefaultAsync();
        return check is null ? new FinanceDailyCheckDto() : new FinanceDailyCheckDto
        {
            Id = check.Id, RanAt = check.RanAt, RanBy = check.RanBy is null ? null : $"{check.RanBy.FirstName} {check.RanBy.LastName}", Compared = check.Compared, Findings = check.Findings, More = check.More,
        };
    }

    /// <summary>Keeps the fact of a daily record that has none, as the save would have done.</summary>
    public Task<Result<Guid>> Record(Guid companyId, RecordMissingFinanceFactRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordMissingFinanceFact, actor, companyId, async () =>
        {
            var link = (await db.FinanceDailyLinks.AsNoTracking().Where(item => item.CompanyId == companyId && item.SwitchedOffAt == null).ToListAsync()).FirstOrDefault(item => Kinds(item.Area).Contains(request.Kind));
            if (link is null) return Error.Conflict("FinanceLedger.DailyOff", "This area is not connected.");
            var (_, missing) = await Look(request.Kind, companyId, Since(link), request.SourceId);
            if (missing.FirstOrDefault() is not { Fact: { } fact } found) return Error.Conflict("FinanceLedger.DailyKnown", "The books already know this record, or it is from before the connection.");
            var now = DateTime.UtcNow;
            var day = DateOnly.FromDateTime(found.At);
            // A closed month takes nothing more, so what belonged to it is recorded today.
            var open = await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= day && item.EndDate >= day && item.Status == FinancePeriodStatus.Open);
            (fact.Id, fact.CompanyId, fact.Date, fact.CreatedAt, fact.NextAttemptAt, fact.CreatedById, fact.AddedLate) = (Guid.NewGuid(), companyId, open ? day : DateOnly.FromDateTime(now), now, now, actor, true);
            // The daily record was only read. Nothing of it may be saved with the fact.
            db.ChangeTracker.Clear();
            db.FinanceDailyFacts.Add(fact);
            await db.SaveChangesAsync();
            return fact.Id;
        });

    // ---- The comparison ----

    /// <param name="Known">The books know the record, with another quantity. The fact holds the difference.</param>
    private sealed record Missed(FinanceDailyFact Fact, DateTime At, bool Known = false);

    /// <summary>
    /// The kinds that change the books. An issued or voided invoice changes nothing, and a changed supplier invoice is seen
    /// when it is saved.
    /// </summary>
    private static FinanceDailyKind[] Kinds(FinanceDailyArea area) => area switch
    {
        FinanceDailyArea.Materials => [FinanceDailyKind.MaterialReceived, FinanceDailyKind.MaterialDecided, FinanceDailyKind.MaterialCounted],
        FinanceDailyArea.SupplierInvoices => [FinanceDailyKind.SupplierInvoiced],
        FinanceDailyArea.LandedCosts => [FinanceDailyKind.LandedCostPosted, FinanceDailyKind.LandedCostToppedUp, FinanceDailyKind.LandedCostCancelled],
        FinanceDailyArea.Production => [FinanceDailyKind.MaterialUsed],
        FinanceDailyArea.FinishedGoods => [FinanceDailyKind.GoodsMoved, FinanceDailyKind.GoodsDestroyed],
        FinanceDailyArea.Sales => [FinanceDailyKind.Delivered, FinanceDailyKind.WaybillDelivered, FinanceDailyKind.DeliveryShort, FinanceDailyKind.CreditNoteApproved, FinanceDailyKind.CreditNoteCancelled],
        _ => [FinanceDailyKind.PaymentApproved],
    };

    /// <summary>The records of one kind since the connection that have no fact, or one that says something else.</summary>
    /// <param name="only">One record, or empty for all.</param>
    private async Task<(int Compared, List<Missed> Missing)> Look(FinanceDailyKind kind, Guid company, DateTime since, Guid? only)
    {
        var kept = db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == company && item.Kind == kind);

        async Task<(int, List<Missed>)> Rows<T>(IQueryable<T> all, IQueryable<T> missing, Func<T, FinanceDailyFact> fact, Func<T, DateTime> at) where T : class =>
            (only is null ? await all.CountAsync() : 1, (await missing.Take(Most + 1).ToListAsync()).Select(item => new Missed(fact(item), at(item))).Where(item => item.Fact is not null).ToList());

        switch (kind)
        {
            case FinanceDailyKind.MaterialReceived:
                var batches = db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Include(item => item.Grn).Where(item => item.DeletedAt == null && item.GrnId != null && item.Grn.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(batches, batches.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.Grn.CreatedAt), FinanceDailyRecords.Received, item => item.Grn.CreatedAt);
            case FinanceDailyKind.MaterialDecided or FinanceDailyKind.MaterialCounted: return await Materials(kind, company, only);
            case FinanceDailyKind.MaterialUsed:
                var used = db.MaterialBatchEvents.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.Type == EventType.Consumed && item.Quantity != 0 && item.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(used, used.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.Used, item => item.CreatedAt);
            case FinanceDailyKind.SupplierInvoiced:
                var bills = db.ShipmentInvoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.Kind == ShipmentInvoiceKind.Standard && item.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(bills, bills.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.Invoiced, item => item.CreatedAt);
            case FinanceDailyKind.LandedCostPosted:
                var costs = db.LandedCosts.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(costs, costs.Where(item => item.CancelledAt == null && !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.Costed, item => item.CreatedAt);
            case FinanceDailyKind.LandedCostToppedUp:
                var tops = db.Set<LandedCostTopUp>().AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(tops, tops.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.ToppedUp, item => item.CreatedAt);
            case FinanceDailyKind.LandedCostCancelled:
                // Only a cost the books know has to be taken back.
                var gone = db.LandedCosts.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.CancelledAt != null && item.CancelledAt >= since && (only == null || item.Id == only)
                    && db.FinanceDailyFacts.Any(fact => fact.CompanyId == company && fact.Kind == FinanceDailyKind.LandedCostPosted && fact.SourceId == item.Id));
                return await Rows(gone, gone.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CancelledAt), FinanceDailyRecords.CostCancelled, item => item.CancelledAt!.Value);
            case FinanceDailyKind.GoodsMoved:
                var types = FinanceDailyRecords.GoodsMoves;
                var moves = db.Set<InventoryLedger>().AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
                    .Where(item => item.DeletedAt == null && item.FinishedGoodsTransferNoteId != null && item.ChangeAmount != 0 && types.Contains(item.TransactionType) && item.CreatedAt >= since && (only == null || item.Id == only));
                return await Rows(moves, moves.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.Moved, item => item.CreatedAt);
            case FinanceDailyKind.GoodsDestroyed: return await Destroyed(company, since, only);
            case FinanceDailyKind.Delivered or FinanceDailyKind.DeliveryShort: return await Delivered(kind, company, since, only);
            case FinanceDailyKind.WaybillDelivered: return await Waybills(company, since, only);
            case FinanceDailyKind.CreditNoteApproved:
                var notes = db.CreditNotes.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.Status == CreditNoteStatus.Approved && item.ApprovedAt >= since && (only == null || item.Id == only));
                return await Rows(notes, notes.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.ApprovedAt), FinanceDailyRecords.Credited, item => item.ApprovedAt!.Value);
            case FinanceDailyKind.CreditNoteCancelled:
                var taken = db.CreditNotes.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Status == CreditNoteStatus.Cancelled && item.CancelledAt >= since && (only == null || item.Id == only)
                    && db.FinanceDailyFacts.Any(fact => fact.CompanyId == company && fact.Kind == FinanceDailyKind.CreditNoteApproved && fact.SourceId == item.Id));
                return await Rows(taken, taken.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CancelledAt), FinanceDailyRecords.Credited, item => item.CancelledAt!.Value);
            case FinanceDailyKind.PaymentApproved:
                // A payment does not keep the time of its approval; approving is the last change made to it.
                var payments = db.Payments.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.Status == PaymentStatus.Approved && (item.UpdatedAt ?? item.CreatedAt) >= since && (only == null || item.Id == only));
                return await Rows(payments, payments.Where(item => !kept.Any(fact => fact.SourceId == item.Id)).OrderBy(item => item.CreatedAt), FinanceDailyRecords.Paid, item => item.UpdatedAt ?? item.CreatedAt);
            default: return (0, []);
        }
    }

    /// <summary>Batches the books received: is the decision of quality control the same, and the quantity?</summary>
    private async Task<(int, List<Missed>)> Materials(FinanceDailyKind kind, Guid company, Guid? only)
    {
        var facts = await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == company && item.Area == FinanceDailyArea.Materials && (only == null || item.SourceId == only))
            .OrderBy(item => item.CreatedAt).Select(item => new { item.Kind, item.SourceId, item.Says }).ToListAsync();
        var known = facts.GroupBy(item => item.SourceId).Where(group => group.Any(item => item.Kind == FinanceDailyKind.MaterialReceived)).ToDictionary(group => group.Key, group => group.ToList());
        var missing = new List<Missed>();
        foreach (var part in known.Keys.Chunk(1000))
            foreach (var batch in await db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => part.Contains(item.Id)).ToListAsync())
            {
                var at = batch.UpdatedAt ?? batch.CreatedAt;
                if (kind == FinanceDailyKind.MaterialDecided)
                {
                    if (!FinanceDailyRecords.Decided(batch.Status)) continue;
                    var decision = FinanceDailyRecords.Decision(batch);
                    // A batch used up without a decision has nothing left to accept, but its use needs one, so what was used counts too.
                    if (known[batch.Id].All(item => item.Kind != FinanceDailyKind.MaterialDecided) && batch.Status != BatchStatus.Rejected) decision.Says.Quantity = batch.TotalQuantity;
                    if (known[batch.Id].LastOrDefault(item => item.Kind == FinanceDailyKind.MaterialDecided)?.Says.Status != decision.Says.Status) missing.Add(new(decision, at));
                }
                else if (batch.TotalQuantity - known[batch.Id].Where(item => item.Kind is FinanceDailyKind.MaterialReceived or FinanceDailyKind.MaterialCounted).Sum(item => item.Says.Quantity ?? 0) is not 0 and var change)
                    missing.Add(new(FinanceDailyRecords.Counted(batch, change), at, true));
            }
        return (known.Count, missing);
    }

    private async Task<(int, List<Missed>)> Destroyed(Guid company, DateTime since, Guid? only)
    {
        var records = await db.FinishedGoodsExceptions.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.CustomerId == null && item.DestroyedPacks > 0 && item.CreatedAt >= since && (only == null || item.Id == only)).ToListAsync();
        var ids = records.Select(item => item.Id).ToList();
        var known = (await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == company && item.Kind == FinanceDailyKind.GoodsDestroyed && ids.Contains(item.SourceId)).Select(item => new { item.SourceId, item.Says }).ToListAsync())
            .GroupBy(item => item.SourceId).ToDictionary(group => group.Key, group => group.Sum(item => item.Says.Quantity ?? 0));
        return (records.Count, records.Select(item => (Item: item, Packs: item.DestroyedPacks - (item.UnitsPerPack > 0 ? known.GetValueOrDefault(item.Id) / item.UnitsPerPack : 0))).Where(item => item.Packs > 0)
            .Select(item => new Missed(FinanceDailyRecords.Destroyed(item.Item, item.Packs), item.Item.DestroyedAt ?? item.Item.CreatedAt, known.ContainsKey(item.Item.Id))).ToList());
    }

    private async Task<(int, List<Missed>)> Delivered(FinanceDailyKind kind, Guid company, DateTime since, Guid? only)
    {
        // A list delivered by waybill has no delivery lines of its own.
        var lists = (await db.AllocateProductionOrders.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.DeletedAt == null && item.DeliveredAt >= since && (only == null || item.Id == only)
                && !db.FinanceDailyFacts.Any(fact => fact.CompanyId == company && fact.Kind == kind && fact.SourceId == item.Id)).ToListAsync()).Where(item => item.DeliveryLines.Count > 0);
        var missing = lists.Select(item => new Missed(kind == FinanceDailyKind.Delivered ? FinanceDailyRecords.Delivered(item) : FinanceDailyRecords.Short(item), item.DeliveredAt!.Value)).Where(item => item.Fact is not null).ToList();
        if (kind == FinanceDailyKind.DeliveryShort)
        {
            var closed = await db.ShipmentWaybills.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Include(item => item.Lines).ThenInclude(item => item.LoadingRecordLine)
                .Where(item => item.DeletedAt == null && item.PodRecordedAt >= since && (only == null || item.Id == only) && !db.FinanceDailyFacts.Any(fact => fact.CompanyId == company && fact.Kind == kind && fact.SourceId == item.Id)).ToListAsync();
            missing.AddRange(closed.Select(item => new Missed(FinanceDailyRecords.Short(item), item.PodRecordedAt!.Value)).Where(item => item.Fact is not null));
            return (0, missing);
        }
        return (await db.AllocateProductionOrders.IgnoreQueryFilters().CountAsync(item => item.DeletedAt == null && item.DeliveredAt >= since && (only == null || item.Id == only)), missing);
    }

    /// <summary>A proof of delivery can be recorded again, so the last fact must say what the waybill says now.</summary>
    private async Task<(int, List<Missed>)> Waybills(Guid company, DateTime since, Guid? only)
    {
        var bills = await db.ShipmentWaybills.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Include(item => item.Lines).Where(item => item.DeletedAt == null && item.PodRecordedAt >= since && (only == null || item.Id == only)).ToListAsync();
        var ids = bills.Select(item => item.Id).ToList();
        var known = (await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == company && item.Kind == FinanceDailyKind.WaybillDelivered && ids.Contains(item.SourceId)).OrderBy(item => item.CreatedAt).Select(item => new { item.SourceId, item.Says }).ToListAsync())
            .GroupBy(item => item.SourceId).ToDictionary(group => group.Key, group => group.Last().Says.Lines.ToDictionary(line => line.Id, line => line.Quantity));
        return (bills.Count, bills.Select(item => new Missed(FinanceDailyRecords.Delivered(item), item.PodRecordedAt!.Value))
            .Where(item => item.Fact.Says.Lines.Any(line => line.Quantity != 0 || known.ContainsKey(item.Fact.SourceId)) && !(known.GetValueOrDefault(item.Fact.SourceId) is { } lines && item.Fact.Says.Lines.All(line => lines.GetValueOrDefault(line.Id) == line.Quantity))).ToList());
    }
}

/// <summary>The month close asks that everything daily work said is in the books.</summary>
internal sealed class DailyRecordsRead(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "daily-records"; public string Name => "Daily records are in the books"; public int Order => 45; public string Page => "daily-work";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var end = month.Period.EndDate;
        var open = await db.FinanceDailyFacts.CountAsync(item => item.CompanyId == month.Company.Id && item.Date <= end && (item.Status == FinanceDailyStatus.Waiting || item.Status == FinanceDailyStatus.NeedsPerson));
        if (open > 0) return FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(open, "daily record is", "daily records are")} not settled yet. Each one says what it needs.");
        if (!await db.FinanceDailyLinks.AnyAsync(item => item.CompanyId == month.Company.Id && item.FromDate <= end && item.SwitchedOffAt == null)) return FinanceCloseFinding.Ready("No daily work was connected to these books in this month.");
        var last = await db.FinanceDailyChecks.AsNoTracking().Where(item => item.CompanyId == month.Company.Id).OrderByDescending(item => item.RanAt).FirstOrDefaultAsync();
        if (last is null || last.Day <= end) return FinanceCloseFinding.ToSign("Daily records were not compared with the books since the month ended. Compare them on the Daily work page.");
        var missing = last.Findings.Count(item => item.Problem is FinanceDailyProblem.Missing or FinanceDailyProblem.QuantityDiffers && item.Date <= end);
        return missing == 0 ? FinanceCloseFinding.Ready("The last comparison found every daily record in the books.")
            : FinanceCloseFinding.Blocked($"The last comparison found {FinanceCloseChecks.Count(missing, "daily record", "daily records")} missing or different in the books. Bring them in, then compare again.");
    }
}

/// <summary>Reads what daily work kept, and runs the nightly comparison. It does nothing while the ledger is switched off.</summary>
public sealed class FinanceDailyWorker(IServiceScopeFactory scopes, IOptions<FinanceLedgerOptions> options, ILogger<FinanceDailyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        var nextCheck = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                for (var read = 0; read < 100 && !stoppingToken.IsCancellationRequested; read++)
                {
                    using var scope = scopes.CreateScope();
                    if (!await scope.ServiceProvider.GetRequiredService<FinanceDailyReader>().ReadNext(DateTime.UtcNow)) break;
                }
                if (DateTime.UtcNow >= nextCheck)
                {
                    // Set first: a comparison that fails is tried again in ten minutes and does not stop the reading.
                    nextCheck = DateTime.UtcNow.AddMinutes(10);
                    using var scope = scopes.CreateScope();
                    while (await scope.ServiceProvider.GetRequiredService<FinanceDailyChecks>().RunNext(DateTime.UtcNow)) { }
                }
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error)
            {
                logger.LogError(error, "Daily records cannot be read for finance; trying again");
                try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }
}

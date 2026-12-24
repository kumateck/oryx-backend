using System.Text.RegularExpressions;
using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>The kinds of fact finance understands and the amounts each may carry.</summary>
public static partial class FinanceEventTypes
{
    public static readonly IReadOnlyDictionary<FinanceEventType, string[]> Amounts = new Dictionary<FinanceEventType, string[]>
    {
        [FinanceEventType.MoneyIntroduced] = ["value"], [FinanceEventType.GoodsReceived] = ["value"], [FinanceEventType.SupplierInvoiced] = ["value"],
        [FinanceEventType.QualityDecided] = ["accepted", "rejected"], [FinanceEventType.PurchaseCostAdded] = ["value", "quarantineStock", "inProgress", "finishedStock", "sold", "lost"],
        [FinanceEventType.LabourCostIncurred] = ["value"], [FinanceEventType.OverheadCostIncurred] = ["value"],
        [FinanceEventType.BatchCharged] = ["material", "labour", "overhead"], [FinanceEventType.BatchCompleted] = ["value", "sold", "lost"],
        [FinanceEventType.FinishedGoodsRejected] = ["value"], [FinanceEventType.GoodsDelivered] = ["sales", "cost"], [FinanceEventType.OverheadNotShared] = ["value", "labour", "inProgress", "finishedStock", "sold", "lost"],
        [FinanceEventType.LateCostAdded] = ["value", "quarantineStock", "rawStock", "inProgress", "finishedStock", "sold", "lost"], [FinanceEventType.SupplierPaid] = ["settled", "paid"],
        [FinanceEventType.SupplierCredited] = ["value"], [FinanceEventType.CreditorPaid] = ["settled", "paid"], [FinanceEventType.CustomerPaid] = ["received", "settled"],
        [FinanceEventType.MaterialReturned] = ["material"], [FinanceEventType.StockWrittenOff] = ["quarantineStock", "rawStock", "finishedStock"],
        [FinanceEventType.AssetAcquired] = ["asset", "intangible", "expensed", "paid", "owed"], [FinanceEventType.AssetTakenOn] = ["asset", "depreciation", "intangible", "opening"],
        [FinanceEventType.AssetDepreciated] = ["asset", "assetFactory", "intangible", "intangibleFactory", "rightOfUse", "rightOfUseFactory"],
        [FinanceEventType.AssetRevalued] = ["assetUp", "assetDown", "depreciationUp", "depreciationDown", "intangibleUp", "intangibleDown", "rightOfUseUp", "rightOfUseDown", "reserveUp", "reserveDown", "gain", "loss"],
        [FinanceEventType.AssetDisposed] = ["asset", "depreciation", "intangible", "received", "owed", "reserve", "gain", "loss"],
        [FinanceEventType.LeaseStarted] = ["rightOfUse", "liability", "startCosts", "incentive"], [FinanceEventType.LeaseInterestCharged] = ["interest", "interestBack", "exchangeLoss", "exchangeGain"],
        [FinanceEventType.LeasePaid] = ["debt", "rent", "rentFactory"], [FinanceEventType.LeaseChanged] = ["rightOfUseUp", "rightOfUseDown", "liabilityUp", "liabilityDown", "paid", "gain", "loss"],
        [FinanceEventType.SettlementDifference] = [.. Areas.SelectMany(area => new[] { $"{area}Gain", $"{area}Loss" })],
    };

    private static IEnumerable<string> Areas => ["customers", "suppliers", "otherCreditors", "supplierClaims"];

    /// <summary>The amount of a settlement difference on the account of one use.</summary>
    public static string Difference(FinanceAccountRole role, bool gain) => $"{char.ToLowerInvariant(role.ToString()[0])}{role.ToString()[1..]}{(gain ? "Gain" : "Loss")}";

    /// <summary>What a payment carries: the money that moved, and what it settles.</summary>
    public const string Settled = "settled";
    public static string Money(FinanceEventType type) => type switch
    {
        FinanceEventType.SupplierPaid or FinanceEventType.CreditorPaid => "paid", FinanceEventType.CustomerPaid => "received", _ => null,
    };

    /// <summary>"RawStock" becomes "raw stock", for messages.</summary>
    public static string Words(object name) => Capitals().Replace(name.ToString()!, match => (match.Index == 0 ? "" : " ") + match.Value.ToLowerInvariant());

    [GeneratedRegex("[A-Z]")] private static partial Regex Capitals();
}

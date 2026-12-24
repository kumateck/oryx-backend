using System.Text.RegularExpressions;
using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>The kinds of fact finance understands and the amounts each may carry.</summary>
public static partial class FinanceEventTypes
{
    public static readonly IReadOnlyDictionary<FinanceEventType, string[]> Amounts = new Dictionary<FinanceEventType, string[]>
    {
        [FinanceEventType.MoneyIntroduced] = ["value"], [FinanceEventType.GoodsReceived] = ["value"], [FinanceEventType.SupplierInvoiced] = ["value"],
        [FinanceEventType.QualityDecided] = ["accepted", "rejected"], [FinanceEventType.PurchaseCostAdded] = ["value"],
        [FinanceEventType.LabourCostIncurred] = ["value"], [FinanceEventType.OverheadCostIncurred] = ["value"],
        [FinanceEventType.BatchCharged] = ["material", "labour", "overhead"], [FinanceEventType.BatchCompleted] = ["value"],
        [FinanceEventType.FinishedGoodsRejected] = ["value"], [FinanceEventType.GoodsDelivered] = ["sales", "cost"], [FinanceEventType.OverheadNotShared] = ["value"],
        [FinanceEventType.LateCostAdded] = ["rawStock", "finishedStock", "sold", "lost"], [FinanceEventType.SupplierPaid] = ["settled", "paid"],
        [FinanceEventType.SupplierCredited] = ["value"], [FinanceEventType.CreditorPaid] = ["settled", "paid"], [FinanceEventType.CustomerPaid] = ["received", "settled"],
    };

    /// <summary>"RawStock" becomes "raw stock", for messages.</summary>
    public static string Words(object name) => Capitals().Replace(name.ToString()!, match => (match.Index == 0 ? "" : " ") + match.Value.ToLowerInvariant());

    [GeneratedRegex("[A-Z]")] private static partial Regex Capitals();
}

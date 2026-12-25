using System.Text.RegularExpressions;
using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>The kinds of fact finance understands and the amounts each may carry.</summary>
public static partial class FinanceEventTypes
{
    /// <summary>The amounts of an approved payroll, by the use of the account that holds the debt. It stands first, because the list below reads it.</summary>
    public static readonly IReadOnlyDictionary<FinanceAccountRole, string> PayrollDebts = new Dictionary<FinanceAccountRole, string>
    {
        [FinanceAccountRole.NetPayOwed] = "netPay", [FinanceAccountRole.StaffIncomeTax] = "incomeTax", [FinanceAccountRole.SocialSecurity] = "socialSecurity", [FinanceAccountRole.SecondPension] = "secondPension",
        [FinanceAccountRole.ThirdPension] = "thirdPension", [FinanceAccountRole.OtherPayDeductions] = "otherDeductions", [FinanceAccountRole.StaffLoans] = "staffLoans",
    };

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
        [FinanceEventType.StockFound] = ["quarantineStock", "rawStock", "finishedStock"], [FinanceEventType.CustomerCredited] = ["value"], [FinanceEventType.CustomerCreditCancelled] = ["value"],
        [FinanceEventType.PurchaseCostWithdrawn] = ["value", "quarantineStock", "inProgress", "finishedStock", "sold", "lost"],
        [FinanceEventType.BalancesRevalued] = [.. FinanceRevaluation.Adjustments.SelectMany(role => new[] { Difference(role, true), Difference(role, false) })],
        [FinanceEventType.TaxCharged] = ["value"],
        [FinanceEventType.SupplierPaymentReturned] = ["returned", "settled"], [FinanceEventType.CreditorPaymentReturned] = ["returned", "settled"], [FinanceEventType.CustomerPaymentReturned] = ["settled", "returned"],
        [FinanceEventType.BankTransferSent] = ["sent"], [FinanceEventType.BankTransferReceived] = ["received", "sent"],
        [FinanceEventType.BankCharged] = ["value"], [FinanceEventType.BankInterestReceived] = ["value"], [FinanceEventType.BankInterestPaid] = ["value"],
        [FinanceEventType.StaffClaimApproved] = ["cost", "owed", "advance"], [FinanceEventType.StaffAdvancePaid] = ["bank", "cash"], [FinanceEventType.StaffAdvanceReturned] = ["bank", "cash", "settled"],
        [FinanceEventType.StaffClaimPaid] = ["settled", "paid"], [FinanceEventType.PettyCashSpent] = ["cost", "cash"], [FinanceEventType.PettyCashMoved] = ["added", "banked", "taken"],
        [FinanceEventType.PettyCashCounted] = ["short", "over"], [FinanceEventType.ServiceBilled] = ["cost", "prepaid", "billed"], [FinanceEventType.PrepaidCostUsed] = ["value"], [FinanceEventType.ProjectFinished] = ["placed", "taken"],
        [FinanceEventType.AssetAcquired] = ["asset", "intangible", "expensed", "paid", "owed"], [FinanceEventType.AssetTakenOn] = ["asset", "depreciation", "intangible", "opening"],
        [FinanceEventType.AssetDepreciated] = ["asset", "assetFactory", "intangible", "intangibleFactory", "rightOfUse", "rightOfUseFactory"],
        [FinanceEventType.AssetRevalued] = ["assetUp", "assetDown", "depreciationUp", "depreciationDown", "intangibleUp", "intangibleDown", "rightOfUseUp", "rightOfUseDown", "reserveUp", "reserveDown", "gain", "loss"],
        [FinanceEventType.AssetDisposed] = ["asset", "depreciation", "intangible", "received", "owed", "reserve", "gain", "loss"],
        [FinanceEventType.LeaseStarted] = ["rightOfUse", "liability", "startCosts", "incentive"], [FinanceEventType.LeaseInterestCharged] = ["interest", "interestBack", "exchangeLoss", "exchangeGain"],
        [FinanceEventType.LeasePaid] = ["debt", "rent", "rentFactory"], [FinanceEventType.LeaseChanged] = ["rightOfUseUp", "rightOfUseDown", "liabilityUp", "liabilityDown", "paid", "gain", "loss"],
        [FinanceEventType.PayrollApproved] = ["cost", .. PayrollDebts.Values], [FinanceEventType.PayrollDebtPaid] = ["settled", "paid"], [FinanceEventType.PayrollDebtDifference] = ["gain", "loss"],
        [FinanceEventType.StaffProvisionSet] = ["leave", "endOfService"],
        [FinanceEventType.LoanDrawn] = ["loan", "importFinance", "received", "supplier", "feeToSpread", "fee"], [FinanceEventType.LoanInterestAccrued] = ["interest", "feeShare"],
        [FinanceEventType.LoanRepaid] = ["withinYear", "afterYear", "importFinance", "interest", "interestDifference", "charge", "feeShare", "paid"],
        [FinanceEventType.BankFeeCharged] = ["feeToSpread", "fee", "importCost", "paid"], [FinanceEventType.MarginMoved] = ["margin", "paid", "marginReturned", "received"],
        [FinanceEventType.ImportBillPaid] = ["supplier", "accepted", "margin", "importFinance", "paid"], [FinanceEventType.ImportBillAccepted] = ["value"],
        [FinanceEventType.LoanSplitByDueDate] = ["toWithinYear", "toAfterYear"], [FinanceEventType.GuaranteeCalled] = ["called", "margin", "paid"],
        [FinanceEventType.SupplierRebateRecorded] = ["value", "quarantineStock", "rawStock", "inProgress", "finishedStock", "sold", "lost"], [FinanceEventType.SupplierRebateClaimed] = ["claimed", "recorded"],
        [FinanceEventType.SupplierRebateCredited] = ["value"], [FinanceEventType.SupplierRebateReduced] = ["value"],
        [FinanceEventType.ExpectedLossSet] = ["loss"], [FinanceEventType.CustomerWrittenOff] = ["writtenOff"], [FinanceEventType.WriteOffRecovered] = ["recovered"],
        [FinanceEventType.SettlementDifference] = [.. Areas.SelectMany(area => new[] { $"{area}Gain", $"{area}Loss" })],
        [FinanceEventType.GroupGoodsSold] = ["sales", "cost"], [FinanceEventType.GroupGoodsBought] = ["value"],
        [FinanceEventType.GroupClaimMade] = ["services", "income", "money"], [FinanceEventType.GroupDebtTaken] = ["costs", "paidCosts", "money", "dividend"],
        [FinanceEventType.GroupMoneyReceived] = ["received", "settled"], [FinanceEventType.GroupMoneyPaid] = ["settled", "paid"], [FinanceEventType.GroupSetOff] = ["claim", "debt"],
        [FinanceEventType.GroupCompanyBought] = ["value"], [FinanceEventType.GroupCompanySold] = ["received", "cost"],
    };

    /// <summary>These facts come only from a dealing both companies agreed, so no rule for another fact may touch their balances.</summary>
    public static bool BetweenCompanies(FinanceEventType type) => type is >= FinanceEventType.GroupGoodsSold and <= FinanceEventType.GroupSetOff;

    private static IEnumerable<string> Areas => ["customers", "suppliers", "otherCreditors", "supplierClaims", "staffClaims", "staffAdvances", "supplierRebateClaims"];

    /// <summary>The amount of a settlement difference on the account of one use.</summary>
    public static string Difference(FinanceAccountRole role, bool gain) => $"{char.ToLowerInvariant(role.ToString()[0])}{role.ToString()[1..]}{(gain ? "Gain" : "Loss")}";

    /// <summary>What a payment carries: the money that moved, and what it settles.</summary>
    public const string Settled = "settled";
    public static string Money(FinanceEventType type) => type switch
    {
        FinanceEventType.SupplierPaid or FinanceEventType.CreditorPaid or FinanceEventType.StaffClaimPaid or FinanceEventType.PayrollDebtPaid => "paid", FinanceEventType.CustomerPaid => "received",
        FinanceEventType.SupplierPaymentReturned or FinanceEventType.CreditorPaymentReturned or FinanceEventType.CustomerPaymentReturned => "returned", _ => null,
    };

    /// <summary>"RawStock" becomes "raw stock", for messages.</summary>
    public static string Words(object name) => Capitals().Replace(name.ToString()!, match => (match.Index == 0 ? "" : " ") + match.Value.ToLowerInvariant());

    [GeneratedRegex("[A-Z]")] private static partial Regex Capitals();
}

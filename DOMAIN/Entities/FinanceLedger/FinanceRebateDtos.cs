namespace DOMAIN.Entities.FinanceLedger;

public class CreateFinanceRebateAgreementRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public string Name { get; set; }
    public string Reference { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public Guid CurrencyId { get; set; }
    /// <summary>Empty means everything the supplier delivers.</summary>
    public List<string> ItemKeys { get; set; } = [];
    public FinanceRebateMeasure Measure { get; set; }
    public FinanceRebateReward Reward { get; set; }
    public FinanceRebateScope Scope { get; set; }
    public decimal? GrowthBase { get; set; }
    public List<FinanceRebateStep> Steps { get; set; } = [];
    public int ClaimDays { get; set; }
    public int CreditDays { get; set; }
    public string Notes { get; set; }
}

public class EndFinanceRebateAgreementRequest
{
    /// <summary>The last day that counts.</summary>
    public DateOnly LastDay { get; set; }
    public string Reason { get; set; }
}

public class CreateFinanceRebateAccrualRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What the whole period will reach. Empty counts only on the steps that are reached already.</summary>
    public decimal? ExpectedTotal { get; set; }
    /// <summary>Why a step that is not reached yet can be counted on. Needed with an expected total.</summary>
    public string Reason { get; set; }
}

public class CreateFinanceRebateClaimRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Note { get; set; }
}

public class RecordFinanceRebateCreditRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Document { get; set; }
    public decimal Amount { get; set; }
}

public class CreateFinanceRebateDifferenceRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Below zero writes off what the supplier will not give. Above zero adds what the supplier gives beyond the claim.</summary>
    public decimal Amount { get; set; }
    public string Reason { get; set; }
}

public class FinanceRebateBaseRequest
{
    public Guid PartyId { get; set; }
    public List<string> ItemKeys { get; set; } = [];
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public Guid CurrencyId { get; set; }
}

/// <summary>What was bought in the same days one year earlier.</summary>
public class FinanceRebateBaseDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    /// <summary>Empty when the items have different units.</summary>
    public decimal? Quantity { get; set; }
    public decimal Value { get; set; }
    public string Problem { get; set; }
}

public class FinanceRebateItemOptionDto { public string Key { get; set; } public string Name { get; set; } public string Unit { get; set; } }

public class FinanceRebateRowDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Reference { get; set; }
    public string Supplier { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly LastDay { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceDecision Status { get; set; }
    public bool Ended { get; set; }
    /// <summary>What the purchases so far have earned.</summary>
    public decimal Earned { get; set; }
    /// <summary>Recorded in the ledger and not claimed yet.</summary>
    public decimal Recorded { get; set; }
    /// <summary>Claimed and not credited yet.</summary>
    public decimal Claimed { get; set; }
    /// <summary>A change that waits for approval.</summary>
    public bool ChangeWaiting { get; set; }
}

public class FinanceRebateDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Reference { get; set; }
    public Guid PartyId { get; set; }
    public string Supplier { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceRebateItem> Items { get; set; } = [];
    public string Unit { get; set; }
    public FinanceRebateMeasure Measure { get; set; }
    public FinanceRebateReward Reward { get; set; }
    public FinanceRebateScope Scope { get; set; }
    public decimal? GrowthBase { get; set; }
    public int ClaimDays { get; set; }
    public int CreditDays { get; set; }
    public string Notes { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    public DateOnly? EndedOn { get; set; }
    public string EndedBy { get; set; }
    public string EndReason { get; set; }
    public FinanceRebateProgressDto Progress { get; set; }
    public List<FinanceRebateChangeDto> Changes { get; set; } = [];
    public List<FinanceRebateClaimDto> Claims { get; set; } = [];
}

/// <summary>How far the purchases are on a day, and what they bring.</summary>
public class FinanceRebateProgressDto
{
    public DateOnly AsOf { get; set; }
    /// <summary>Towards the steps, in the unit or the currency of the agreement.</summary>
    public decimal Counted { get; set; }
    /// <summary>What counted, in the currency of the agreement.</summary>
    public decimal CountedValue { get; set; }
    public decimal Received { get; set; }
    public decimal WaitingForQuality { get; set; }
    public decimal Rejected { get; set; }
    public decimal Earned { get; set; }
    public List<FinanceRebateStepDto> Steps { get; set; } = [];
    public FinanceRebateNextStepDto Next { get; set; }
    /// <summary>Where the period ends if purchases go on at the same pace. It is a guide, and nothing is recorded from it by itself.</summary>
    public decimal ForecastTotal { get; set; }
    public decimal ForecastRebate { get; set; }
    /// <summary>All rebate recorded, claimed or not. Differences with the supplier are not in it.</summary>
    public decimal RecordedTotal { get; set; }
    public decimal Recorded { get; set; }
    /// <summary>Earned and recorded, but not claimed yet.</summary>
    public decimal Claimable { get; set; }
    public decimal ClaimedTotal { get; set; }
    public decimal ClaimsOpen { get; set; }
    public DateOnly ClaimBy { get; set; }
    /// <summary>Why some purchases could not be valued.</summary>
    public string Problem { get; set; }
}

public class FinanceRebateStepDto
{
    public decimal From { get; set; }
    /// <summary>The purchases needed, also when the step is a percentage of growth.</summary>
    public decimal Needed { get; set; }
    public decimal Reward { get; set; }
    public bool Reached { get; set; }
}

public class FinanceRebateNextStepDto
{
    public decimal Needed { get; set; }
    public decimal Missing { get; set; }
    public decimal Reward { get; set; }
    /// <summary>The whole rebate once the step is reached, when what is missing costs the same as what was bought.</summary>
    public decimal Rebate { get; set; }
    public bool Forecast { get; set; }
}

/// <summary>One received batch and what of it counts. A batch is never counted for two agreements, because their items or days may not overlap.</summary>
public class FinanceRebatePurchaseDto
{
    public Guid BatchId { get; set; }
    public string Batch { get; set; }
    public string Item { get; set; }
    public string Unit { get; set; }
    public DateOnly Date { get; set; }
    public string Reference { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public decimal Received { get; set; }
    public decimal WaitingForQuality { get; set; }
    public decimal Rejected { get; set; }
    public decimal Counted { get; set; }
    public decimal Value { get; set; }
    /// <summary>The rebate recorded for it so far.</summary>
    public decimal Recorded { get; set; }
    public string Problem { get; set; }
}

public class FinanceRebateAccrualPreviewDto
{
    public decimal Counted { get; set; }
    public decimal Total { get; set; }
    public decimal RecordedBefore { get; set; }
    public decimal Amount { get; set; }
    public int Batches { get; set; }
}

public class FinanceRebateChangeDto
{
    public Guid Id { get; set; }
    public FinanceRebateChangeKind Kind { get; set; }
    public Guid? ClaimId { get; set; }
    public string Claim { get; set; }
    public DateOnly Date { get; set; }
    public decimal Counted { get; set; }
    public decimal? ExpectedTotal { get; set; }
    public decimal Total { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    /// <summary>At least one of its entries was reversed later.</summary>
    public bool Reversed { get; set; }
    public List<FinanceEntryLinkDto> Entries { get; set; } = [];
    /// <summary>What it changed the value of goods by, in the ledger currency, by where they were.</summary>
    public List<FinanceRebatePlaceDto> Places { get; set; } = [];
}

public class FinanceRebatePlaceDto { public FinanceAccountRole Place { get; set; } public decimal Value { get; set; } }

public class FinanceRebateClaimDto
{
    public Guid Id { get; set; }
    public string Document { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    /// <summary>What the supplier gives beyond the claim, once another person approved it.</summary>
    public decimal Extra { get; set; }
    public decimal Credited { get; set; }
    public decimal WrittenOff { get; set; }
    public decimal Open { get; set; }
    public int DaysLate { get; set; }
    public string Note { get; set; }
    public string CreatedBy { get; set; }
    public bool Reversed { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public List<FinanceRebateCreditDto> Credits { get; set; } = [];
}

public class FinanceRebateCreditDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string Document { get; set; }
    public decimal Amount { get; set; }
    public string CreatedBy { get; set; }
    public bool Reversed { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
}

public enum FinanceRebateLateKind
{
    /// <summary>The period is over, the rebate is earned, and nobody claimed it in time.</summary>
    NotClaimed,
    /// <summary>The supplier has not credited the claim in time.</summary>
    NotCredited,
}

public class FinanceRebateLateDto
{
    public FinanceRebateLateKind Kind { get; set; }
    public Guid AgreementId { get; set; }
    public string Agreement { get; set; }
    public string Supplier { get; set; }
    public string Document { get; set; }
    public DateOnly DueDate { get; set; }
    public int DaysLate { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>The rebates of all agreements beside the ledger accounts they must equal, in the ledger currency.</summary>
public class FinanceRebateProofDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceRebateProofLineDto Recorded { get; set; }
    public FinanceRebateProofLineDto Claims { get; set; }
    public bool Agrees { get; set; }
}

public class FinanceRebateProofLineDto
{
    /// <summary>What the agreements and claims say.</summary>
    public decimal Rebates { get; set; }
    /// <summary>Entered by hand, for no agreement.</summary>
    public decimal WithoutAgreement { get; set; }
    public decimal Ledger { get; set; }
}

using DOMAIN.Entities.FinanceLedger;

namespace DOMAIN.Entities.Reports.Profitability;

/// <summary>What each product earned in whole months, beside an earlier period. Every amount is in the ledger currency of the company.</summary>
public class ProductProfitabilityDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DateOnly CompareFrom { get; set; }
    public DateOnly CompareTo { get; set; }
    public DateTime GeneratedAt { get; set; }
    public string Company { get; set; }
    public string Currency { get; set; }
    /// <summary>What a reader must know before trusting the figures.</summary>
    public List<string> Warnings { get; set; } = [];
    public ProductProfitTotalDto Total { get; set; }
    /// <summary>Largest profit first. Products that were sold only in the earlier period are in it too, with nothing sold.</summary>
    public List<ProductProfitDto> Products { get; set; } = [];
    /// <summary>What the products add up to beside the ledger accounts, so that nothing is left out unseen.</summary>
    public List<FinanceProfitCheckDto> Checks { get; set; } = [];
}

public class ProductProfitFiguresDto
{
    public decimal Sales { get; set; }
    /// <summary>What the sold goods really cost, with bills that came later.</summary>
    public decimal Cost { get; set; }
    public decimal Profit { get; set; }
    /// <summary>Profit as a part of sales, in percent. Empty without sales.</summary>
    public decimal? Margin { get; set; }
    public decimal PreviousSales { get; set; }
    public decimal PreviousCost { get; set; }
    public decimal PreviousProfit { get; set; }
    public decimal? PreviousMargin { get; set; }
    /// <summary>The actual cost of goods that were refused or lost. It is not taken off the profit.</summary>
    public decimal Lost { get; set; }
    /// <summary>Why the profit changed. The five parts add up to the change.</summary>
    public ProductProfitChangeDto Change { get; set; }
    /// <summary>What the cost is made of. The five parts add up to the cost.</summary>
    public ProductProfitCostDto MadeOf { get; set; }
}

public class ProductProfitTotalDto : ProductProfitFiguresDto
{
    public int Products { get; set; }
    /// <summary>Products whose cost was more than their sales.</summary>
    public int AtALoss { get; set; }
}

public class ProductProfitDto : ProductProfitFiguresDto
{
    public string Key { get; set; }
    public string Name { get; set; }
    public string Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal PreviousQuantity { get; set; }
    /// <summary>Its part of the sales of all products, in percent.</summary>
    public decimal? ShareOfSales { get; set; }
    /// <summary>For one unit. Empty when nothing was sold.</summary>
    public decimal? UnitPrice { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? UnitProfit { get; set; }
    public List<ProductProfitCustomerDto> Customers { get; set; } = [];
    /// <summary>Costs of this period for goods delivered in any period, such as a late freight bill. They belong to no single delivery.</summary>
    public decimal CostOutsideDeliveries { get; set; }
}

public class ProductProfitChangeDto
{
    /// <summary>More or fewer units, at the earlier profit for a unit.</summary>
    public decimal Volume { get; set; }
    /// <summary>Another price for a unit, on the units of this period.</summary>
    public decimal Price { get; set; }
    /// <summary>Another cost of a unit, on the units of this period.</summary>
    public decimal Cost { get; set; }
    /// <summary>The profit of products that were not sold in the earlier period.</summary>
    public decimal NewlySold { get; set; }
    /// <summary>The profit of products that were sold only in the earlier period, taken away.</summary>
    public decimal NoLongerSold { get; set; }
}

public class ProductProfitCostDto
{
    /// <summary>Materials used, or goods bought to be sold again, less supplier rebates.</summary>
    public decimal Materials { get; set; }
    public decimal Labour { get; set; }
    public decimal Overhead { get; set; }
    /// <summary>Freight, duty and other bills that came after the goods, and everything charged or given back after they were delivered.</summary>
    public decimal LateCosts { get; set; }
    /// <summary>Cost of batches whose records do not say what it is made of.</summary>
    public decimal NotKnown { get; set; }
}

public class ProductProfitCustomerDto
{
    public string Name { get; set; }
    public decimal Quantity { get; set; }
    public decimal Sales { get; set; }
    public decimal Cost { get; set; }
    public decimal Profit { get; set; }
    public decimal? Margin { get; set; }
}

public class ProductProfitCompanyDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

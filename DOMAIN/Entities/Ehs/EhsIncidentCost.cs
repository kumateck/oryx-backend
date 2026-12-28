using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Currencies;

namespace DOMAIN.Entities.Ehs;

/// <summary>What an incident cost. It is a part of the incident and is not posted to finance.</summary>
public class EhsIncidentCost : BaseEntity
{
    public Guid ReportId { get; set; }
    public EhsReport Report { get; set; }
    [StringLength(200)] public string Title { get; set; }
    public Guid TypeId { get; set; }
    public EhsListItem Type { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly Date { get; set; }
    public decimal Rate { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Rate times quantity, to two decimals. The server works it out.</summary>
    public decimal Total { get; set; }
    [StringLength(2000)] public string Notes { get; set; }
    /// <summary>The action of the same incident this was paid for, when there is one.</summary>
    public Guid? ActionId { get; set; }
    public EhsAction Action { get; set; }
}

public class SaveEhsIncidentCostRequest
{
    public string Title { get; set; }
    public Guid TypeId { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Rate { get; set; }
    public decimal Quantity { get; set; }
    public string Notes { get; set; }
    public Guid? ActionId { get; set; }
    /// <summary>The version of the incident that was read.</summary>
    public int Version { get; set; }
}

public class EhsCurrencyChoiceDto : EhsChoiceDto
{
    public string Symbol { get; set; }
}

public class EhsIncidentCostDto
{
    public Guid Id { get; set; }
    public string Title { get; set; }
    public EhsChoiceDto Type { get; set; }
    public EhsCurrencyChoiceDto Currency { get; set; }
    public DateOnly Date { get; set; }
    public decimal Rate { get; set; }
    public decimal Quantity { get; set; }
    public decimal Total { get; set; }
    public string Notes { get; set; }
    public Guid? ActionId { get; set; }
    /// <summary>The number of that action.</summary>
    public string Action { get; set; }
}

public class EhsCostTotalDto
{
    public EhsCurrencyChoiceDto Currency { get; set; }
    public decimal Total { get; set; }
}

public class EhsIncidentCostsDto
{
    public List<EhsIncidentCostDto> Costs { get; set; } = [];
    /// <summary>One for each currency. They are never added together.</summary>
    public List<EhsCostTotalDto> Totals { get; set; } = [];
}

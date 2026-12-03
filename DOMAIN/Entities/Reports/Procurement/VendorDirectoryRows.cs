using DOMAIN.Entities.Procurement.Suppliers;

namespace DOMAIN.Entities.Reports.Procurement;

public sealed record SupplierDirectoryRow(Guid Id, string Name, SupplierType Type, string Country,
    string TradingCurrency, string Address, string ContactPerson, string Email, string Phone);

public sealed record ManufacturerDirectoryRow(Guid Id, string Name, string Country, string Email,
    string Address, DateTime? ApprovedOn, DateTime? ValidUntil);

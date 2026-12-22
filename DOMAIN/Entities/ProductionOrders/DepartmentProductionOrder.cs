using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Products;

namespace DOMAIN.Entities.ProductionOrders;

/// <summary>
/// What one production department is asked to make, gathered from several customers' orders in one generation.
/// It holds no quantities of its own: each demand points at a customer order line, which stays the record of what
/// was ordered, at what price, and how much has been packed. Packing lists, invoices and waybills stay on the
/// customer order.
/// </summary>
public class DepartmentProductionOrder : BaseEntity
{
    [StringLength(100)] public string Code { get; set; }
    /// <summary>Shared by every department order made in the same generation.</summary>
    public Guid GenerationId { get; set; }
    [StringLength(100)] public string GenerationCode { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }
    public List<DepartmentProductionOrderDemand> Demands { get; set; } = [];
    /// <summary>
    /// A Customer Production Order (CPO-001): the department's products of one submitted quotation. Null on the earlier
    /// orders generated from several customers at once.
    /// </summary>
    public Guid? CustomerQuotationId { get; set; }
}

/// <summary>One customer order line, a product in one packing style, that a department order asks for.</summary>
public class DepartmentProductionOrderDemand
{
    public Guid Id { get; set; }
    public Guid DepartmentProductionOrderId { get; set; }
    public DepartmentProductionOrder DepartmentProductionOrder { get; set; }
    public Guid ProductionOrderId { get; set; }
    public ProductionOrder ProductionOrder { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public Guid? ProductPackingId { get; set; }
    public ProductPacking ProductPacking { get; set; }
}

/// <summary>
/// What to make department orders from: approved quotations not yet ordered, and customer orders that are not yet
/// on any department order.
/// </summary>
public class GenerateDepartmentProductionOrdersRequest
{
    public List<Guid> QuotationIds { get; set; } = [];
    public List<Guid> CustomerOrderIds { get; set; } = [];
}

public class DepartmentProductionOrderGenerationDto
{
    public Guid GenerationId { get; set; }
    public string GenerationCode { get; set; }
    public List<DepartmentProductionOrderListDto> Orders { get; set; } = [];
}

public class DepartmentProductionOrderSourcesDto
{
    public List<DepartmentOrderSourceDto> Quotations { get; set; } = [];
    public List<DepartmentOrderSourceDto> CustomerOrders { get; set; } = [];
}

/// <summary>An approved quotation or a customer order that department orders can be made from.</summary>
public class DepartmentOrderSourceDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public DepartmentOrderCustomerDto Customer { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ValidUntil { get; set; }
    public List<DepartmentOrderSourceLineDto> Lines { get; set; } = [];
}

public class DepartmentOrderSourceLineDto
{
    public DepartmentOrderProductDto Product { get; set; }
    public DepartmentOrderNamedDto Department { get; set; }
    public decimal Quantity { get; set; }
}

public class DepartmentOrderCustomerDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Address { get; set; }
}

public class DepartmentOrderNamedDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
}

public class DepartmentOrderProductDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public Guid? PackingId { get; set; }
    public string PackingName { get; set; }
    public int PackPerShipper { get; set; }
}

public class DepartmentProductionOrderListDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public Guid GenerationId { get; set; }
    public string GenerationCode { get; set; }
    public DepartmentOrderNamedDto Department { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; }
    public int Products { get; set; }
    public int Customers { get; set; }
    /// <summary>Packs ordered and still to pack, over every product.</summary>
    public decimal Ordered { get; set; }
    public decimal Remaining { get; set; }
    public bool Fulfilled { get; set; }
}

/// <summary>A department order product first, with every customer who asked for it underneath.</summary>
public class DepartmentProductionOrderDto : DepartmentProductionOrderListDto
{
    /// <summary>Who signed the printed document so far; filled on the detail only.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
    public List<DepartmentOrderLineDto> Lines { get; set; } = [];
}

public class DepartmentOrderLineDto
{
    public DepartmentOrderProductDto Product { get; set; }
    public decimal Ordered { get; set; }
    public decimal Fulfilled { get; set; }
    public decimal Remaining { get; set; }
    public List<DepartmentOrderDemandDto> Customers { get; set; } = [];
}

/// <summary>One customer's part of a product, read from their customer order line.</summary>
public class DepartmentOrderDemandDto
{
    public DepartmentOrderCustomerDto Customer { get; set; }
    /// <summary>The customer order; empty in a preview, before it is made.</summary>
    public Guid? CustomerOrderId { get; set; }
    public string CustomerOrderCode { get; set; }
    public Guid? QuotationId { get; set; }
    public string QuotationCode { get; set; }
    public decimal Ordered { get; set; }
    public decimal Shippers { get; set; }
    public decimal Loose { get; set; }
    public decimal Fulfilled { get; set; }
    public decimal Remaining { get; set; }
    public bool Approved { get; set; }
    public bool Rejected { get; set; }
    public DateTime? PromisedDeliveryDate { get; set; }
}

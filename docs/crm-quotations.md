# CRM quotations and production orders

These pages follow the Final Finished Goods Processes document.

## Customer Quotations & Orders

`GET /api/v1/crm/quotations` lists quotations, newest first. Pass `customerId` for one customer; Customer Management's Quotations tab does this.

Each row shows:

- the quotation number (`QT-0001`, generated);
- the customer, the quotation date and the required delivery date;
- the number of products and the total packs;
- the status.

The status is one of the following:

| Status | When |
| --- | --- |
| Draft | Saved and not yet submitted. |
| Submitted | The production orders have been generated. |
| Hold | Held with a note. No other action is allowed until it is released, also with a note. |
| Partial Fulfillment | Packing lists cover part of the order. |
| Fully Fulfillment | Packing lists cover every product. |

A quotation line holds the product, the packing style, and the shippers and loose packs the user entered. The total packs are shippers × packs per shipper + loose. There are no prices, discounts or approval round. Prices are set later, from the price list, on the commercial transaction.

## Actions and keys

| Action | Endpoint | Key |
| --- | --- | --- |
| View | `GET crm/quotations`, `GET crm/quotations/{id}` | `ViewCustomerQuotations` |
| Save as Draft | `POST crm/quotations` | `CreateCustomerQuotation` |
| Submit & generate production orders | `POST crm/quotations` or `PUT crm/quotations/{id}` with `submit` | also `ConvertCustomerQuotation` |
| Edit a draft | `PUT crm/quotations/{id}` | `CreateCustomerQuotation` |
| Edit a submitted quotation | `PUT crm/quotations/{id}` | `CanAmendCustomerQuotation` |
| Copy / Duplicate to draft | `POST crm/quotations/{id}/copy` | `CreateCustomerQuotation` |
| Delete (draft only) | `DELETE crm/quotations/{id}` | `CanDeleteCustomerQuotation` |
| Hold, Release (note required) | `POST crm/quotations/{id}/hold`, `.../release` | `CanHoldCustomerQuotation` |

The migration grants `CanDeleteCustomerQuotation` and `CanHoldCustomerQuotation` to the roles that hold `CreateCustomerQuotation`.

## Submitting

Submitting creates the customer order `PO-QT-0001`. The order is approved by submission, because the document has no approval round for it.

Submitting also creates one Customer Production Order per department: `CPO-001`, `CPO-002` and so on. Each holds the quotation's products of that department. For example, a quotation with products in Beta, Tablet, Syrup and Ointment gives four production orders.

## Editing a submitted quotation

A submitted quotation can be changed until packing lists cover all its products. Products can be added, and quantities raised, lowered or removed. The customer order and production orders change with it, and a product in a new department gets a new CPO.

A quantity cannot go below what is already on packing lists. The customer cannot change.

## Production Orders

There are two views:

- `GET crm/production-orders?departmentId=` (CRM) covers the whole company: one department, or all departments when none is given.
- `GET crm/production-orders/my-department` (Production Planning) covers only the signed-in user's production department.

Both views use `CanViewOrder` and return one row per product and packing style. Each row has:

- each customer's request, with its quotation, CPO and status (held demand stays and shows Hold);
- the total requested packs;
- the standard yield per batch, in packs;
- the suggested batches: full batches, then a half batch when half is enough.

## Earlier quotations

The migration returns every earlier quotation to Draft. Their old customer orders and packing lists stay as they were but are no longer linked to the quotation, so submitting the quotation again makes fresh orders.

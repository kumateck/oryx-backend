# Procurement proforma request

The awarded quotation screen sends a supplier proforma request through
`POST /api/v1/procurement/purchase-order/proforma-invoice/{purchaseOrderId}`.
This request precedes purchase order review, so it can be sent while the
purchase order is unapproved. The endpoint still requires an existing purchase
order and retains its email and status behavior.

Final purchase order dispatch through
`POST /api/v1/procurement/purchase-order/{purchaseOrderId}` continues to
require purchase order approval. This preserves the approval gate for the
commitment sent to the supplier.

## Save only

Each step that emails a supplier has a `POST …/without-email` twin that records the
step the same way without sending: the quotation request, this proforma request, the
approved purchase order, the store's vendor quotation request and the service proforma
request. The same checks apply (approval, open price comparison), but no email address
is needed.

## Permissions

Each step uses the keys of its own screen, chosen by the supplier's stored type:

- Sending the request, or saving it without email: `CanSendForeignProformaRequest` /
  `CanSendLocalProformaRequest`.
- Recording the supplier's proforma (`PUT …/purchase-order/first-step/{purchaseOrderId}`):
  `CanSendForeignProformaInvoice` / `CanSendLocalProformaInvoice`. These keys also allow
  the proforma document to be attached to the purchase order.

## Approved vendor list and defaults

The approved vendor list links suppliers to materials without a unit or a default mark.
`ApprovedDefaultManufacturers` takes the default manufacturer from the supplier's active
line, then from the mark on the supplier's record. `SupplierMaterialAssociation` accepts
a link without a unit, or with one that converts to the quotation's, when a standing
price is proposed and approved. A second standing price for the same material and dates
in another unit of the same family is refused as an overlap.

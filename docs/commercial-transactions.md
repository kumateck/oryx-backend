# Commercial Transactions (Costing)

Costing consolidates one customer's packing lists, from any department or division, into one priced
**Commercial Transaction (CT)**. The PFI and invoice are produced from the CT (next package). This follows
the founder's "Final Finished Goods Processes" document, Costing tabs 1 and 2.

## Pending Packing Lists

A packing list is pending when it is approved, not cancelled, not awaiting revision, not dispatched, has
no proforma of its own and is in no live CT. Each row shows the packing list code (PL Ref), departments,
products with their batches, total packs and the price each line would take today.

## Consolidate & price

`POST /api/v1/commercial-transactions/preview` returns the "Cost list" summary without saving.
`POST /api/v1/commercial-transactions` saves it and returns the CT code (`CT-yyMMdd-nnn`).

Each line is priced on the consolidation date:

1. the customer's active pricing agreement for the product packing style;
2. otherwise the Price List Master revision in force (a product's own price only where no list applies yet);
3. otherwise consolidation is refused. Two matching agreements also refuse.

The order line's discount applies. Line price, currency, discount, amount and source (agreement id or
price-list revision id) are stored. Prices are never converted; totals are per currency.

All chosen lists must belong to one customer and still be pending. A database index allows a packing list
in only one live CT. A packing list in a live CT cannot get a proforma of its own.

## Cancel

`POST /api/v1/commercial-transactions/{id}/cancel` with the version and a reason. The CT and its prices are
kept; its packing lists return to Pending Packing Lists.

## Packing-list codes

Packing lists now have a code (PL Ref): `PL-yyMMdd-nnn`; a revision keeps its first list's code with
`-R<number>`. Migration `AddCommercialTransactions` codes existing lists from their creation date.

## Permissions

| Key | Allows |
| --- | --- |
| `CanViewCommercialTransactions` | Pending Packing Lists, the cost-list preview, CT list and detail |
| `CanCreateCommercialTransaction` | Consolidate & price |
| `CanCancelCommercialTransaction` | Cancel a CT |

The migration grants all three, with the same access types, to every role holding `CanGenerateProformaInvoice`.

## PFI, invoice, customer PO and approval

These follow Costing tab 2 and the Customer Purchase Order tabs of the Final Finished Goods Processes document.

| Step | Endpoint | Key | Status after |
| --- | --- | --- | --- |
| Generate PFI (`PFI-0001`, numbered in sequence as in the process document) | `POST {id}/pfi` | `CanGenerateProformaInvoice` | Priced |
| Generate invoice (`INV-0001`), once the PFI exists | `POST {id}/invoice` | `CanCreateInvoice` | Documented ("yet to send PFI") |
| Send PFI | `POST {id}/send-pfi` | `CanSendProformaInvoice` | PfiSent |
| Record PO → Reconcile customer PO | `POST {id}/customer-po` | `CanVerifyFinishedGoodsCustomerPo` | AwaitingApproval: always, until a person approves |
| Approve | `POST {id}/approve` | `CanApproveCommercialTransaction` | Approved ("approved to customer orders") |
| Reject, with a reason | `POST {id}/reject` | `CanRejectCommercialTransaction` | PfiSent; the PO can be recorded again |

- The PFI and the invoice are produced from the transaction's stored prices, before the customer's PO, as the Doc requires. Each is generated once.
- Recording the PO needs the PO number, a PO date that is not in the future, and the PO file attached to the transaction (`POST /file/CommercialTransaction/{id}/{reference}`, with the same key). Every PFI line must appear once, with the same packs, price and currency. A difference blocks reconciliation.
- Approval is a direct approval (`docs/approvals.md`). It is decided on the transaction itself and listed in My Pending Approvals. Rejection keeps the reason and returns the transaction to PfiSent.
- If a packing list is cancelled or sent for revision after consolidation, the PFI, invoice, PO and approval steps stop until the transaction is cancelled and the lists consolidated again.
- Cancelling is allowed until the PO is reconciled. A cancelled transaction keeps its PFI and invoice codes as voided records.
- `GET customer-orders?approved=false|true` (`CanViewProformaInvoice`) lists the "Yet to Send PFI" tab (Documented, PfiSent, AwaitingApproval) and the "Approved to Customer Orders" tab.
- Migration `AddCommercialTransactionCustomerOrders` adds the columns and unique filtered indexes on `PfiCode` and `InvoiceCode`. It changes no data and grants nothing.

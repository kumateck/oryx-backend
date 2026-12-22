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

## PFI, invoice, approval, sending and customer PO

These follow Costing tab 2 and the Customer Purchase Order tabs of the Final Finished Goods Processes document, with the order of
approval changed on 21 December 2026: the PFI, invoice and packing lists are approved **before** anything goes to the customer.

| Step | Endpoint | Key | Status after |
| --- | --- | --- | --- |
| Generate PFI (`ENT/NT/2351126`) | `POST {id}/pfi` | `CanGenerateProformaInvoice` | Priced |
| Generate invoice (`ENT/NT/2351126`, the PFI's number), once the PFI exists | `POST {id}/invoice` | `CanCreateInvoice` | AwaitingApproval: always, until a person approves |
| Approve the PFI, invoice and packing lists | `POST {id}/approve` | `CanApproveCommercialTransaction` | Documented (approved, yet to send) |
| Reject, with a reason | `POST {id}/reject` | `CanRejectCommercialTransaction` | Rejected: cost again or cancel |
| Send the PFI and packing lists | `POST {id}/send-pfi` | `CanSendProformaInvoice` | PfiSent |
| Record PO → Reconcile customer PO | `POST {id}/customer-po` | `CanVerifyFinishedGoodsCustomerPo` | Approved ("approved to customer orders"), with no second approval |
| Cost again | `POST {id}/recost` | `CanCreateCommercialTransaction` | Priced |

- The PFI and the invoice are produced from the transaction's stored prices, before the customer's PO, as the Doc requires. Each is generated once.
- **Numbers:** in `ENT/NT/2351126`, ENT is Entrance, NT the department and `2351126` number 235, made in November 2026. The letters follow the department that made the goods: `B` for a beta department; otherwise `NT` tablet, `NO` ointment or `NL` liquid (syrup), read from the department's name. A document covering several departments takes the letters of the one with the largest amount. A department that is none of these stops the PFI with a reason. A PFI and its invoice share one number. The count never starts again. It carries on from the highest number given so far, from older codes such as `0005`, or from `CommercialDocuments__LastNumber`, the last number the client gave on paper. "PFI NO." and "INV.NO." are printed before the number and are never saved with it; the migration `RemovePrefixesFromCommercialDocumentNumbers` takes the prefixes off numbers saved earlier.
- **Signatures:** the PFI and invoice name the last person to approve the documents as Manager, with the signature saved in their settings. The auditor and head of control sign by hand. The PFI and invoice also carry the customer's terms of payment.
- Recording the PO needs the PO number, a PO date that is not in the future, and the PO file attached to the transaction (`POST /file/CommercialTransaction/{id}/{reference}`, with the same key). Every PFI line must appear once, with the same packs, price and currency. A difference blocks reconciliation.
- Approval is a direct approval (`docs/approvals.md`). It is decided on the transaction itself and listed in My Pending Approvals. Rejection keeps the reason. Whoever generated the invoice cannot approve it unless a workflow names them.
- Sending either emails the PFI and every packing list as PDFs (`byEmail` with the address) or records how they were handed over (`message`). The invoice is never sent with them. If the server has no email settings, or the email fails, nothing is recorded as sent.
- **Before the rule:** a PFI already sent when it came into force was never approved, so its transaction still waits for approval after the PO; rejecting that returns it to PfiSent. The migration moves documents generated but not yet sent to AwaitingApproval.
- **Cost again:** a packing list can be edited after costing until the customer's PO is matched. The edit sets the transaction to RecostRequired, which stops approval, sending and the PO. Once the list is submitted and approved again, Cost again prices the lists at today's prices, keeps the replaced PFI, invoice and prices as a revision, and the new documents take the same numbers with `-R1`, `-R2`. They need a new approval and must be sent again.
- If a packing list is cancelled or sent for revision after consolidation, the PFI, invoice, PO and approval steps stop until the transaction is cancelled and the lists consolidated again.
- Cancelling is allowed until the PO is reconciled. A cancelled transaction keeps its PFI and invoice codes as voided records.
- `GET customer-orders?approved=false|true` (`CanViewProformaInvoice`) lists the "Yet to Send PFI" tab (every live transaction with a PFI and invoice and no matched PO) and the "Approved to Customer Orders" tab.
- Migration `AddCommercialTransactionCustomerOrders` adds the columns and unique filtered indexes on `PfiCode` and `InvoiceCode`. It changes no data and grants nothing.

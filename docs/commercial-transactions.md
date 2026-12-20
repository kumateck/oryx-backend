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

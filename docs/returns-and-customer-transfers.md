# Returns, rework and customer transfers

Finished goods taken out of normal trade, and packs customers pass to one another. Quantities here are packs; stock is kept in
base units.

## Exceptions

`FinishedGoodsException` (`EX-yyMMdd-nnn`, `/api/v1/finished-goods-exceptions`) records packs of one batch. The user searches by
batch number (`GET batches`), and `GET batches/{id}` returns everything known about it: stock, every waybill and invoice, what each
customer has now, earlier exceptions and customer transfers.

| Type | Customer | Notes |
| --- | --- | --- |
| Customer Return | required | At most what the customer has. |
| Transport Damage | required | Packs short on the proof of delivery can come back too. |
| Product Rejection | optional | As above with a customer; without one, the store's own packs. |
| Batch Recall | required, with its waybill | Needs an open recall. It records the recovery on that recall. Destruction only. |
| Repackaging | optional | |
| Authorized Rework | optional | |
| Destruction | optional | |

Logging an exception puts the packs in **restricted stock** (`QuarantinedReturnQuantity`): on site, never saleable, not in any
packing list. Without a customer, only packs not reserved for a packing list can be set aside. The type says why the packs are
there; it does not decide them. What happens next is a separate decision with its own key, for all or part of the packs:

- **Repackaging** and **rework** create a repackaging record (`RPK-`) for the department that made the goods, which can request
  extra material on it as usual.
  - A customer's packs (`Source = CustomerReturn`) stay in restricted stock. The department finishes the record
    (`PUT finished-goods-repackaging/{id}/complete`) with the packs it recovered; the rest go back to be decided again. They cannot
    be sent on a transfer note.
  - The store's own packs (`Source = Warehouse`) leave restricted stock and return on a new transfer note, which the store receives.
- **Destruction** needs a reference. A recalled return is destroyed whole, which also closes its recovery on the recall. Recording
  the destruction on the recall instead closes the exception.

A batch with a recall can only be destroyed. A record can be cancelled only while nothing has been decided.

## Sending back

Recovered packs of a customer are loaded straight back to that customer (`POST shipments`), several records on one vehicle. The
shipment has a loading reference (`RLD-`) and waybill (`RWB-`), no packing list and **no charge**. It can be unloaded until it is
dispatched. Dispatch takes the packs out of restricted stock and needs the batch to be released, unexpired and not on hold.

Money is separate: a Sales Return is credited, and Re-work recorded without credit, on a credit note (`credit-notes.md`).

## Customer transfers

`CustomerStockTransfer` (`CTR-yyMMdd-nnn`, `/api/v1/customer-stock-transfers`) logs packs customer A passed to customer B. It moves
no stock and changes no invoice or balance. It changes who has the packs: returns are accepted from customer B, and the recall
detail lists the transfer with customer B's contact. A transfer logged by mistake is corrected by logging it back.

What a customer has = dispatched to them + transferred in + sent back after repackaging − transferred out − returned − packs short
on delivery (`CustomerHoldings`).

## Keys

`GrantFinishedGoodsExceptionKeys` gives each to roles that hold the nearest existing key.

| Task | Key | Granted from |
| --- | --- | --- |
| View exceptions, batch history and shipments | `CanViewFinishedGoodsExceptions` | `CanViewFinishedGoodsShipping` |
| Log | `CanLogFinishedGoodsException` | `CanLoadFinishedGoods` |
| Cancel | `CanCancelFinishedGoodsException` | `CanUnloadFinishedGoods` |
| Send for repackaging | `CanSendExceptionForRepackaging` | `CanReturnFgtn` |
| Authorise rework | `CanAuthorizeExceptionRework` | `CanReleaseFinishedGoodsHold` |
| Destroy | `CanDestroyExceptionGoods` | `CanDisposeRecalledFinishedGoodsStock` |
| Finish a customer's repackaging | `CanCompleteReturnRepackaging` | `CanCreateFgtn` |
| Load, unload, dispatch, deliver | `CanLoadFinishedGoods`, `CanUnloadFinishedGoods`, `CanDispatchFinishedGoods`, `CanDeliverFinishedGoods` | existing |
| View customer transfers | `CanViewCustomerStockTransfers` | `CanViewFinishedGoodsShipping` |
| Log a customer transfer | `CanLogCustomerStockTransfer` | `CanLoadFinishedGoods` |

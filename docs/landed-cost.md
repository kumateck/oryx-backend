# Landed cost per material batch

What a unit of a raw or packaging material cost once it reached the factory, in US dollars. Costing posts it once per
supplier invoice. Later monthly cost reports read it by material batch.

## How it is worked out

| Figure | Formula |
| --- | --- |
| Amount | quantity × invoice price, in the unit the price is quoted in |
| Other charges | billing sheet charges + sea free zones fee + freight + insurance |
| Cost allocation | amount ÷ invoice FOB total × other charges |
| Allocation per unit | cost allocation ÷ quantity |
| Landed unit cost | invoice price + allocation per unit |

- Charges are always shared over **every** material on the invoice, never one material alone.
- Every conversion uses the exchange rate in force on the **clearing date** (`ShipmentDocument.ClearedAt`). A missing rate is refused, never assumed.
- **Sea:** the free zones fee is containers × the fee per container (`FreeZonesRates`) in force on the clearing date. 20 and 40 foot containers count the same.
- **Air:** the free zones fee is entered as an ordinary charge on the billing sheet.
- Freight and insurance are entered by Costing in the invoice's currency. The purchase orders' figures are offered, reduced to the
  part of each order that is on this invoice.
- The dollar is found by its name, because its sign is shared with other currencies. The base currency does not have to be the dollar.

- **Local** purchases come on a waybill, with no clearing or billing sheet. They cost their invoice price alone: no tax, delivery,
  freight or top-up is added. The rate is the one in force on the day the goods **arrived**.

An import can be costed once its shipment is cleared and its billing sheet is approved, and a local invoice once its goods have arrived. Posting copies the quantities, prices,
charges and rates, so later edits do not change a posted cost.

## Top-ups

A charge added to a billing sheet after its approval is marked `IsTopUp`, with the date in `AddedAt`. Charges added after the
invoice was costed wait on the landed cost until Costing posts them. They are shared over the original invoice at the original
clearing-date rate, then over each batch's full quantity:

- the part for stock **on hand** raises that stock's unit cost;
- the part for stock **already used** is recorded against the month the top-up is posted (`LandedCostTopUps.Month`). Earlier months do not change.

Quantity on the invoice that has not reached stock records yet counts as on hand.

## Corrections

A cost can be cancelled, with a reason, only in the month it was posted; the invoice can then be costed again. After that month a
difference is added to the billing sheet as a top-up. Cancelled costs are kept.

## Batches without a cost

Stock brought in without a supplier invoice, invoices not costed yet and free shortage replacements are shown as **not costed**
with the reason. They are never shown as zero.

## API and permissions

All under `/api/v1/costing`.

| Endpoint | Key | Granted to roles holding |
| --- | --- | --- |
| `GET landed-costs`, `landed-costs/pending`, `landed-costs/{id}`, `free-zones-rates` | `CanViewLandedCosts` | `CanViewCostingPriceList` |
| `POST landed-costs/preview`, `POST landed-costs` | `CanPostLandedCost` | `CanCreateCostingPriceList` |
| `POST landed-costs/{id}/top-ups` | `CanPostLandedCostTopUp` | `CanCreateCostingPriceList` |
| `POST landed-costs/{id}/cancel` | `CanCancelLandedCost` | `CanDeleteCostingPriceList` |
| `GET material-batch-costs` | `CanViewMaterialBatchCosts` | `CanViewCostingPriceList` |
| `POST free-zones-rates` | `CanSetFreeZonesRate` | `CanEditCostingPriceList` |

## Deployment

`AddLandedCosts` creates the tables and the two billing sheet charge columns; `GrantLandedCostKeys` grants the keys. No existing
record is changed. Local costing needs no migration. Before the first sea consignment is costed, Costing must set the free zones fee per container.

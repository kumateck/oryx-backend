# FIN-R04 — Oracle register reconciliation

Date: 2026-12-23. Baseline: `135765c0fe07670086266e9872ad5c9ff5b3a35b`. Type: documentation governance and index reconciliation; no new research scenarios.

## Purpose

The FIN-R04 scenario catalogue had grown across a core oracle file and a detailed Q04 expansion file. The expanded master narrative still described the earlier 191-case position, and Q04 contained a duplicate copy of the six Q28 FX scenarios. This reconciliation establishes the canonical split and removes the duplicate copy.

## Verified source documents

| Document | Blob SHA before reconciliation | Canonical scenario range |
|---|---|---|
| `docs/finance-research/FIN-R04-oracles.md` | `6721fc5d185aafbbd739ed089e026fecf5be0516` | O01–O40 and O192–O248 |
| `docs/finance-research/FIN-R04-Q04-oracles.md` | `320e275bac54e2b5ee49554fd40fc5375b74dee6` | O41–O191; duplicate O198–O203 removed |

The table rows were parsed by their explicit `R04-O###` IDs. At the Q33 reconciliation, the two files covered 236 IDs but O198–O203 were duplicated between them. Q34 adds O237–O242 to the master register. The current canonical partition is:
- Core/current register: O01–O40 and O192–O242.
- Detailed source-derived register: O41–O191.
- Combined unique range: O01–O248, with no gaps and no overlap.

## Qualification document inventory

The repository contains Q02–Q35 qualification documents (34 files). Q01 is the initial FIN-R04 baseline narrative and is represented by `FIN-R04-purchase-to-pay.md`, not a separate Q01 file. Local scenario tables repeated inside individual Q07–Q35 documents preserve their qualification context; they do not create additional IDs beyond the canonical two-file register.

## Disposition

This is a register correction only. The 248 scenarios remain proposed specifications, not executed tests, accounting policy approvals or independent acceptance. FIN-D001, inherited FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04, FIN-R04 X01–X06, all external evidence gates and Tally authority remain unchanged. No application code, schema, migration, production data or financial posting changed.


Q35 adds R04-O243–O248 to the master register. The current canonical partition is O01–O40 and O192–O248 in `FIN-R04-oracles.md`, plus O41–O191 in `FIN-R04-Q04-oracles.md`, yielding 248 unique contiguous IDs. Q35 qualification is represented by the Q35 document; its six cases do not extend the Q04 detailed range.

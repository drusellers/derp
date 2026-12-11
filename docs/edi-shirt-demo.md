# ACME shirts: durable inbound 850 demonstration

Fixture: [`test-data/edi/acme-shirts-850.x12`](../test-data/edi/acme-shirts-850.x12).
The scenario is exercised against real PostgreSQL by the EDI integration tests and across UI/API/CLI by
`Edi_shirt_business_resolves_references_across_UI_API_CLI_and_creates_one_addressed_draft`.

Use a disposable/demo company. These steps create real business master/configuration records and real retained
receipts; they do not seed fake dashboard counters. Apply migrations explicitly before starting.

## Prepare existing masters and agreement

1. Create/enroll **ACME** as a customer and an active **Customer** trading partner at `/edi/partners`.
   Local ISA qualifier/ID: `ZZ` / `DERP`; local GS application ID: `DERP`.
   Remote ISA qualifier/ID: `ZZ` / `ACME`; remote GS application ID: `ACME`.
   ISA version `00501`, GS version `005010`, usage `T`, allowlist `850`.
2. In Inventory, create these actual items with stocking unit **EA**. EDI never creates them:

   | Internal item | Description | Fixture identifier |
   | --- | --- | --- |
   | `SHIRT-BLUE-M` | Blue shirt — medium | BP `ACME-BLUE-M` (leave unresolved initially) |
   | `SHIRT-BLUE-L` | Blue shirt — large | VP `SHIRT-BLUE-L` (exact compatibility fallback) |
   | `SHIRT-GREEN-M` | Green shirt — medium | UP `000123456789` |

3. Maintain two existing **ACME-owned** addresses at `/master-data/customers/{customerId}/addresses`:
   - Ship-to code `STORE-42`, name `ACME STORE 42`.
   - Bill-to code `BILL`, name `ACME BILLING`.
   Use valid postal data (for example `42 Shirt Street`, Austin, TX, `78701`, `US`).
4. From the partner's maintenance page, save these exact configuration references:
   - UP `000123456789` → existing `SHIRT-GREEN-M` item.
   - ST / qualifier `92` / identifier `0042` → the existing `STORE-42` ship-to.
   - BT / qualifier `92` / identifier `BILL` → the existing `BILL` bill-to.
   Do **not** save BP `ACME-BLUE-M` yet. No VP mapping is needed for the exact compatibility example.

## Receive and resolve

5. Open `/edi/receive` and receive the fixture. The original interchange is archived in PostgreSQL before parsing.
   `/edi/upload` remains a separate unretained generic viewer, not the operational import entry point.
6. Open the document in `/edi/inbox`. Inspect original segments/download, envelope IDs and its retained 850
   transaction. Follow the canonical transaction link and choose **Generate fresh processing preview**.
7. Observe `unknown-item-reference`, with structured BP / `ACME-BLUE-M` / line `1` context. The transaction
   needs attention; no sales order exists. Follow **Resolve item mapping for this exception**.
8. Select the existing `SHIRT-BLUE-M`, keep the exact BP identifier, and save. This changes integration
   configuration with audit/version checks, not the original payload. Return to the attached transaction.
9. Generate a **fresh** preview. Review ACME, customer PO `ACME-SHIRTS-0042`, source order date `2026-11-15`,
   three resolved lines, addresses and notices:

   | Line | Quantity | Unit | Unit price | Extension |
   | --- | ---: | --- | ---: | ---: |
   | Blue medium | 10 | EA | 15.00 | 150.00 |
   | Blue large | 5 | EA | 15.00 | 75.00 |
   | Green medium | 8 | EA | 16.50 | 132.00 |

   Subtotal is **357.00** before any later owner-calculated tax/freight. The fixture is for the current USD
   Sales workflow; it does not encode or infer another currency. No standard item prices replace these values.
10. Explicitly confirm the review and create the draft. Follow **Resulting sales order**, verify Draft status,
    lines and captured ACME ship-to/bill-to snapshots. Navigate back through the order's EDI source links.
    Inspect the retained inspection, failed resolution preview, fresh preview and successful processing attempts.
    Nothing was approved, allocated, fulfilled, invoiced or posted.

## Replay and conflict

11. Create a **new local input file**, leaving the archived source unchanged. Change only ISA13/IEA02 control
    numbers together (e.g. `000000001` → `000000002`), GS06/GE02 together, and ST02/SE02 together. Preserve all
    business segments/counts. `edi validate` checks the envelope before receiving it.
12. Receive that new envelope, preview and confirm. `duplicate-business-transaction` identifies unchanged business
    content; the action **Associate existing sales order** links the same result without creating another order or
    modifying it. The physical receipt/hash differs, but partner + exact PO remains the business identity.
13. Receive another file for that same PO with a changed quantity or price (e.g. first quantity `10` → `11`).
    Preview returns `business-content-conflict` and no approval token. The existing order is not changed or recreated.
    Inspect `/edi/attention`, retained history and the real dashboard counters/volume/recent activity.

## CLI / API equivalents

Set an explicit company connection (`--connection` or `ConnectionStrings__Derp`). Writes need `--actor`/DERP_ACTOR,
and the same actor must preview and approve. Credentials confer trusted local CLI administration; actor is audit only.

```sh
derp --actor operator --json edi receive test-data/edi/acme-shirts-850.x12
derp --json edi inbox list
derp --actor operator --json edi transaction preview <transaction-id>
derp --actor operator --json edi item-reference save item-mapping.json
derp --actor operator --json edi location-reference save location-mapping.json
derp --actor operator --json edi transaction preview <transaction-id>
derp --actor operator --json edi transaction process <transaction-id> --review <returned-fingerprint> --confirm
derp --json edi transaction show <transaction-id>
derp --json edi attention list
derp --json edi metrics
```

Mapping files use real IDs from the company. Generate a new stable mapping UUID; use the all-zero expectedVersion
for creation, and the returned current version when updating/deactivating. These are **templates**, not seeded IDs:

```json
{
  "id": "<new-mapping-uuid>",
  "partnerId": "<enrolled-acme-partner-uuid>",
  "qualifier": "BP",
  "externalIdentifier": "ACME-BLUE-M",
  "itemId": "<existing-shirt-blue-medium-uuid>",
  "isActive": true,
  "expectedVersion": "00000000-0000-0000-0000-000000000000"
}
```

```json
{
  "id": "<new-mapping-uuid>",
  "partnerId": "<enrolled-acme-partner-uuid>",
  "locationRole": "ST",
  "qualifier": "92",
  "externalIdentifier": "0042",
  "addressId": "<existing-acme-store-42-ship-to-uuid>",
  "isActive": true,
  "expectedVersion": "00000000-0000-0000-0000-000000000000"
}
```

Equivalent API operations are under `/api/oms/edi`: receive, inspect, preview, process/retry, reference collection/
detail reads and versioned mapping PUTs. Use the existing antiforgery cookie/header and the same owner permissions.
For an ambiguous partner, explicitly POST transaction `/resolve-partner` with partnerId/confirmed, or use the
transaction's selection form / `edi transaction resolve-partner --partner ... --confirm`; no candidate is guessed.

Legacy receipts lacking a retained original or formerly view-only address semantics may conservatively conflict.
Do not bypass that evidence check or edit/cancel/recreate an order to manufacture a successful import.

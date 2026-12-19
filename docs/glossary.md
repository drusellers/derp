# Glossary

## UI composition vocabulary

These terms describe the incremental architecture, not a claim that all capabilities exist. Phase 1 implemented screen identity, a resolved customer context and diagnostics. Phase 2 adds named regions, capability-based widgets, authorization and code-defined default composition. Phase 3 adds code-defined UI availability, composition explanations, scoped read reuse and EF command diagnostics; Phase 4 adds persisted global layouts, typed/versioned presentation options and revision-checked metadata caching. The first Phase 5 slice assigns public layouts to the existing Work as roles. Customer-detail role editing is implemented; authenticated/private assignments remain later work. See [composable UI](composable-ui.md).

| Term | Meaning |
| --- | --- |
| Workspace | A shared named arrangement of navigation links and groups, outside the rendering hierarchy. Selected through its Work as role binding; the binding never grants permissions or changes record layouts. See [Workspace navigation](workspace-navigation.md). |
| Screen | A logical unit of user interaction, identified independently of its URL. Routed inventory does not imply adoption of stable semantic addressing. |
| Region | A named structural placement area within a screen or active entity view. |
| Section | A semantic content group with a title, optional description/actions/collapse and explicit presentation states; it does not own queries. |
| Tab | A distinct entity view, selected by native navigation; only its applicable widgets are loaded. |
| Registry | Code-owned keyed definitions with registration/lookup invariants; UI-owned types standardize this suffix, not Catalog. |
| UI capability snapshot | Versioned immutable discovery result over UI registries; definition inspection is not resource authorization or readiness. |
| User Interface Management | The shared `DERP.UserInterfaceManagement` module owning UI registries, discovery, addressing contracts and layout/workspace storage. Host adapters remain in Web. |
| Transient composition contract | Non-executable overlay/standalone request metadata. Execution, storage, expiry handling and interactive extraction are deferred. |
| Widget registry | The code-owned set of widget definitions, browsable at `/ui/widgets` with per-widget metadata at `/ui/widgets/{widgetKey}`. Listing a widget does not execute it or grant permission; code-defined placements are distinct from saved layout usage. |
| Screen registry | The read-only inventory of routed Razor pages and MVC screens at `/ui/screens`. Aliases share an entry, and each screen has its own `/ui/screens/{screenKey}` metadata route. Registration does not grant permission or make a static page configurable. |
| Screen template | A code-defined anatomy for a screen family: List, Master, Editor or Transaction. Not a saved layout or persisted business entity. The read-only Screen templates gallery (`/ui/templates`) shows structural previews and real example entry points. |
| Widget | A reusable functional UI component. |
| Control | An individual interactive UI element. |
| Field | A registered unit of displayed information or input, with stable owner/local identity, value semantics and conditional presence. Existing forms remain intact. |
| Action | A semantic UI reference to navigation/dialog behavior or an existing business operation. Discovery describes it but never executes it; hiding it never replaces authorization. |
| Context | Resolved, authorized business objects available to a screen during a request. |
| Layout | The arrangement of widgets within regions; a selected saved global layout replaces code-default placements. |
| Open sales orders (customer widget) | Latest customer orders not Closed or Cancelled; includes drafts/rejected/pending approval and does not imply remaining shipment or payment. |
| Role layout editor | An authorized presentation editor. Saving forks a new profile and atomically assigns it to the selected Work as role, without changing shared/global templates. |
| Role layout override | A per-screen Work as presentation-role assignment to a saved shared layout; takes precedence over the global default but grants no permissions. |
| Global default layout | The one explicitly selected database-wide layout for a screen; no selection means code defaults. |
| Contribution | A UI capability supplied by a module. |
| Placement | A configured occurrence of a widget within a layout, with its own stable UUID, visibility, geometry and typed/versioned options. |

The flexible anatomy is Screen → optional Tab → Region → optional Section → Widget / Control / Field, with controlled identity/breadcrumb and actions/summary/navigation alongside the content views. Widgets may live directly in regions, and sections may contain fields without widgets. Master-data and transaction templates share conventions without forcing the same geometry. There is no separate Surface abstraction.

A **context capability** (such as `ICustomerContext`) describes resolved business objects available to a widget. A **UI feature** describes explicit contribution availability; it is not module installation, permission or business-command enablement. A **potential repeated SQL template** is a diagnostic hint, not proof that two reads with different parameters are redundant.

## Configuration data

Rules, defaults and policy that govern behavior. Examples include posting mappings, payment-term definitions and tax policy. Classification is independent of storage format, volume or change frequency. See [data classification](data-classification.md).

## Master data

Durable shared identities or reference catalogs used across business activity: customers, vendors, items, warehouses and GL accounts. Loading a master from a setup file does not make it configuration. See [data classification](data-classification.md).

## Transaction data

Business activity, documents and retained decision evidence. Draft orders/invoices remain transactional; posting and lifecycle rules determine when they can change. Setup interviews and application receipts are transaction evidence, not the settings they configure.

## Resource capability

An implemented operation and entry point described by `/api/resources`, separately from the resource's data class. It is not permission, runtime readiness or a claim that a particular document currently allows the action. UI entry points describe navigation only.

## Derived inquiry

A read-only projection with source resource references, such as on-hand, shortages, ATP or a statement. It has `derivedFrom` sources rather than a fourth persisted-data class.

## Warehouse

A facility that supplies the planning/scheduling destination and optional freight-origin address. Each warehouse has an active owned default bin. Warehouse codes are global; changing a default does not move stock.

## Bin

A stock-holding position inside exactly one warehouse. Its code is unique within that warehouse; membership cannot change. Stock movements reference bin UUIDs, while order schedules reference warehouse UUIDs.

## Physical allocation

An immutable grant of item/bin quantity to an accepted, warehouse-scheduled sales line. Allocation does not move stock. Partial release frees reserved stock; shipment consumes grants and posts Stock issues atomically. Ordinary transfers, issues and negative adjustments cannot take allocated units. This differs from financial receipt/payment applications and Planning proposal-to-PO allocations.

## Unallocated stock

Current posted bin on-hand minus outstanding physical allocations. This is not available-to-promise: ATP also protects outstanding accepted commercial demand and considers eligible dated supply. Do not subtract physical grants and their same sales demand twice.


## Legal entity

The financial owner of a set of books. DERP currently supports one active legal entity per database; this identity is not a claim of multi-company isolation or production tenancy.

## Ledger

A coherent set of financial books with a chart of accounts, fiscal calendar, functional currency and accounting basis. DERP currently supports one primary USD accrual ledger per legal entity. Configuring a ledger creates no opening balance.

## Fiscal calendar and ledger period

A fiscal calendar defines years and period dates. A ledger period holds posting status for one ledger against one fiscal period. Sharing a date definition does not imply sharing a posting lock. DERP currently defines calendar months only.

## Accounting period

A time window used to group financial activity. DERP uses one calendar month per period,
chosen by a journal's accounting date, not when someone clicks Post. See [General Ledger](../src/subsystems/fms/DERP.GL/README.md#accounting-periods).

## Fiscal year

The annual reporting cycle. DERP currently supports January 1 through December 31 with twelve
monthly accounting periods. A different fiscal-year starting month or 4-4-5 calendar is not supported.

## Period close and reopen

Closing prevents new postings dated in a month. Reopening permits corrections through new
journals. Both retain a reason and history. Closing does not change existing balances, certify
subledger reconciliation or transfer profit into retained earnings. New months start Future and must be explicitly Opened. Restricted permits only authorized Adjustment-intent journals; PermanentlyClosed has no outgoing transition. See [period controls](period-controls.md).

## Financial dimension and canonical set

An optional financial classification such as department or project, separate from the account. A canonical set contains at most one value per dimension, has stable identity independent of input order and belongs to one ledger. The explicit empty set means unclassified. Deactivation prevents new posting but never erases history or unchanged reversal classifications. See [financial dimensions](financial-dimensions.md).

## Ledger balance projection

A rebuildable cache of debit/credit movements by ledger, fiscal period, account and canonical set. Retained posted journals remain truth. Posting updates the cache atomically; a ledger-wide barrier prevents a rebuild from losing concurrent posting. Financial position includes explicitly labeled unclosed earnings, not invented closing entries. See [financial reporting](financial-reporting.md).

## Adjustment intent

A retained journal classification for authorized accounting adjustments, not approval or a skip-validation flag. Creating/posting an Adjustment requires separate ledger-scoped PostAdjustments authorization. It may post in Open or Restricted, never Closed or PermanentlyClosed. Standard source and manual journals require Open.

## Balance sheet

A statement of assets, liabilities and equity at a date: what the business owns, owes and
has left for its owners. It differs from a P&L, which describes activity over time.
Financial-statement generation is not implemented yet.

## Profit and loss (P&L)

Also called an income statement: revenue minus expenses over a date range. Profit does not
necessarily mean cash received, because invoices and payments can occur at different times.
DERP does not yet generate this statement or automatically recognize inventory cost of goods sold.

## Cash flow statement

A statement explaining the change in cash over a date range, grouped into operating,
investing and financing activities. A sale on credit can increase profit before any cash
arrives; collecting that invoice increases cash later without creating new revenue.
DERP does not yet generate or classify cash flow statements.

## Onboarding

A retained process for discovering requirements, documenting decisions and verifying company setup. It tracks progress and evidence; operational configuration stays with the module that owns it. See [company onboarding](onboarding.md).

## Functional design document (FDD)

A versioned setup interview with structured answers, prerequisite checks and retained review/application evidence. It records detailed setup choices; onboarding tracks the company's implementation work and verification. Answers alone change no settings, and some interviews retain decisions without writing configuration. See [functional design](functional-design.md).

## FDD application receipt

Immutable evidence of a particular authorized FDD application. Linking it to onboarding does not apply settings again, verify the item or prove current runtime readiness. It differs from an interview reference, which can identify work that has not been applied. See [functional design](functional-design.md#preview-review-and-application).

## Discovery note

An append-only observation about how the company works: a setup requirement, existing practice or unresolved question. It can be recorded against a module or a predefined item; it is not an automatic search for records or a configuration change. Promoting one creates an actionable item without replacing the original note.

## Onboarding verification

An explicit authorized review of an item's answer/decision, prerequisites and required configuration evidence. It records what was checked at that time, not a guarantee of perpetual production readiness.


## Simulated freight receipt

A retained test quote showing where an order will ship from/to, its carrier/service level and fixed charge.
A transit estimate is optional: First Class has no promised delivery date. It is not a purchased carrier service, shipping label, carrier bill or cash receipt.
See [sales freight](sales-tax-and-shipping.md#simulated-freight).

## Carrier and service level

The carrier is the selected demo delivery company; a service level is one of its offerings, with an active status, fixed per-order charge and optional calendar-day estimate. Sales selects **Ship Via**: a delivery requirement independent of carrier. Routing chooses the cheapest active allowed service meeting its maximum calendar-day transit. Carrier success-rate scoring and real booking are not implemented. See [Ship Via](ship-via.md) and [freight configuration](freight-carriers.md).

## Shipping origin

The warehouse whose postal address is saved as the starting point of a freight quote. Updating the master
address does not change earlier receipts. An inventory warehouse may exist without an address until used for freight.

Canonical user-facing vocabulary for DERP. Follow [our voice](../voice.md): use the precise term and explain it plainly. These definitions describe concepts; supported actions and restrictions still depend on the owning workflow.

## Available to promise (ATP)

Quantity that can be offered to a new customer order after protecting existing commitments. DERP's sales item picker uses a conservative preview: subtract all outstanding accepted sales demand from on-hand at each active warehouse, then add eligible accepted purchase receipts by expected date. Positive balances are summed without assuming transfers; a single shipment still needs enough stock at its chosen warehouse. Unscheduled demand destinations make ATP unknown. Overdue, unscheduled and inactive-destination receipts remain on order but do not increase ATP. ATP now excludes unposted receipts, even those expected today. Expected receipt dates are not customer delivery dates. Draft orders do not reserve stock, and this preview is not a reservation or shipment approval.

## Physical shortage

Demand not covered by current on-hand and eligible accepted incoming supply by its need date, within one item/warehouse. Later supply and stock at other warehouses do not silently cover it. This is advisory netting, not a reservation.

## Buying need

The quantity still uncovered after also considering linked draft purchase-order intent. A draft is pending buying intent, not physical stock or accepted incoming supply. A physical shortage can therefore remain while buying need is zero. See [planning interfaces](planning-interfaces.md).

## Unassigned planning inputs

Outstanding demand or accepted supply without an explicit date/warehouse schedule. Show these as incomplete source data, not zero demand or quantities assigned to every warehouse.

## Tax component

One jurisdiction/type share of calculated sales tax, such as a state or county amount. DERP's simulation adds components rather than taxing one component on top of another; it rounds each line/component separately. A jurisdiction label does not determine where tax legally applies. See [sales tax and shipping](sales-tax-and-shipping.md).

## Destination-scoped demo tax rate

A simulated rate selected by an explicitly configured ship-to country and region code. Matching components and unscoped components add together; no legal jurisdiction, local tax or nexus is inferred. When scoped rates exist, missing destination coverage blocks calculation rather than silently returning zero. The US demo starter assigns a fictional 3% to every supported postal jurisdiction, including territories and military codes.

## Customer tax exemption

An explicit instruction not to tax a customer in the simulated calculation. DERP retains the customer and reason as evidence and makes merchandise and shipping taxable amounts zero. It does not verify exemption certificates or determine legal eligibility. Removing an exemption changes subsequent calculations, not historical documents. See [tax maintenance](sales-tax-and-shipping.md#tax-maintenance).

## Normal balance

The debit or credit side on which an account usually carries its balance. Assets and expenses normally carry debit balances; liabilities, equity and revenue normally carry credit balances. Contra accounts offset a related account and normally carry the opposite balance. A normal balance is not a restriction on which side can be posted.

## Cost of goods sold (COGS)

The inventory cost recognized as an expense when goods are sold, distinct from operating expenses such as office costs. It is not the selling price or the vendor payment. The starter reserves 5000–5999 for COGS and 6000–6999 for operating expenses; both use the Expense account type. Creating a COGS account does not implement automatic inventory valuation or COGS posting. The planned DERP costing workflow will recognize COGS at shipment, separately from invoice revenue; shipment COGS posting is not yet implemented.

Related: [Inventory valuation](#inventory-valuation), [Moving average cost](#moving-average-cost), [Shipment](#shipment).

## Chart of accounts

The directory of accounts used to classify financial activity in the general ledger. Each account has an Asset, Liability, Equity, Revenue or Expense type. The chart screen groups accounts into collapsible type folders; folders organize the list and are not posting accounts. Folder counts reflect only the matching accounts on the current page.

## Vendor bill

A vendor’s invoice requesting payment for goods or services. A **standalone expense bill** records expense-account lines without a purchase order or goods receipt. A **receipt-matched invoice** records billing against received PO goods. Both become accounts payable when posted; saving a draft or receiving the bill is not paying it. See [vendor bills](vendor-bills.md).

## Accounts payable (AP)

Money the business owes its vendors. A posted vendor invoice records a payable; posting it does not pay the vendor.

Related: [Accounts receivable](#accounts-receivable-ar), [Posting](#posting), [Settlement](#settlement). See [purchase to pay](purchase-to-pay.md).

## Accounts receivable (AR)

Money customers owe the business. A posted customer invoice records a receivable; posting it does not record money received.

Related: [Accounts payable](#accounts-payable-ap), [Receipt](#receipt), [Application](#application). See [accounting flow](accounting-flow.md).

## Application

An allocation of a posted customer receipt to a customer invoice, or of a posted vendor payment to a vendor invoice. It reduces the outstanding amounts available for settlement. It does not create another General Ledger entry.

Applying money to an invoice is different from assigning prepayment funding to an order.

Related: [Settlement](#settlement), [Funding assignment](#funding-assignment).

## Decision graph

The named, versioned business decisions and branches used to evaluate an operation. It explains why an action is allowed or blocked. The executable definition also supplies the graph; it is not a separate drawing of assumed behavior.

A graph preview is not approval to run the action later. Recorded evidence describes a past evaluation, not current eligibility.

Related: [Preview](#preview). See [decision graphs](decision-graphs.md).

## Draft

A document being prepared that has not completed its relevant posting or lifecycle action. What can be edited or cancelled depends on the document type. Saving a draft is not posting it. Invoice drafts reserve billable or matched received quantities, but create no posted receivable/payable or GL journal. Continue with the same draft for review and posting rather than recording it again.

Related: [Posting](#posting).

## Electronic data interchange (EDI)

The exchange of structured business documents between organizations. A trading-partner agreement defines identifiers, versions and document rules. Saving a DERP profile does not create a live connection or an ERP document.

Related: [Trading partner](#trading-partner), [X12](#x12). See [EDI capabilities and maintenance](../src/integrations/DERP.EDI/README.md).

## Trading partner

An organization exchanging EDI documents with our company. Its DERP profile records our local identifiers, its remote identifiers, agreed envelope versions, usage indicator and transaction-set allowlist. Company-database enrollment links one profile to a customer or vendor; legacy imports stay unlinked until explicitly assigned. Activation controls new web exports and PO test previews, not prior files; it does not certify testing or enable transport. Customer-linked profiles support durable receipt and explicitly reviewed inbound 005010 850 processing. A retained transaction can create a draft through Sales or associate an unchanged existing business PO; receipt alone never creates an order.

## Partner code

A unique, uppercase label for an EDI profile in DERP. It can reuse the vendor number, but it is not the ISA interchange ID or GS application ID used inside an X12 document. The profile name does not rename the vendor master. See the [trading partner guide](../src/hosts/DERP.Host/Pages/Edi/PartnerGuide.cshtml).

## EDI document receipt

One retained physical interchange received through an ERP channel. DERP stores the original bytes and receipt provenance before parsing, including malformed documents. Identical retransmissions are separate receipts connected by a SHA-256 content hash; this physical identity is not the business purchase-order identity. See [the durable EDI workflow](edi-sales-order-import.md).

## EDI transaction and processing attempt

An EDI transaction is one ST/SE transaction set within a retained interchange, identified by its document and ordinal. A processing attempt records who ran a particular inspection or processor version, its outcome and structured diagnostics. Completed attempts are immutable. A successful envelope inspection does not mean a sales order was created or approved. Operational processing requires an actor-bound review fingerprint covering the source and resolved business dependencies; changed inputs require a fresh review. Unchanged business retransmissions associate the existing order, not a new copy.

## EDI cross-reference

A versioned, exact association between a partner's qualified external identifier and an existing ERP identity. Item references support VP, BP, UP and VN; known supplied identifiers must agree on one inventory item. Location references include ST/BT role and select an existing address of the enrolled customer. Case/spaces are preserved, inactive mappings block, and no fuzzy matching or master creation occurs. Changing mappings or reviewed addresses requires a fresh processing review; the original EDI bytes remain untouched.

## EDI envelope identifiers

The agreed addresses carried by an X12 envelope. ISA identifies the outer interchange; its qualifier describes the identifier scheme (ZZ means mutually defined). GS identifies the application within a document group. Local always means our company and remote always means the partner; sender and receiver depend on document direction. These identifiers are not credentials or automatically the vendor number.

## Transaction-set allowlist

The permitted X12 business document codes for manual profile validation, such as 850 for a purchase order. Allowing a code does not implement its ERP processing. The limited PO preview requires 850 and always produces test usage; an active profile or a production indicator does not enable delivery.

## X12

An EDI standard whose transaction sets identify business document types, such as 850 for a purchase order and 810 for an invoice. Envelopes identify sender/receiver and carry control numbers and counts. DERP checks these envelopes and offers a limited outbound 005010 PO 850 demo preview. The preview always uses test usage and fixed demonstration control numbers; do not send it. Retained customer-linked original 005010 850 transactions can create drafts after an expiring, actor-bound review and explicit confirmation. The generic upload viewer remains view-only. VP/BP/UP/VN references resolve exact partner mappings to existing items; an unmapped VP may match a DERP item number directly. Units must match. ST/BT references select existing customer-owned addresses after review, without inventing postal data. Neither flow is complete typed support or partner-guide certification. A technical acknowledgment (997/999) is distinct from business acceptance (855); TA1 is an interchange-level acknowledgment segment, not a transaction set.

## Vendor-billed freight

The inbound delivery charge printed on a vendor’s invoice. It is separate from the cost of
matched goods and from freight charged to customers. DERP captures the actual amount per bill
and expenses it when the reviewed vendor invoice posts; it does not allocate landed cost.

## Nonrecoverable purchase tax

Tax on a vendor’s bill that is treated as an expense rather than a recoverable tax asset.
DERP accepts the vendor-billed amount, including explicit zero; it does not determine legal
recoverability or calculate purchase tax from sales-tax rates.

## Freight provider

The carrier delivering a shipment, such as FedEx. DERP retains an optional provider label when posting each shipment; it is not a carrier booking, tracking number or freight bill. Older shipments may have no provider recorded.

## Fulfillment

The physical delivery side of a sales order, tracked through shipments. Fulfillment is separate from billing and settlement: shipping goods does not itself mean the customer has been invoiced or has paid.

Related: [Shipment](#shipment), [Settlement](#settlement). See [fulfillment and planning](fulfillment-and-planning.md).

## Funding assignment

Linking eligible customer receipt funding to a sales order for prepayment checks. It is not an application to an invoice and does not itself settle one.

Related: [Application](#application). See [payment terms and credit](payment-terms-and-credit.md).

## General Ledger (GL)

The accounting record of posted entries grouped by account. Balanced entries record the financial effects of business events. Not every workflow action creates a General Ledger entry.

Related: [Posting](#posting). See [accounting flow](accounting-flow.md).

## Inventory valuation

The monetary value of stock still held by the business. Quantity on hand answers how much stock exists; valuation answers what cost remains in it. DERP currently posts purchase receipt accruals, but complete stock valuation and Inventory-to-GL reconciliation are not yet implemented.

Related: [Moving average cost](#moving-average-cost), [Cost of goods sold](#cost-of-goods-sold-cogs).

## Invoice

A document recording charges owed by a customer or owed to a vendor. In DERP, posting records its accounting effect; a draft invoice is not yet a posted receivable or payable. An invoice is not a shipment, purchase receipt or payment.

Related: [Accounts receivable](#accounts-receivable-ar), [Accounts payable](#accounts-payable-ap), [Posting](#posting).

## Moving average cost

A perpetual costing method that blends each incoming quantity and value with the pool already on hand. An issue takes a proportionate share of the retained pool value; a new receipt can change the cost of subsequent issues, not previously posted ones. Pure arithmetic is implemented; runtime valuation is not yet integrated. Financial pool granularity needs explicit warehouse-versus-bin review before integration; physical bin tracking does not choose it.

Related: [Inventory valuation](#inventory-valuation), [Cost of goods sold](#cost-of-goods-sold-cogs).

## Open Work

The company-wide list of next steps for a selected ERP business role. It groups actual unfinished
documents or planning line tasks and links to the existing forms used to do the work.
Selecting Sales, Warehouse or another role changes this view, not the person's login or permissions.
A queue suggestion does not approve an operation; its business rules are checked when executed.
See [UI direction](ui-design.md#role-based-open-work).

## Payment term

The agreed rule for when payment is due. Net 30 means 30 calendar days after invoice date. PREPAY requires full order funding before fulfillment and is not the same as Net 0. Invoice term/due-date overrides do not waive the order’s funding or credit rules.

Manage shared definitions at `/settings/payment-terms`; choose customer/vendor defaults separately in financial settings. Definitions are retained, so use a new code to change a rule. Existing orders and invoices keep their captured terms.

Related: [Funding assignment](#funding-assignment), [Invoice](#invoice). See [payment terms and credit](payment-terms-and-credit.md).

## Review and approval

Review checks a prepared document against its evidence and accounting details before posting. A preparer captures the transaction; a reviewer checks it. Approval is an organizational control, not another word for posting or a successful decision-graph preview. Sales and purchase orders now have a separate PendingApproval state: submission freezes content for explicit approval or return for changes. Self-approval is allowed. Invoices, receipts and payments still have no separate approval state or requirement for a different person to post. See [order approval](order-approvals.md).

Related: [Draft](#draft), [Posting](#posting), [Segregation of duties](#segregation-of-duties).

## Segregation of duties

Assigning conflicting responsibilities to different people to reduce mistakes and misuse; for example, one person prepares an invoice and another reviews it before posting. DERP's draft/post stages make the handoff visible but do not enforce this separation. Responsibility labels are not proof of permission or approval.

Related: [Review and approval](#review-and-approval).

## Journal entry

One accounting document recording a financial event with an accounting date, description,
status and optional source reference. It is comprised of postings to individual accounts.
A draft may be incomplete; posting requires at least two lines with equal total debits and
credits. Draft, Validated and Cancelled journals do not affect balances. Posted journals
remain in the books even when a separate full reversal compensates them. Journals distinguish
business occurrence date, accounting date (reporting period) and immutable system recording
time. See [governed journals](governed-journals.md) and the learning panel on Journals.

## Validated journal

An unposted journal whose current eligibility has been checked. Validation is not approval
and does not reserve an open period or guarantee later posting. Adding a line invalidates
it; posting always rechecks the rules.

## Compensating reversal

A new posted journal that exactly swaps an original journal's debits and credits. The
original remains Posted; Reversed is a display relationship, not deletion or exclusion
from reports. V1 allows one full reversal per original, not partial reversals or chains.
Source-owned documents require owner-coordinated corrections.

## Posting line

An individual line within a journal entry, also called a **posting**. It identifies an
account, line number and an amount on either the debit or credit side, not both.
This noun is distinct from **posting** as the action that commits a document's effects.

## Posting

Committing a document's supported business effects through its posting operation. Invoice, customer-receipt and vendor-payment posting record accounting entries; stock posting records quantity movements. The exact effect depends on the document and operation.

Posting is not another word for saving or approval. Draft preparation and review/posting are separate business stages, not a database two-phase commit. Supported accounting posting commits the document and GL journal together atomically. Posting an invoice does not move cash. DERP retains posted documents; do not imply that they can be freely edited or cancelled.

Related: [Draft](#draft), [General Ledger](#general-ledger-gl). See [accounting flow](accounting-flow.md) and [stock operations](cli-stock.md).

## Preview

A read-only evaluation using the information available at that point in time. An operation preview explains business-rule results; it does not execute the operation, reserve resources or guarantee later success. Execution checks the rules again.

Related: [Decision graph](#decision-graph). See [decision graphs](decision-graphs.md).

## Receipt

A term that needs context. A **customer receipt** records money received from a customer. A **purchase receipt** records goods received against a purchase order. Neither should be labeled just “receipt” when both meanings are plausible.

A customer receipt records a payment already received, not a request to charge the customer. Recording saves a draft; posting commits the accounting entry. Assigning the posted receipt funds an order; applying it settles an invoice. These are separate steps. A fully funded order does not necessarily have settled invoices.

The in-app guide at `/order-to-cash/learn/customer-payments` explains these steps with a worked example.

Related: [Application](#application), [Shipment](#shipment). See [purchase to pay](purchase-to-pay.md) and [accounting flow](accounting-flow.md).

## Schedule

Planned quantities and dates for shipping or receiving. A schedule supports planning; it does not reserve stock or prove that goods have moved.

Related: [Fulfillment](#fulfillment), [Shipment](#shipment). See [fulfillment and planning](fulfillment-and-planning.md).

## Settlement

Reducing an invoice's outstanding balance through applications of posted receipts or payments. An invoice can be unsettled, partly settled or fully settled independently of physical shipping or receiving.

Related: [Application](#application), [Fulfillment](#fulfillment).

## Shipment

A record of goods sent against a sales order. DERP's sales shipment operation records the quantity movement through Stock. It does not itself post a customer invoice or record payment.

Related: [Fulfillment](#fulfillment), [Invoice](#invoice). See [fulfillment and planning](fulfillment-and-planning.md).


## Warehouse management system (WMS)

The subsystem that manages the work needed to execute physical warehouse transactions. Sales and Purchasing own commercial commitments; Stock owns posted quantities. WMS owns execution intent, assignments and confirmations. See [warehouse execution](warehouse-execution.md).

## Outbound shipment

A warehouse-owned plan and execution document for goods leaving one warehouse to satisfy one sales order. It can be prepared, picked and packed before dispatch. The posted Sales shipment remains separate immutable evidence that dispatch happened.

## Pick ticket

A durable request to retrieve allocated goods for an outbound shipment. Releasing, assigning and starting the ticket organize work; only a successful pick confirmation moves stock.

## Pick confirmation

A retained record of completed picking work. A pick transfers protected stock into staging; an unpick reverses that transfer; a short records unperformed work and returns its reservation to the order. A work shortage does not itself adjust physical stock.

## Outbound staging

A bin used to hold goods retrieved for dispatch. Staged goods remain on-hand and reserved until dispatch issues them from Stock.

## Carton

A labeled physical packing container with recorded shipment-line contents. Packing describes where goods are packed; it does not add stock or post another movement.

## Packing slip

A printable list of cartons and their recorded contents for an outbound shipment. Before dispatch it describes preparation, not proof of shipping, customer invoicing or carrier acceptance.


## Subsystem

A coherent area of ERP responsibility that can contain several modules with distinct authorities and database schemas. WMS groups Warehouse, Stock and WarehouseManagement; it does not merge their records or posting boundaries. See the [source map](../src/README.md).

## Module

An independently named assembly that owns a specific set of responsibilities. Subsystem membership describes where it belongs, not what it is authorized to do. A supporting module such as SalesOperations can coordinate multiple subsystems without belonging to one operational subsystem. Owner-contributed C# module definitions describe identity and public capabilities; registration never grants execution permissions. An unreviewed public surface is not a claim that a module has no operations. See [module management](module-management.md).

## Semantic dependency

A module owner's declared relationship to another module. This differs from an evaluated project-reference edge, a database relationship and an event-topology edge. DERP's module directory currently displays these C# declarations; offline structural auditing checks actual project references.

## Capability

A business ability, such as confirming a warehouse pick, supported by one or more application operations. A **business capability** is not a resource capability, UI capability, context capability or feature flag. See the [capability architecture](capability-architecture.md).

## Capability ID

A stable, globally unique business-capability key minted by its owning module. It identifies business intent, not an executable operation, route or permission. A capability may reuse an existing operation key as its ID when the meaning fits, but the relationship must still be explicit.

## Guided process

Optional learning guidance across business activities, documents and departments. It evaluates real business facts and may recommend a path, but does not own business status, posting rules or transaction boundaries. Standard ERP execution remains available without it. See [guided processes](guided-processes.md).

## Instructional region

An optional screen area for independently configured educational contributions. Empty or disabled instruction consumes no screen space; required validation, warnings and business controls belong in the normal ERP interface.

## Return to Refund (RTR)

The customer-return learning path from a return request through authorization, physical receipt/inspection/disposition, customer credit and credit application or cash refund. DERP currently provides conceptual lessons only; the corresponding return, credit and refund operations are unavailable. This is separate from supplier returns and from returning an order approval for correction.

## Return merchandise authorization (RMA)

Agreement about which previously shipped goods a customer may return. Authorization is not physical receipt, a financial credit or a refund. DERP does not yet implement RMA documents or over-return protections.

## Credit memo

A financial document that reduces an amount owed, distinct from receiving returned goods or paying cash back. Customer credit memos and over-credit protections remain unimplemented in DERP.

## Refund

Cash paid back to a customer, distinct from applying a credit against an open invoice or recording a merchandise return. Customer refund operations remain unimplemented in DERP.

## Learning session

An optional journey or navigation bookmark, not an authoritative business document status or operation receipt. Persistent learning sessions are not implemented yet.

## Operation

A specific application command or query, such as Confirm pick, with a registered contract and its own validation, authorization, concurrency and transaction rules. A business operation can implement part or all of a capability; an infrastructure operation need not implement one. Discovery does not execute either.

## Business process

A sequence of business activities toward an outcome, such as Order to Cash. It can span capabilities, modules and people without replacing their ownership or execution boundaries.

## Interface surface

A concrete entry point on a channel, such as an HTTP endpoint, CLI command, UI action or MCP tool. A UI navigation entry point is not a command binding.

## Exposure

The binding from an interface surface to a registered operation and the kind of access it offers. A declaration proposes a binding; verification checks the real adapter. Neither grants permission or proves readiness.

## Coverage

Verified exposures compared with the explicitly expected operation/interface pairs for an assessed scope. Unknown expectations are not missing exposures.

## Parity

Equivalent business behavior and safeguards across interfaces intended to support the same operation, not identical syntax or universal exposure.

## Attribution

The recorded association between an observed execution and its registered operation, capability if adopted, and originating interface or host. Unknown attribution is not guessed from the route or SQL.

## Traceability

The ability to follow explicit links between business intent, registered operations, interfaces, documentation and runtime evidence. A definition on its own is not runtime evidence.

## Capability reference

The read-only projection of module-owned business capabilities, registered operations and their explicit permission and event relationships. Host interface evidence is listed separately because installed adapters and inspection permissions vary. An empty relationship list means nothing has been declared for that relationship, not that the operation has no authorization or effects. See [capability discovery](capability-architecture.md#capability-reference-and-explorer).

## Integration event

An immutable versioned fact intended for durable module collaboration. DERP uses structured CloudEvents 1.0, native PostgreSQL transactional publication and at-least-once delivery; not event sourcing. Domain events may remain in-process; external contracts describe boundary facts, not an implemented external-effect adapter.

## Event causation and correlation

Causation names the actual parent event. Correlation groups a workflow but does not prove causality. Configured topology describes declared relationships; a bounded causal trace describes retained actual events.

## Delivery lease and dead letter

A token/owner/expiry-fenced claim, with a retained lifetime attempt. Lost ownership prevents committing handler effects. Exhausted/permanent failures become retained dead letters; an audited redrive adds a bounded budget without resetting history or enabling a paused subscription.

## Advisory Stock activity notice

Planning's deduplicated record of Stock activity for an existing item/warehouse proposal scope. Refresh observes only source transactions visible in its retained PostgreSQL snapshot. Notices never automatically refresh, buy or post; delivery can lag, so zero notices is not a complete freshness certification.

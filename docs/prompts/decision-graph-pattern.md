# Reusable prompt: explainable business operations

Use this when implementing or reviewing an ERP workflow in DERP. Copy the prompt below, fill in the task and mode, and provide it to the coding assistant. This is project guidance, not a Pi-specific extension or runtime workflow definition.

Reference: [decision-graph design guide](../decision-graphs.md).

---

## Prompt

Work in this repository and reinforce DERP's **explainable business operation / decision graph pattern**.

**Task:** <describe the feature, operation, module, or files>

**Mode:** <review only | implement scoped changes>

Read `AGENT.md`, `docs/decision-graphs.md`, and the relevant module READMEs first. For accounting integrations, also read `docs/accounting-flow.md` and/or `docs/purchase-to-pay.md`. Inspect the current code and tests rather than assuming Sales, Purchasing, or Stock are interchangeable. Preserve unrelated working-tree changes.

### Intent

A person must be able to see:

1. What paths and clear business verbs are available.
2. Why an operation is allowed, blocked, rejected, denied, or unknown.
3. What would happen against current facts, without performing effects.
4. What actually happened, using retained evidence and the historical definition.
5. Which downstream documents, applications, movements and journals came from this document.

Keep definition, current preview, recorded history and actual document lineage distinct. Do not confuse lifecycle state with fulfillment/receiving, billing or settlement progress.

### Implementation requirements

- Model intent-level verbs over module-owned documents. Do not implement business transitions as unrestricted CRUD or a generic `PATCH status`.
- Define stable decision IDs, business-readable labels, explicit branches and outcomes in typed code. **The same definition drives evaluation and graph export.** Do not maintain a second hand-written diagram that can drift from execution.
- Reuse the module's evaluation logic between inspection and execution. Separate authorization, loading bounded facts, pure decisions, effects, and atomic persistence. Do not mutate documents, reserve quantities, post journals or send messages inside a decision predicate.
- Make permission the first graph gate. Read permission permits inspection, not execution. A reader without command permission should receive a `denied` preview with later nodes `NotEvaluated`, without loading protected downstream facts. Without read permission, disclose no document/trace. Include linked-resource permissions where relevant, including on retries.
- Use `DERP.Abstractions.OperationPreview` for Sales/Purchasing inspection: resource ID, document version, evaluation time, operation, graph identity/version and evaluation. Include related document versions for multi-document previews. Inspection is advisory, not a grant or reservation; execution must authorize and evaluate again.
- Inspection queries must not reuse command `FOR UPDATE` / `FOR SHARE` row locks. Keep ordinary snapshot reads for previews, action discovery and lineage; retain the proven isolation and locking needed by actual commands.
- Distinguish business rejection from blocked state, denied permission and infrastructure failure. Do not convert dependency failure into an ordinary rejection or success. Preserve `Unknown` versus `NotEvaluated`. Accept only explicitly permitted terminal outcomes.
- Give successful outcomes business meaning (`received`, `prepared`, `posted`, `applied`, etc.), not just `ready`. A preview predicts that outcome; it does not claim execution occurred. Errors must identify the exact verb, not merely the module name.
- Stamp every new `DecisionEvaluation` with the graph ID and **the actual evaluated definition version**. Derive evidence metadata from that evaluation, never a constant or today's current graph lookup. When changing rules/branches/outcomes, bump the version and preserve the old definition for rendering historical traces. Never relabel old evidence or silently fall back to a current graph when an old version is unknown.
- Retain canonical requests, actor/time, outcomes, definition/version, document versions, trace and necessary evidence snapshots. Keep business writes and command receipts atomic. Preserve source-document links; do not recompute old decisions from today's master data. Be explicit about which failed attempts are retained versus returned/logged separately.
- Keep retry IDs stable, snapshot caller-owned collections before awaits/retries, canonicalize equivalent selections/decimal values, reject changed requests/actors for an existing ID, and retry whole transactions with fresh contexts. Do not retry only the failed save against stale tracked state.
- Preserve module ownership, precision, concurrency, uniqueness and posted immutability protections. Graphs do not replace entity invariants or database constraints. Derive balances/progress rather than maintaining competing status/balance fields.
- Check that allowed operations cannot strand documents. Exercise partial quantities, pennies, zero-value components, draft cancellation, competing commands and rounding residuals. In Purchasing, partial allocation of a valued receipt must both allocate and retain positive value; otherwise reject the split with a graph explanation to consolidate the remaining quantity. Do not silently round quantities or fabricate money to make a workflow close.
- Shared contracts belong in `DERP.Abstractions`. Reuse the pattern, not another module's business rules, tables, states or accounting assumptions. Avoid introducing a generic workflow engine, script designer, event bus or universal aggregate unless a separate demonstrated requirement justifies it.
- Keep transport exposure in the shared CLI/API conventions. A UI inspects and invokes commands; it must not orchestrate private graph nodes or choose mutations from an old preview.

### Verification

Add or update focused tests for:

- Each meaningful branch, including rejection, denial, blocked and unknown/not-evaluated states.
- Definition/export agreement and graph-version lookup, including preserved historical definitions.
- Common preview metadata, read-only permissions, secondary-resource permissions, no document writes/reservations and no command-lock waits during inspection.
- Agreement between preview and actual execution under unchanged facts; new execution still rechecks changed facts.
- Evidence uses the actual graph version and retains original facts after master-data changes.
- Idempotent retries, changed-request rejection, transaction rollback when evidence or downstream saves fail, and competing commands.
- Partial billing/receiving/settlement, cancellation and penny/zero-value residuals that could prevent completion.

Run relevant unit/integration tests when practical. Use only disposable databases for destructive test setup; do not apply deployment migrations to a configured database without authorization. Update the design/module docs when a rule, contract, version, boundary or limitation changes.

### Deliverable

In review mode, make no changes: report concrete findings with paths, impact and recommended tests, distinguishing defects from preferences.

In implementation mode, make focused changes, run checks, and summarize what changed, the verified behavior, touched paths and remaining limitations. Do not claim that graphical UI, HTTP exposure, approvals, reversals or other deferred work was implemented if it was not.

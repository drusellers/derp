# Ship configuration with an FDD

Use this checklist whenever implementing a feature that introduces business configuration, provider selection,
durable defaults/policy, posting-account selection or required setup data.

FDD guides setup, but it is not the everyday settings editor. For routine maintenance, add a purpose-built
screen using the same owner validation and configuration persistence; see [settings screens](../settings-screens.md).
Direct edits must not rewrite FDD history, and both paths must detect stale configuration snapshots.

## Required deliverables

- [ ] Identify the domain that owns each setting/master/prerequisite; do not move it into FunctionalDesign.
- [ ] Add/update a published Markdown questionnaire under `src/business-configuration/DERP.FunctionalDesign/Definitions/`.
- [ ] Ask business-readable questions, not unexplained implementation keys. Include guidance, options and examples.
- [ ] Give every question/option a stable ID and an explicit type: single, multiple, boolean, reference, essay or structured JSON.
- [ ] Distinguish unanswered, explicit no, zero, empty array, inactive branch, unsupported capability and incomplete data.
- [ ] Write **Mapping notes** explaining every answer's effect: exact supported key/field, typed reference,
      data prerequisite, recorded human decision, unsupported blocker, or intentionally no automatic change.
- [ ] Define prerequisites and conditions using earlier stable question IDs; never assume earlier answers imply data exists.
- [ ] Add/reuse compiled whitelisted binding/check code. Unknown bindings fail; never evaluate prose, scripts or arbitrary keys.
- [ ] For references, validate identity, active status, ownership/type and relevant cross-module invariants against current data.
- [ ] Make missing data actionable: supported loader/setup operation, required public keys/fields and an honest completion check.
- [ ] No credentials/plaintext secrets. Use future secret-store references, never secret answer values.
- [ ] Give essays an explicit human-review/disposition path. Do not infer tax rates, accounts or settings from prose.
- [ ] Show current values/source scope, proposed changes, effects and blockers in a reviewable plan.
- [ ] Revalidate on apply, enforce authorization, reject stale plans, preserve audit evidence and atomicity/idempotency.
- [ ] Keep prior definition/binding versions interpretable. Snapshot/hash definitions; do not silently upgrade answered interviews.
- [ ] Test Markdown import/export, invalid/duplicate inputs, conditional answers, missing/wrong data, stale/concurrent edits,
      permissions, unsupported choices and rollback. Add representative API/UI/CLI tests for new behavior.
- [ ] Document runtime override/reload/composition limits. “Database configured” is not “live runtime verified” or “production ready.”

## Question shape

Use ordinary Markdown for the question and notes, with a typed `fdd-question` JSON block, as in the published
[sales setup questionnaire](../../src/business-configuration/DERP.FunctionalDesign/Definitions/sales-tax-and-posting.md).
Bindings are stable handler IDs, not arbitrary configuration paths. Choice labels can change only through an
explicit definition version when their meaning changes; never reuse option IDs for different decisions.

For each question, reviewers should be able to answer:

1. What is the user deciding, and what context do they need?
2. Which answers are valid, and which ones are unsupported rather than implicitly substituted?
3. What exact setting or domain-owned data does each answer affect?
4. Does this change configuration, check prerequisites, or merely record reviewed intent?
5. What existing data/facts and permissions must be checked before claiming the plan is ready?
6. What happens to previous decisions, inactive answers and existing transactional documents?
7. How does the operator review the proposed effects, and how are stale/concurrent changes rejected?
8. What evidence remains explaining who chose what, against which question/binding version, and what actually applied?

The initial subsystem only applies the whitelisted sales/tax database settings and checks master-data prerequisites.
Adding a question alone cannot install a tax adapter, create a nonexistent feature flag, or authorize an arbitrary
import. Add a supported capability boundary and tests before declaring that action executable.

# Harmonize onboarding and functional design

## Direction

One setup journey, distinct records of responsibility:

- **Onboarding** tracks company discovery, requirements, work and explicit verification.
- **Functional design (FDD)** owns structured setup interviews, reviewed decisions and supported configuration application.
- **Owning modules/settings screens** maintain operational records and routine settings.

Use links and explicit handoffs rather than a second copy of the same questionnaire. This is a proposed integration direction, not an implemented combined workflow. The existing engines, authorization boundaries and retained definitions remain intact.

## What overlaps today

| Concern | Current behavior | Harmonization direction |
| --- | --- | --- |
| Discovery and rationale | Onboarding notes/decisions and FDD essays both retain context | Keep broad discovery in onboarding; retain the context needed to review a particular plan in its FDD. Link the interview instead of requiring transcription of every answer. |
| Setup questions | Both systems have typed answers and versioned definitions | Use FDD for questions with supported configuration mappings or structured setup-review semantics. Use onboarding questions for company requirements not already captured by an interview. Do not mechanically translate their different answer kinds. |
| Accounting periods | GL onboarding asks for a representative month plus year-wide review; accounting-periods FDD checks the year and retains policy | Keep one company review task with a clear handoff to the existing FDD. An FDD check can support the review but must not silently satisfy a task restricted to GL period evidence. |
| Chart and posting accounts | Onboarding requests chart-wide review; sales FDD checks particular posting roles | Keep these distinct: valid posting mappings and one active account do not prove the entire chart is appropriate. Avoid asking users to re-enter account mappings in onboarding. |
| People and responsibility | Onboarding has assignment; ERP roles/contacts FDD retains names/emails | Assignment is responsibility for work; interview contacts are retained decisions. Neither is IAM or a live contact directory. Do not infer assignment or permission from a contact answer. |
| Progress | Onboarding has required/optional items and explicit completion; FDD has answer/prerequisite/application outcomes | Show the two outcomes separately. Applied is not verified; onboarding completion is not production readiness. |
| Evidence | Onboarding can validate FDD interview/application-receipt references | Use the interview for ongoing work and an application receipt for a specific reviewed application. An interview reference alone does not establish that application occurred. |

## Existing seam and constraints

- Web already registers ownership-aware `FDD/interview` and `FDD/receipt` validators. Receipt links resolve through their owning interview, not a guessed URL.
- Onboarding's engine depends on shared contracts, not the FDD implementation. Keep host adapters at that seam.
- Only GL currently contributes the setup items examined here. Its chart and period tasks restrict references to their respective GL record kinds; the existence of an FDD validator does not make an FDD receipt acceptable for those tasks.
- An item currently retains one configuration reference. Do not replace required GL evidence merely to add a convenient FDD link. A future related-interview association should be distinct from required evidence, or introduced as a separately defined task.
- FDD interviews have no CompanyId. Local integration must retain the persisted database/company binding and owner authorization; no multi-company ownership claim follows from a link.
- Started onboarding instances and interviews retain their definitions. New relationships or changed evidence requirements need explicitly versioned definitions for new instances, not silent resynchronization.
- Linking, answering, applying, verifying and completing remain separate authorized commands. No automatic start/apply/verify on navigation and no cross-engine transaction implied by a link.

## First implementation slice (proposed)

Start with **accounting-period setup**, where the overlap is concrete and bounded:

1. Add a typed, versioned related-questionnaire hint to a new GL onboarding definition. Identify the supported FDD definition/version explicitly; do not infer relationships from titles or free text. Keep module code dependent only on shared contracts.
2. Let the Web host resolve that hint to a deliberate start-or-resume handoff. Starting creates no settings; resuming requires explicit selection of an authorized existing interview. Carry company binding and configuration scope checks through the handoff; do not select an interview solely by its questionnaire name.
3. Retain the selected interview association separately from the required GL period reference. Show the owning interview and its retained outcome without copying its answers into onboarding. Do not claim a past receipt proves current configuration.
4. Return to onboarding for explicit verification with rationale and existing dependency/reference checks. FDD apply never marks the onboarding item complete.
5. Preserve old onboarding snapshots and interviews unchanged. Do not rewrite published FDD questions just to change navigation.

Before implementation, settle the association cardinality and storage contract (an initial single related interview versus several attempts), the authorized selection UX, and how a changed/removed interview definition is displayed. Do not introduce a generic workflow framework to solve this handoff.

### Acceptance checks

- Existing instances render with their retained definitions and no invented associations.
- Unauthorized, wrong-company, unsupported-definition and ambiguous interview selections fail closed without information disclosure.
- Start/resume/navigation never applies configuration or changes onboarding status.
- Existing GL evidence restrictions remain enforced; interview progress and application outcomes cannot bypass verification.
- Stale versions/fingerprints, duplicate command retries and receipt rollback behavior retain their existing protections.
- Updating an interview does not rewrite onboarding history; completing onboarding does not freeze or rewrite FDD history.
- Links use meaningful labels and owner-resolved stable routes; help/navigation preserves unsaved input.

## Initial documentation pass

- [x] Establish common ownership and vocabulary in both subsystem guides and the glossary.
- [x] Record the concrete overlaps and proposed first integration slice here.
- [ ] Implement the versioned association/handoff after the storage and selection choices are settled.
- [ ] Add focused onboarding, FDD and Web integration tests for that handoff.

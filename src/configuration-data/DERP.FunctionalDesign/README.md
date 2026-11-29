# DERP.FunctionalDesign

Versioned configuration interviews: published Markdown questions → typed draft answers → prerequisite checks →
reviewed plan → explicit atomic application with retained evidence.

- Opening fiscal year: [accounting-periods v2](Definitions/accounting-periods-v2.md) checks the existing year and records reviewed opening-period policy. The explicit v23 starter creates/closes empty opening months; FDD never mutates periods. [Version 1](Definitions/accounting-periods.md) remains unchanged.
- Destination-scoped rates: [Definitions/simulated-tax-destinations.md](Definitions/simulated-tax-destinations.md) supplements the sales/tax interview without changing exemptions or posting accounts.
- Editable freight offerings: [Definitions/freight-carriers.md](Definitions/freight-carriers.md) configures demo carriers/levels/charges and an active default; retained simulated-freight v1 still covers origin/posting prerequisites.
- Current sales/tax questions: [Definitions/sales-tax-and-posting-v2.md](Definitions/sales-tax-and-posting-v2.md), including customer exemptions.
- [Sales/tax v1](Definitions/sales-tax-and-posting.md) and [exemption-only v1](Definitions/simulated-tax-exemptions.md) remain available; existing interviews are not upgraded.
- Persistence: `functional_design.sessions` and immutable `functional_design.operations`.
- No arbitrary scripts/keys, guessed essay configuration, implicit imports or module-owned master-data replacement.
- API/UI/CLI share the same workflow; apply migrations before use.

See [functional design](../../../docs/functional-design.md) for format, architecture, safeguards, examples and
[authoring requirements](../../../docs/prompts/functional-design-questionnaire.md) for every new configurable feature.

```bash
mise run test -- tests/DERP.FunctionalDesign.Tests
```

# DERP.FunctionalDesign

Versioned configuration interviews: published Markdown questions → typed draft answers → prerequisite checks →
reviewed plan → explicit atomic application with retained evidence.

- Source questions: [Definitions/sales-tax-and-posting.md](Definitions/sales-tax-and-posting.md).
- Persistence: `functional_design.sessions` and immutable `functional_design.operations`.
- No arbitrary scripts/keys, guessed essay configuration, implicit imports or module-owned master-data replacement.
- API/UI/CLI share the same workflow; apply migrations before use.

See [functional design](../../../docs/functional-design.md) for format, architecture, safeguards, examples and
[authoring requirements](../../../docs/prompts/functional-design-questionnaire.md) for every new configurable feature.

```bash
mise run test -- tests/DERP.FunctionalDesign.Tests
```

# LLM configuration

```fdd-definition
{"formatVersion":1,"id":"llm-configuration","version":2,"bindingVersion":1,"title":"LLM connection defaults"}
```

DERP supports configuration and explicit connection diagnostics, not automatic AI business decisions or
fallback. The settings screen offers provider-specific model IDs from models.dev and a manual,
billable test (one bounded request). FDD application never calls an LLM. Store connection details
on [LLM settings](/settings/llm). Never paste credentials into interview answers, notes or exports.

## default-provider
Which provider should future LLM features use by default?

**Mapping notes:** Writes only `Llm:DefaultProvider` in this interview's scope, using owner
validation in DERP.Llm. `none` records no default; `openai`, `kimi` and `jev` record connection
intent only. Jev is an OpenAI-compatible connection with an operator-supplied HTTPS API root.
No automatic AI feature is enabled by selecting a provider. No model names are invented.

**Prerequisites:** None for recording intent. Before any future runtime use, explicitly configure
model, API root and key in the settings screen, then explicitly Test connection if desired.
The test uses saved database values, not host overrides or unsaved edits. It is a point-in-time
connectivity check, not production certification. Public HTTPS port 443 only; internal endpoints
and redirects are blocked. Keys are never sent to models.dev.
Keys remain in the existing plaintext Configuration store, never in FDD plans or evidence.
Environment/CLI overrides and delayed reload can differ from database values.

```fdd-question
{"id":"default-provider","kind":"single","required":true,"binding":"llm-default-provider","options":[{"id":"none","label":"No default"},{"id":"openai","label":"OpenAI"},{"id":"kimi","label":"Kimi (Moonshot)"},{"id":"jev","label":"Jev (OpenAI-compatible)"}]}
```

## connection-review
Optionally record a non-secret rationale, intended use and remaining setup work.

**Mapping notes:** Retained intent only (`review-note`); no keys or connection details are mapped
from essays. An answered essay requires explicit review and rationale. Leave unanswered if unnecessary.
Routine key/model/API-root edits belong on the settings screen and do not rewrite retained interviews.

```fdd-question
{"id":"connection-review","kind":"essay","required":false,"binding":"review-note"}
```

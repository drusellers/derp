# LLM management policy

```fdd-definition
{"formatVersion":1,"id":"llm-configuration","version":3,"bindingVersion":1,"title":"LLM management policy and responsibilities"}
```

This interview records reviewed policy intent only. Configure actual connections, model approvals,
manual capability/price declarations and named profiles in [LLM management](/llm).
No answer here approves a model, creates a profile or changes the default System One.
No network or billable provider call is made by FDD review/application. Do not include API keys
in answers, notes or exports. Historical v1/v2 provider preferences are legacy values, not profile defaults.

## orchestration-intent

How do you intend to use System One and System Two?

System One is the frontline orchestrator. A profile may contain zero or more explicitly named
System Two specialists, including the same model at different supported reasoning efforts.
Delegation and general inference are not implemented in this increment.

**Mapping notes:** Decision-only `llm-policy-decision`; supported executable targets: none.
This does not activate delegation, certify capabilities or write configuration. Actual profile
selection requires approved text-output models and validated per-entry effort labels in management.

```fdd-question
{"id":"orchestration-intent","kind":"single","required":true,"binding":"llm-policy-decision","options":[{"id":"frontline-only","label":"System One only initially"},{"id":"frontline-and-specialists","label":"System One plus named System Two specialists for future delegation"}]}
```

## approval-ownership

Who reviews and maintains the approved models for this environment?

Record the responsible role and the process for reviewing endpoint changes, deprecation and
revocation. Revoking a model retains referencing profiles but makes them invalid; there is no
silent fallback. This is not an IAM permission grant.

**Mapping notes:** Reviewed `review-note` essay only; supported executable targets: none.
Explicit review rationale is required. Use [model management](/llm/models) for actual approvals.

```fdd-question
{"id":"approval-ownership","kind":"essay","required":true,"binding":"review-note"}
```

## custom-metadata-policy

Will operators need to approve custom models or override catalog metadata?

models.dev supplies provider-specific estimated USD prices per million tokens and capabilities.
Unknown prices are not free; tiers/additional dimensions must be reviewed. Jev models absent
from the catalog require manual text-output declarations. Supported effort labels must be
explicitly declared; reasoning support alone does not imply low/high support.

**Mapping notes:** Decision-only `llm-policy-decision`; supported executable targets: none.
No custom model or price override is created. Complete declarations and review provenance in
[model management](/llm/models); these are operator claims, not provider readiness checks.

```fdd-question
{"id":"custom-metadata-policy","kind":"single","required":true,"binding":"llm-policy-decision","options":[{"id":"catalog-first","label":"Prefer catalog metadata"},{"id":"reviewed-custom","label":"Allow explicitly reviewed custom models and manual overrides"}]}
```

## default-profile-intent

What should the default profile accomplish, and what specialist choices should it offer?

Record the business intent and rationale, not credentials or executable model expressions.
Multiple named profiles are environment-scoped. One explicit default profile determines the
default System One; the same approved model may serve either role. Every explicit effort must
be supported by the effective catalog/manual declarations.

**Mapping notes:** Reviewed `review-note` essay only; supported executable targets: none.
Use [profiles](/llm/profiles) to select exact approved models, create a valid profile and explicitly
set its environment default. This answer never becomes inferred executable configuration.

```fdd-question
{"id":"default-profile-intent","kind":"essay","required":true,"binding":"review-note"}
```

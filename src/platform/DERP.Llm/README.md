# DERP.Llm

First-class LLM management under **Setup → LLM management** (`/llm`). Owns PostgreSQL schema
`llm`: durable models.dev providers/models/prices, approved model policy, named System One/System
Two profiles and environment defaults. Supports OpenAI, Kimi and Jev connections.

- `LlmCatalogOperations.Refresh/Status`: explicit shared catalog publication; CLI `llm catalog refresh|status`.
- `LlmApprovalOperations`: environment/provider/endpoint/model approvals, custom capabilities,
  supported effort labels, optional price overrides and explicit paid saved-model diagnostics.
- `LlmProfileOperations.Save/SetDefault/Resolve`: one System One, multiple named System Two
  model/effort entries, consistent policy validation and structured failures without fallback.
- `LlmSettingsOperations.SaveConnections`: existing scoped plaintext endpoint/key configuration;
  blank keeps keys, explicit clear masks inherited keys, read DTOs expose only presence/source.
- `LlmHealthCheck` / `LlmHttpTransport`: one bounded paid test with connection-time public-IP
  enforcement, HTTPS 443 only, no redirects/cookies/proxies/retries and sanitized diagnostics.

The catalog contains provider-specific estimated USD rates per million tokens. Missing prices
are unknown. Source JSON retains additional/tiered dimensions; manual fields have explicit
provenance. Catalog presence is not approval, account access or readiness.

General inference, delegation, streaming, routing, billing ledgers and scheduled refresh remain
out of scope. Role labels belong to profiles, not inherent model classifications. The default
profile supplies the default System One. Revocation or endpoint/capability incompatibility makes
profiles invalid; historical selections remain visible.

Legacy provider/default-model configuration is not authoritative for profiles. No automatic
approval/default backfill. FDD v3 records decision-only intent; v1/v2 remain historical.
Web authorization is still permissive development authorization. Keys remain plaintext in the
central database by prior explicit policy. Protect database access/backups and do not expose
the development host publicly.

See [LLM management](../../../docs/llm-management.md) for setup, contracts, security and transition.
Tests: `dotnet test tests/DERP.Web.Tests --filter FullyQualifiedName~Llm`, CLI and migration suites.

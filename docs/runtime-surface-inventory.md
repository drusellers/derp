# Runtime surface inventory

Role names describe responsibility, not content type. This inventory accompanies `RuntimeSurfaceCharacterizationTests` and the split-host tests.

| Surface | Role |
| --- | --- |
| Razor Pages, MVC customer/master screens, static assets | ui |
| Screen/layout composition, widgets, workspaces, `/api/ui/*` JSON | ui |
| Business and platform `/api/*` except UI-specific adapters | api |
| OpenAPI and trusted-local Development MCP | api |
| `/api/antiforgery` | ui or api |
| Health probes | HTTP-capable host, optionally enabled separately for background hosts |
| Continuous native PostgreSQL event delivery | events |
| Quartz execution and schedule reconciliation | scheduler |
| Application/module registrations and durable publication | shared; no background execution implied |

## Rename audit

The Web project path is referenced by the solution, Web test project/factory, source-reading Web tests, CLI reference copying, module-catalog script tests, local-db helper and shell tests, stop-web helper, and documentation. Keep existing `DERP.Web.*` CLR namespaces and embedded CLI/glossary resource names intentionally; update filesystem/project references rather than globally replacing namespaces.

Worker has a separate-process integration test in `tests/DERP.Accounting.Tests/StockPlanningEventTests.cs`, using `WorkerApplication` assembly location. Move that test to the unified host with explicit `--roles events` before retiring Worker. Preserve explicit environment connection/configuration, deny-by-default consumer grants, no schema creation and bounded shutdown.

Current system log administration is an API adapter. The existing browser UI identity is explicitly local-development only. Splitting roles does not provide production authentication or tenancy.

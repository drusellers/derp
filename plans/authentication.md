# Local browser authentication

Status: **authentication foundation implemented** in the current working tree. See [operational documentation](../docs/authentication.md) and [completion evidence](../FINISH.md). Resource authorization remains a separately scoped unfinished design; this is not production access control.

## Context

Add authentication before designing authorization. Agreed behavior:

- DERP-managed username/password; operator-created accounts, no public signup.
- First launch presents a local-only browser setup screen to choose and confirm the initial `sa` password. Provision once; never reset on restart or reopen setup after account deletion.
- Operational pages and their APIs require login afterward.
- No remember-me. Sessions expire after 30 minutes idle or 8 hours absolute. Logout revokes the current session. Deactivated/deleted accounts or identities are rejected on the next request.
- No MFA, password recovery, account-management UI, external-provider integration, external API-client credentials, roles or permission redesign in this increment. `sa` is an application username, not a PostgreSQL login or magic authorization bypass. Initially it is the only account provisioned through the UI.
- Existing permissive business-operation adapters remain explicitly permissive for authenticated users. This is not production authorization.

## Approach

### DLL boundaries

Extend existing `DERP.IAM`; introduce no new DLL.

- `DERP.Abstractions`: existing `ICurrentUser`/`ICurrentActor`, with no HTTP/password/session implementation dependencies.
- `DERP.IAM`: credential verification, password policy, bootstrap, durable sessions, PostgreSQL persistence and transport-neutral results. Use Microsoft's password hasher rather than custom cryptography. Do not depend on ASP.NET HTTP types or host assemblies.
- Browser host: setup/login/logout UI, local network checks, antiforgery, rate limits, cookie authentication/Data Protection, browser redirects/API challenges, and current-user adapter.
- `DERP.Migrations`: deployment migration for IAM state.
- Business DLLs continue using shared identity contracts. Explicit event consumer principals retain precedence in background scopes; browser credentials do not become worker authority. CLI remains trusted direct-database tooling.

**Current host:** rebased onto main's unified host at `src/hosts/DERP.Host/DERP.Host.csproj`. Browser authentication must be registered only for the browser-serving runtime surface; CLI/background roles must retain their explicit service identities. Recheck runtime-role composition before implementation.

### Historical main recheck findings

Checked on main at `66e116c`; the working tree was clean. At that recheck this was a plan only. The findings below explain the implementation's preserved boundaries, not its current completion status.

- Registration is now split across `Runtime/RuntimeComposer.cs`, `Runtime/Ui/UiRuntimeRole.cs`, `Runtime/Api/ApiRuntimeRole.cs` and `Runtime/SharedApplicationServices.cs`; `Program.cs` only orchestrates the pipeline. Register shared cookie/session validation for either `ui` or `api`, but setup/login screens only for `ui`. Do not leave API-only instances on `DevWebActor` or anonymous business access. API-only instances should return 401 without redirecting to an unavailable login page; login requires a UI-serving instance. Cross-origin/split-host sign-in is not included in this increment.
- `SharedApplicationServices.cs` resolves scheduler identity first, then event identity, then request fallback. Preserve **both** service-principal branches, not just events, and replace only the browser/request fallback.
- `RuntimeComposer` already configures Data Protection application name `DERP`, optional `Runtime:DataProtection:KeyPath`, antiforgery header `X-CSRF-TOKEN`, and `/api/antiforgery`. Reuse these rather than create competing key rings/token endpoints.
- `Api/OperationHttpFilter.cs` already validates antiforgery for operations; inspect its coverage and retain it. Add protection only where uncovered.
- Runtime roles (`ui`, `api`, `scheduler`, `events`) are deployment capabilities, not user roles/permissions. Background-only and operational-health-only modes must not acquire browser dependencies.

### Bootstrap

- Canonical `/authentication/setup` page; login at `/authentication/login`; logout is an antiforgery-protected POST.
- Before setup, redirect browser operational requests to setup. Dru proposes a machine-readable unavailable response for APIs explaining that the engine must be initialized through the UI. Confirmed: return 503 Service Unavailable with application/problem+json, stable code `engine_setup_required`, and a setup path for same-host UI (omit links to unavailable UI in API-only mode). No automatic Retry-After: operator action, not elapsed time, resolves this state. After initialization, missing/invalid authentication returns 401 with `login_required`. Do not use 425 Too Early, which concerns replay risk for TLS early data. Fail closed on IAM/database errors with a distinct unavailable error; never interpret unavailable state as uninitialized.
- Setup GET and POST require a non-null actual loopback connection address and allowlisted local Host. Validate browser Origin against the actual local authority when supplied; reject cross-site fetches and enforce antiforgery on POST. Never accept forwarded headers as proof of locality. Remote setup is denied. Local-only does not distinguish different OS users or trusted local processes.
- Add a non-soft-deletable singleton bootstrap record. In one IAM transaction, acquire a transaction-scoped PostgreSQL advisory lock, recheck completion including soft-deleted history, then insert `sa`, its identity and completion record atomically. All competing requests recheck under the lock; only one succeeds.
- Do not silently adopt/reset an existing `sa` identity or reopen bootstrap for a previously initialized store. If legacy users exist without completion state, fail closed with an operator-facing diagnostic rather than overwriting credentials.
- Ask for password and confirmation; hash with `PasswordHasher<User>` from Microsoft.Extensions.Identity.Core. Minimum 15 characters, maximum 128, no composition rules, no trimming/truncation. Store an explicit supported algorithm identifier. Unknown algorithms fail closed; support framework rehash-needed results.
- Completing setup redirects to login; do not automatically sign in or log submitted credentials.

### Credentials and sessions

- Reuse local username normalization/lookup, but validate active and non-soft-deleted user and identity on login and every session validation.
- Generic invalid-credentials responses; perform a dummy hash verification for unknown accounts to reduce timing differences. Configure bounded login/setup request rate limiting with 429 behavior and no password logging. Do not use permanent account lockout in this increment.
- IAM owns session rows: cryptographically random opaque reference, user and identity IDs, creation time, last activity, absolute expiry and revocation time. Store a hash of the bearer reference, not the raw reference. Add indexes and referential integrity in IAM schema.
- Cookie contains the session reference in an ASP.NET-protected ticket, not a password or permission grant. Issue a fresh reference on every successful login.
- Use session cookies, HttpOnly, SameSite=Lax, Secure on HTTPS. Preserve plain HTTP only for explicitly loopback local development; require HTTPS for non-loopback browser use. Data Protection uses framework key management and a stable application name; document key persistence requirements and that key loss forces login.
- Each authenticated HTTP request validates the session against IAM and atomically checks/touches activity using server-controlled time. Enforce both timeout bounds regardless of cookie renewal. Database failure rejects access. Inject TimeProvider for deterministic lifecycle tests.
- Logout revokes the server row and clears the cookie; copied old cookies must fail afterward.
- Host maps verified user UUID to ICurrentUser and a stable audit ActorId. Never use submitted username/headers as audit authority. Unauthenticated requests have no fabricated authenticated identity.

### HTTP boundaries

- Confirmed project direction: all HTTP error responses use RFC 9457 Problem Details (`application/problem+json`), extending beyond authentication to existing and future APIs. Use standard `type`, `title`, `status`, `detail` and optional `instance` members, plus stable machine-readable `code` extensions where useful. Use stable documented problem types; omit sensitive/internal details. Browser pages may render human-friendly errors, but their underlying API errors follow this contract. Validation errors use the same envelope with structured field-error extensions. Reuse ASP.NET Core Problem Details infrastructure; broad remediation of existing endpoints is a separate follow-up, not implied complete by this authentication increment.
- Confirmed lifecycle distinction: operational APIs return 503 with `engine_setup_required` until first-run setup completes; afterward unauthenticated access returns 401 with `login_required`. Both follow RFC 9457. Keep liveness independent of initialization; expose initialization as readiness failure without treating it as process failure. Distinguish database outages from setup-required state.

- Install authentication before screen execution/business access. Require authenticated users by default for operational Razor/MVC/API endpoints; anonymous exceptions are explicit and narrow: setup/login, generic error handling, static assets and existing health probes with no expanded sensitive output.
- API challenges return 401, not HTML redirects; browser GET challenges redirect with a validated local return URL. Do not replay unauthenticated state-changing requests after login.
- Preserve existing antiforgery controls and add cookie-authenticated API write protection where missing; update same-origin clients to submit tokens. Audit all write endpoints rather than assuming Razor coverage protects JSON APIs.
- Keep `/mcp` as a separate trusted-local non-browser Development boundary, not a browser-cookie bypass. Before bootstrap completes, deny MCP business access; afterward preserve its existing explicit transport restrictions and document its trusted-local status.

## Files to modify

Existing critical files:

- `src/platform/DERP.IAM/DERP.IAM.csproj`: framework hashing dependency.
- `src/platform/DERP.IAM/EntityFramework/IamDbContext.cs` and `IamServiceCollectionExtensions.cs`: new state and service registration.
- `src/platform/DERP.IAM/Entities/`, `EntityFramework/`, and new `Authentication/`, `Bootstrap/`, `Sessions/` folders: IAM-owned implementations and mappings.
- `src/platform/DERP.IAM/IAMModule.cs`, `IAMPublicSurface.cs`, `IAMResources.cs`, `README.md`: accurate module metadata and documentation; no invented permission grants.
- `src/hosts/DERP.Host/DERP.Host.csproj`, `Program.cs`: direct IAM reference and middleware ordering.
- `src/hosts/DERP.Host/Runtime/RuntimeComposer.cs`, `Ui/UiRuntimeRole.cs`, `Api/ApiRuntimeRole.cs`, `SharedApplicationServices.cs`: role-scoped registration, endpoint requirements and request identity fallback preserving scheduler/event principals.
- New `src/hosts/DERP.Host/Authentication/` adapters and `Pages/Authentication/` pages; shared layout for current-user/logout affordance.
- Existing API write adapters and browser request helpers only where needed for antiforgery coverage.
- `src/hosts/DERP.Migrations/Migrations/IAM/`: additive reviewed migration and snapshot, following existing deployment tooling.
- `tests/DERP.IAM.Tests/`, `tests/DERP.Web.Tests/`, `src/hosts/DERP.Host/ClientApp/browser-tests/`: coverage and explicit authenticated test fixtures.
- `README.md`, `src/hosts/DERP.Host/README.md`, `docs/web-routes.md`: setup/login flow, session policy, separate MCP/CLI boundaries and authorization caveat.

## Reuse

- `User`, `Identity`, `ILocalIdentityStore`, `LocalIdentityStore`: stable internal UUID, provider/subject split, normalized local lookup; extend rather than build another user store. Existing low-level store accepts prehashed passwords; public bootstrap services own policy and hashing.
- Existing `IamDbContext`, `AddDerpIam` and IAM migration history.
- `ICurrentUser`/`ICurrentActor` from `DERP.Abstractions`.
- Host's existing loopback/Host restrictions for MCP as a pattern, tightened to reject missing peer addresses for bootstrap.
- Host's existing EventExecutionIdentity principal precedence, antiforgery conventions, health checks and machine-readable exception handling.
- Existing PostgreSQL IAM integration tests and Web/browser fixtures. Test authentication must be explicit, not an environment-wide production bypass.

## Steps

- [x] Recheck checkout/project boundaries and inventory API writes, MCP boundary and test fixtures.
- [x] Implement IAM bootstrap/session entities, PostgreSQL constraints, mappings and additive deployment migration.
- [x] Implement patched framework hashing, credential verification, atomic bootstrap and lifecycle services with unit/PostgreSQL tests.
- [x] Add host cookie adapter, current-user mapping, explicit authentication requirements and anonymous exceptions.
- [x] Add local-only setup/login/logout UI, rate limits and antiforgery protections, preserving error and health behavior.
- [x] Replace web-dev audit identity for authenticated browser requests while retaining scheduler/event identity precedence.
- [x] Update affected tests/clients for explicit test identity or real login and CSRF without a runtime bypass switch.
- [x] Run focused tests, migration checks, real-browser verification and relevant architecture checks; document limitations. See FINISH for exact runs and the aborted all-in-one Web attempt.
- [ ] Complete remaining full Web regression through the existing bounded-batch runner; the single-process attempt is not a passing suite.
- [ ] Separately design/enforce resource policies and audit direct reads/writes before non-local deployment. Do not infer permission grants from successful login.

## Verification

- Unit tests: supported hashes/rehashing, no password normalization, invalid credentials, policy and generic errors, timeout boundaries with controlled time.
- PostgreSQL tests: apply reviewed migrations; first setup, simultaneous setup requests with exactly one winner, rollback, restart preservation, legacy/conflicting IAM state, and no reopening after soft deletion. Verify raw passwords and bearer session references are not stored.
- Session tests: successful/failed login, session rotation, idle/absolute expiry, logout replay rejection, account/identity deactivation or soft deletion, unknown algorithms, missing/revoked sessions and database outage fail closed.
- HTTP tests: direct protected page/API access before and after setup; RFC 9457 content type/envelope, 503 setup-required versus 401 login-required, browser redirects, readiness versus liveness behavior, validated return URLs, denied remote/missing-peer/spoofed-forwarded setup, Host/Origin rejection, antiforgery on setup/login/logout/API writes, rate-limit 429 and narrowly scoped anonymous health/static/error routes.
- Browser: fresh database → choose/confirm sa password → login → operational screen → write audited to UUID → logout → protected page denied. Restart and log in with unchanged credentials. Verify cookie attributes and timeout behavior.
- Regression: existing domain validations, concurrent edits, posted-document protection and event worker principal separation. Preserve local MCP restrictions; browser cookies cannot turn browser calls into trusted MCP clients.
- Run `dotnet test tests/DERP.IAM.Tests/DERP.IAM.Tests.csproj` and `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj` against dedicated test databases after inspecting existing test setup. Use existing migration/browser/architecture commands rather than inventing scripts. Do not run database-resetting tests against the working ERP database.

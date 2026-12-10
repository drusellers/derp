# Authentication foundation

## Context

Explore authentication for DERP as a foundation for later authorization. Roles, permissions, membership policies and authorization redesign are out of scope.

### Findings

- `DERP.IAM` already owns users and authentication identities in PostgreSQL schema `IAM`. A user can have multiple provider/subject identities.
- `ILocalIdentityStore` creates and looks up local identities; callers supply password hashes. This persistence capability alone is not a login/session implementation.
- `src/hosts/DERP.Web/Program.cs` deliberately uses `DevWebActor` and a permissive local workflow authorizer. Background execution explicitly uses its own consumer principal and must remain separate from browser identity.
- The CLI is a trusted direct-database administration host; its audit actor is not authentication.
- Shared standard-work auth notes describe another application's Clerk design, not a DERP requirement. DERP's existing .NET/IAM architecture takes precedence.

## Approach

Confirmed direction: discuss concepts and tradeoffs before committing to implementation; focus on DERP-managed username/password authentication for the Web browser only. Accounts are operator-created, with no public signup. Dru wants the app to ask for an `sa` password on boot and create the initial `sa` user. Confirmed: the prompt is a browser first-run setup screen, shown only before initial provisioning. Subsequent boots use the existing account. After setup, operational pages and their APIs require authentication. CLI, external API-client credentials and worker authentication are not part of this first exploration.

Recommended conceptual flow: local credentials → framework password verification → browser session cookie → stable internal user ID → `ICurrentUser`/audit actor. Use established ASP.NET Core security components rather than inventing password cryptography or cookie formats. The choice between full ASP.NET Core Identity integration and a smaller composition over existing IAM persistence remains open.

Preserve the separation between authenticated identity and permission decisions. Existing permissive operation adapters must not be described as production authorization merely because login exists.

### Additional findings

- `User` already carries stable UUID, username, display name, optional email and active status.
- `Identity` already carries provider/subject, password hash/algorithm, active status and last-authenticated timestamp.
- `LocalIdentityStore.FindIdentityAsync` normalizes the username and requires active identity and user; it does not verify a password or issue a session.
- `ICurrentUser` already exposes `UserId`, names and `IsAuthenticated`, and extends the audit actor contract. `DevWebActor` currently supplies only the fixed audit label.

### Concepts to resolve

- Provisioning is how an account becomes available; authentication is how its holder proves identity.
- Password verification proves identity at sign-in; the browser session carries that proof across subsequent requests without resending the password.
- Session expiry, logout and revocation determine how long that proof is trusted. Account deactivation must have a defined effect on existing sessions.
- A login gate can require a known user without introducing roles, but all admitted users would still share the existing permissive business access.

## Proposed DLL boundaries

Recommendation under discussion: extend the existing `DERP.IAM` platform DLL; do not introduce a separate authentication DLL for this increment.

- `DERP.Abstractions`: retain the host-neutral `ICurrentUser`/`ICurrentActor` contracts. No password/login DTOs, cookies or HTTP context here.
- `DERP.IAM`: own users, credentials, password verification/policy using framework components, atomic first-run provisioning, durable bootstrap completion and transport-neutral session lifecycle/validation. Persist IAM-owned state in `IAM`. No dependency on a host, Razor or `HttpContext`.
- `DERP.Host`: own setup/login/logout pages, loopback/Host/Origin checks, antiforgery, cookie middleware/Data Protection, HTTP challenge behavior, and request-scoped mapping into `ICurrentUser`. Call IAM services rather than directly implementing credential logic.
- `DERP.Migrations`: own deployment migrations for IAM-owned new tables/columns.
- `DERP.ApplicationComposition`: reusable service registration only where needed; do not enable browser authentication for worker or CLI scopes implicitly.
- Business/operation DLLs consume shared current-user/actor contracts, never password/session implementations. Background event principals retain precedence in their own scopes.

Working-tree note: the host is being renamed/reorganized concurrently. Current code is at `src/hosts/DERP.Host/DERP.Host.csproj` (assembly `derp-host`, CLR root namespace still `DERP.Web`); earlier findings referenced its former `DERP.Web` path. Recheck current host/runtime boundaries before implementation.

## Files to modify

Critical areas (exact new filenames pending agreement):

- `src/platform/DERP.IAM/`: authentication/bootstrap/session services, persistence and DI; module metadata/README updates.
- `src/hosts/DERP.Host/`: authentication HTTP adapters, pages and explicit web-role registration in the current runtime composition.
- `src/hosts/DERP.Migrations/`: reviewed IAM migration and snapshot.
- `tests/DERP.IAM.Tests/` and `tests/DERP.Web.Tests/`: domain/database and browser/HTTP lifecycle coverage.

## Reuse

- `src/platform/DERP.IAM/`: existing user/identity model and local identity store.
- `src/platform/DERP.Abstractions/`: shared current-actor/current-user contracts.
- `src/hosts/DERP.Web/Program.cs`: host identity composition and explicit event-principal separation.

## Steps

- [x] Agree on local credentials, browser-only scope, operator-created accounts, browser first-run `sa` provisioning and mandatory login afterward.
- [ ] Inspect existing IAM implementations, host composition and tests for reuse.
- [ ] Define credential validation, session lifecycle and current-user resolution.
- [ ] Identify precise implementation files and verification cases.

## Verification

Cover successful/failed login, logout, expired sessions, unauthenticated browser/API behavior, trustworthy audit identity and separation from worker identities. Exact checks depend on the chosen approach.

## Open decisions

- Confirmed: first-run setup is local-only. Enforce the actual connection's loopback address, validate Host/Origin, use antiforgery protection, and do not trust forwarded headers to establish bootstrap eligibility. Remote setup tokens are deferred. Local-only is a deployment/network boundary, not proof of a particular OS user; other local users/processes may still reach the setup endpoint.
- Durable bootstrap completion must survive user soft deletion. Existing active-only unique indexes prevent duplicate active usernames/subjects, but are not a permanent initialization marker. Provision the user, identity and bootstrap marker atomically under a PostgreSQL concurrency boundary; concurrent setup submissions must have exactly one winner.
- Define `sa` as a DERP application user, not a PostgreSQL login or an authorization bypass; permissions remain deferred.
- Determine how later operator-created accounts are provisioned; until authorization exists, avoid treating any authenticated user as an account administrator by implication. Consider deferring account-management UI in the first increment.
- Require login for the operational app versus an initial optional sign-in demonstration.
- Confirmed session behavior: no remember-me, 30-minute idle timeout, 8-hour absolute limit, logout ends current session, disabled accounts invalidate sessions on the next request. Recovery, MFA and account-management UI are deferred. Define server-side session persistence and cookie integration details to satisfy these semantics.
- Appropriate framework integration depth and first-increment recovery/MFA scope.

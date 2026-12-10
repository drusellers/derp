# Local browser authentication

DERP now requires a local username/password session for operational browser and HTTP API access.
This is an **authentication foundation, not production resource authorization**. Every authenticated
person currently retains the workbench's permissive business-operation access. Work as, layouts,
runtime deployment roles and the username `sa` grant no special security authority.

## Deployment and first use

1. Review/apply the additive IAM migration through `DERP.Migrations`; the host never migrates or seeds.
2. Start a UI-serving instance. On a direct loopback connection with Host `localhost`, `127.0.0.1`
   or `[::1]`, open `/authentication/setup`.
3. Choose and confirm the initial application `sa` password (15–128 characters, spaces retained,
   no composition rules). It is not a PostgreSQL account. No default password is shipped.
4. Setup redirects to `/authentication/login`, without automatically signing in.
5. Sign in; writes are audited with the verified user's stable UUID. Sign out uses a CSRF-protected POST.

Setup requires the actual peer address and local authority, matching Origin when provided, and no
cross-site fetch. Missing/remote peers, rebinding Hosts and spoofed forwarded headers cannot prove
locality. HTTP is supported only in direct-loopback Development; other browser/request deployments
require actual HTTPS. This increment does not configure reverse-proxy trust or cross-host sign-in.

The immutable singleton bootstrap record, initial user and local identity commit together under a
PostgreSQL advisory lock and IAM table fence. Concurrent setup has one winner. Restart, deactivation
and soft deletion never reopen setup. Existing IAM history without a completion record fails closed
with `authentication_legacy_conflict`: review that history and plan an explicit operator migration.
There is no implicit adoption, password reset, database reset or deletion-as-recovery workflow.

## Credentials and sessions

IAM uses Microsoft's patched `PasswordHasher<User>` implementation with an explicit supported
algorithm identifier. Passwords are never trimmed/truncated. Unknown/corrupt hashes fail closed;
framework rehash-needed results upgrade the hash on successful login. Unknown accounts receive a
dummy verification and the same invalid-credentials response. Setup/login POSTs have bounded per-peer
rate limits (5/10 per minute, respectively); there is no permanent account lockout.

Each login creates a fresh cryptographically random reference. Only its SHA-256 hash is stored in
`IAM.authentication_sessions`. The browser session cookie contains the opaque reference in a Data
Protection-protected authentication ticket, not a password or permission grant. It is HttpOnly,
SameSite=Lax, Secure on HTTPS, with no remember-me/persistent-cookie option.

Every operational authenticated request rechecks the durable session and active, non-deleted user
and identity; it atomically checks/touches activity. Expiry is **30 minutes idle or 8 hours absolute**,
with the exact boundary expired. Logout revokes the row, so copied cookies fail afterward.
Storage failure denies access without interpreting an outage as an uninitialized engine.

Data Protection retains application name `DERP` and the existing optional
`Runtime:DataProtection:KeyPath`. Persist/protect that key directory across restarts/deployments when
sessions must survive; key loss forces login. Never commit key rings, credential material or browser
storage-state artifacts. There is no session-administration, account-management, public signup,
password recovery, MFA or external identity-provider UI in this increment.

## Request and service boundaries

- Authentication runs before screen execution and business access, including direct page/controller
  and API adapters. Anonymous exceptions are exact authentication pages, generic error handling,
  actual static assets and existing health routes, not broad operational path exclusions.
- Before bootstrap, operational APIs return **503** `engine_setup_required`; afterward missing or
  invalid authentication returns **401** `login_required`. API-only instances never redirect to
  nonexistent login/setup pages. A UI-serving instance is required to initialize/sign in.
- IAM/database outages return **503** `authentication_unavailable`, separately from setup state.
  These errors and authentication/CSRF/rate-limit failures use RFC 9457 `application/problem+json`,
  matching HTTP/status members, stable `urn:derp:problem:<code>` types and `code` extensions.
- Browser GETs redirect to setup/login. Return URLs must be local. Unauthenticated writes are not
  replayed after login. Login/setup/logout retain Razor antiforgery; all cookie-authenticated API
  writes also require the existing `/api/antiforgery` token in `X-CSRF-TOKEN`.
- Liveness remains independent of IAM availability/setup. Readiness includes initialization/storage.
- Scheduler execution identity, then event execution identity, retain precedence over request
  identity. Background-only and health-only roles do not register browser authentication.
- CLI remains trusted direct-database tooling. Development MCP remains a separate actual-loopback,
  allowlisted-Host, non-browser boundary; it is denied before bootstrap, and browser cookies/Origin
  cannot confer MCP access. Its explicit `trusted-local-mcp` audit identity is not a browser user.

Broad RFC 9457 remediation of older APIs and fail-closed per-resource policies remain separate work.
Before any non-local use, design those policies and audit direct module reads/writes as well as
operation boundaries under restrictive authorizers. Hidden widgets/navigation are never security.

## Verification and fixtures

New IAM tests use uniquely named migrated disposable databases. Existing IAM regression tests run
through `mise run test -- tests/DERP.IAM.Tests`, which isolates their legacy fixed-name fixtures.
HTTP authentication tests opt out of the shared Web fixture's explicit test identity and exercise
real IAM, cookie and antiforgery behavior. Test adapters live only in the test assembly; there is no
runtime configuration switch bypassing authentication.

Playwright's guarded disposable-database runner performs real setup/login and stores an ignored,
per-lane session state. Manual browser contexts explicitly inherit that state; authentication tests
start empty. It never resets an existing password. See [browser testing](browser-testing.md).

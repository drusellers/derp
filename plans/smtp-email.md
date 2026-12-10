# SMTP email delivery

## Context

Implement FINISH.md item 9: real SMTP delivery through the existing email module, including TLS, configuration-managed credentials, bounded timeouts/cancellation and failure tests. Document a future transactional-email HTTP API adapter without implementing or selecting a vendor now. Never silently fall back to null/filesystem after a delivery failure.

## Approach

Extend DERP.Email and IEmailSender; use MailKit alongside existing MimeKit, sharing existing MIME validation/construction rather than creating a second message model. Keep immediate-send semantics; SMTP server acceptance is not proof of inbox delivery. Automatic retries/outbox and provider API integration are out of scope.

Confirmed user direction: maintain SMTP settings in DERP.Configuration through the Email settings screen, including user-entered connection/authentication data and an explicit test-email action. Do not require environment-variable password references as the primary UX.

Store host, port, TLS mode, authentication mode, username, password, default test sender and bounded timeout in the existing global/environment configuration model. Support mandatory STARTTLS or implicit TLS, and optional unauthenticated TLS relays. Password input is write-only: blank preserves, explicit clear removes, reads return presence/source only. Follow the existing FedEx credential maintenance pattern, concurrency token and auditing. Raw passwords must never appear in settings snapshots, redisplayed form values, errors or FDD interviews/exports.

Confirmed: use the existing plaintext PostgreSQL configuration storage for this increment, matching current credential handling. Do not claim encrypted settings. Track a separate DERP.Configuration follow-up for encrypted sensitive values, key custody/rotation, backup/recovery and migration of existing secrets; retain write-only UI/redaction now.

Add separate Save and Send test email actions. Testing uses the saved target environment configuration read fresh (not the potentially stale options cache), with effective deployment overrides applied and their sources visible without exposing credentials. Require configuration read/write authorization, antiforgery, a bounded explicit recipient and a fixed test message; rate-limit the action. Sending is deliberate and never part of save/FDD application or a retryable database transaction. Report server acceptance, not inbox delivery, and sanitize failures; HTTP API error responses follow RFC 9457. Preserve cancellation and avoid automatic retries on ambiguous outcomes.

### Initial findings

- EmailSenders.cs already captures one IOptionsMonitor value per send and rejects unavailable providers. Preserve configuration reload semantics.
- FileSystemEmailSender currently owns MIME construction and validates recipients/headers; extract a shared internal builder for filesystem and SMTP.
- EmailOptions currently supports only null/filesystem; settings and FDD explicitly reject SMTP.
- Existing email, Web-settings and FDD test projects can cover the integration.

## Files to modify

- src/platform/DERP.Email/: options, configured sender, new SMTP adapter/shared MIME builder, settings operations and README/project references.
- src/hosts/DERP.Host/Pages/Settings/: email settings page and handler.
- src/business-configuration/DERP.FunctionalDesign/DesignPlanning.cs and Definitions/email-sending.md.
- tests/DERP.Email.Tests/, tests/DERP.Web.Tests/EmailSettingsWebTests.cs, tests/DERP.FunctionalDesign.Tests/EmailDesignTests.cs.
- FINISH.md and TODO.md: completion evidence and future transactional-email API note.

## Reuse

- IEmailSender/EmailMessage, MimeKit, ConfiguredEmailSender and existing options reload binding.
- Existing owner settings validation, configuration persistence and reviewed FDD application.
- FedExSettingsOperations: existing write-only credential input, preserve/clear behavior, presence/source snapshots and optimistic concurrency. DERP.Configuration currently documents plaintext storage; no secret-reference subsystem was found.

## Steps

- [x] Inspect settings/configuration conventions and agree on configuration-managed credential entry with current plaintext storage.
- [x] Inspect remaining settings/FDD/test fixtures and reuse their concurrency and authorization patterns.
- [x] Define mandatory STARTTLS/implicit TLS, optional username/password authentication and bounded connection/overall-send timeouts.
- [x] Add SMTP adapter and shared MIME construction, preserving null/filesystem behavior.
- [x] Enable owner settings and reviewed FDD mappings only with working SMTP validation.
- [x] Add deterministic transport/TLS/failure/cancellation/configuration tests.
- [x] Document operation, acceptance semantics and future transactional-email API adapter; record verification in FINISH.md.

## Verification

Test null/filesystem regression; SMTP success, certificate failure, authentication/rejection/network failure, timeout and cancellation, missing credentials, configuration reload and no fallback. Exercise settings/FDD round trips without exposing credentials; verify the confirmed storage policy. Test explicit sends against freshly saved settings, override visibility, denied/CSRF/rate-limited sends, password preserve/clear behavior, sanitized failures and SMTP acceptance messaging. Use a controlled local SMTP test endpoint, never real recipients.

### Implementation verification

Passed: 17 email tests (controlled local TLS SMTP), all 114 FDD tests, 13 Web email-settings tests (disposable PostgreSQL databases), all 17 module-management tests and 22 runtime-role/module-settings Web tests. Host builds with pre-existing nullable warnings. `git diff --check` is clean; the email project's direct/transitive dependency vulnerability query returned no advisories. No real provider credentials, production recipients, application-database mutations or browser walkthrough were used. No schema migration is needed: SMTP uses existing configuration entries.

## Agreed defaults and deferred work

- SMTP port defaults to 587 with required STARTTLS; implicit TLS is available explicitly (typically port 465). Never downgrade to plaintext or disable certificate validation.
- Set bounded timeouts with a 30-second default and owner-validated 1–120 second range. Propagate cancellation through connection, authentication and send.
- Missing credentials with username/password authentication fail validation; unauthenticated TLS relays are an explicit mode, not a fallback.
- FDD records only non-secret settings and credential prerequisites. Version the definition for new SMTP questions, preserve historical interviews and never test-send during reviewed application.
- Tests use controlled local SMTP endpoints/test certificates, never a production SMTP account; do not weaken production TLS checks for tests.
- Encrypted sensitive settings and a future transactional-email HTTP API adapter are documented separately in TODO.md. Neither is required for this increment.

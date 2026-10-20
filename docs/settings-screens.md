# Purpose-built settings screens

**Configuration is storage; typed feature screens are the everyday user interface.**
FDD is guided onboarding and retained decision history, not the only way to edit settings.

Email is the first example: `/settings/email`, linked from navigation and Home.

## Pattern

1. Keep technical values in DERP.Configuration; no host appsettings additions or feature-specific settings tables.
2. Own the key names, supported options and validation in the capability (`DERP.Email.EmailOptions` here).
   Runtime consumption, FDD mappings and the screen reuse these rules; none invent arbitrary keys or adapters.
3. Put database maintenance behind a typed capability boundary (`EmailSettingsOperations`).
   Razor is a thin adapter, not an EF/key-value editor. Persist through `DerpConfigurationStore.SetManyAsync`,
   the same storage boundary used by FDD application.
4. Authorize reads/writes independently, use the current audit actor, preserve metadata and unrelated keys,
   and commit related values atomically. Restore inactive/deleted target entries deliberately rather than duplicating them.
5. Show the target scope, inherited/default sources and host override/reload limitations. Email edits the running host's
   environment scope, determined server-side, not a posted scope. It does not remove overrides or modify global settings.
6. Bind saves to a fresh database snapshot (including inherited values, missing rows and inactive/deleted rows).
   Serializable whole-attempt retries handle database races; stale forms stay stale and require a reload.
   An unchanged scoped value is not rewritten. These are audited settings edits, not immutable workflow receipts.
7. Preserve antiforgery, encoded output, validation feedback and disabled operator-profile autocomplete.
   Link the screen visibly; use business-readable labels rather than making operators know configuration keys.
8. Keep FDD coverage for configurable behavior. New direct edits do not rewrite interview decisions/history;
   re-preview the interview to see drift. FDD apply and direct edits invalidate one another's stale review snapshots.

Do not build a generic schema-driven settings UI or route everyday edits through hidden FDD interviews.
Share actual owner validation and configuration persistence instead.

## Email behavior

- Do nothing: `Email:Provider=null` (literal string); deliberately discards email.
- Save files: `Email:Provider=filesystem` plus an explicit absolute `Email:Directory`.
- Switching to Do nothing preserves the previous directory, ignoring the inactive submitted field.
- SMTP is visible but disabled; forged submissions are rejected.
- Save does not create directories, send test email or claim delivery readiness.
- The page shows both current database-resolved values/sources and the running host's loaded configuration.
  A saved database value can be overridden or not yet reloaded. No auto-send or automatic filesystem probes.
- Configuration writes carry common audit/concurrency fields. FDD history is not a full settings-edit history.

Tests cover antiforgery, invalid input/unsupported adapters, scope/metadata preservation, permissions,
inherited-value concurrency, stale saves and interoperability with FDD plans.

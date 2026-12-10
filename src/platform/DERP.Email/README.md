# DERP.Email

Shared immediate email infrastructure. Consumers depend on `DERP.Abstractions.IEmailSender` and
`EmailMessage`; composition roots reference `DERP.Email`.

- `null`: deliberately discard; no files or network. Safe default when no provider is configured.
- `filesystem`: create one complete MIME `.eml` file per send, with unique generated filenames,
  UTF-8 subject/plain text/optional HTML, From, To, Date and Message-ID.
- `smtp`: immediate MailKit SMTP submission with required STARTTLS or implicit TLS, platform certificate validation,
  optional username/password authentication and a bounded overall deadline. Unknown/invalid providers and SMTP failures
  propagate; never silently fall back to discarded or local email.

## Settings screen

Open **Email settings** in navigation or visit `/settings/email` for everyday maintenance. Choose a provider
and an absolute output directory or SMTP connection settings without editing keys or creating an FDD interview. The page edits the host's
environment scope, shows inherited sources/loaded runtime values, and rejects stale saves. Writes are authorized,
audited and atomic through `EmailSettingsOperations`; FDD and runtime reuse `EmailOptions` validation and key names.
No directory or test email is created by saving. Disabling email preserves the existing directory and SMTP settings.
SMTP password input is write-only: blank preserves the current/inherited password; explicit clear writes an empty scoped
value, blocking inheritance. Reads show only configured status/source. **Credentials are plaintext in PostgreSQL**, matching
current configuration behavior; restrict database/backups/CLI access. Encryption is tracked separately in TODO.md.

After saving, use **Send test email** with one explicit recipient. It reads saved configuration immediately (without waiting
for polling), applies later environment/CLI overrides, and rejects stale settings versions. Unsaved form edits are not tested.
The fixed message uses `Email:Smtp:From`. The action requires configuration read/write authorization, antiforgery and is limited
to five attempts per minute per host. Success means SMTP server acceptance, not inbox delivery. Failures are sanitized and may
leave acceptance unknown: inspect the server before retrying. Normal business sends keep their explicit message From address.
See [the settings-screen pattern](../../../docs/settings-screens.md) for future features.

## Configuration

Use **DERP.Configuration**, not appsettings. The FDD **How do you send email?** (`email-sending` v2)
offers reviewed, scoped non-secret application through existing UI/API/CLI. Historical v1 interviews retain their SMTP blocker.
V2 never loads username/password into plans or exports: enter credentials only in Settings → Email, declare that prerequisite,
and send a separate explicit test. Applying an interview is not delivery verification. Or administer exact keys using `config set`:

| Key | Values |
| --- | --- |
| Email:Provider | `null` (literal string), `filesystem` or `smtp` |
| Email:Directory | Absolute single-line path; required only for filesystem |
| Email:Smtp:Host | DNS hostname or IPv4 address; no scheme or port |
| Email:Smtp:Port | 1–65535; default 587 |
| Email:Smtp:Security | `starttls` (required STARTTLS, default) or `tls` (implicit TLS, typically port 465) |
| Email:Smtp:Authentication | `none` (explicit unauthenticated TLS relay) or `password` |
| Email:Smtp:UserName | Required for password authentication |
| Email:Smtp:Password | Write-only settings input; plaintext database storage today |
| Email:Smtp:From | Single sender mailbox for explicit test messages |
| Email:Smtp:TimeoutSeconds | Overall connection/authentication/send deadline, 1–120 seconds; default 30 |

Example: `config set Email:Directory --value /tmp/derp-email --environment Development`,
then `config set Email:Provider --value filesystem --environment Development` (supply normal database/actor options).

The Web host registers `services.AddDerpEmail(configuration)`. One options snapshot is captured per send;
an already-resolved sender observes provider/path switches after configuration reload (database polling defaults
to 30 seconds). Global/environment scopes and later env/CLI overrides follow the normal configuration pipeline.
FDD application checks syntax, not runtime mounts, permissions or delivery; it performs no filesystem/network effects.

## Usage

```csharp
await sender.SendAsync(new EmailMessage(
    "DERP <sender@example.com>",
    ["customer@example.com"],
    "Your invoice",
    "Your invoice is ready.",
    "<p>Your invoice is ready.</p>"), cancellationToken);
```

Each address is one mailbox, optionally with display name. No templates, attachments, Cc/Bcc, outbox,
automatic notification triggers, retries or idempotency yet. Do not send inside retryable database
transactions: each call is an independent effect. Completion means discard/file publication or SMTP acceptance, not inbox delivery.
Each SMTP call owns/disposes its connection; there is no connection pool, outbox or automatic retry. TLS is never downgraded,
certificate checks are never disabled, credentials are sent only after TLS, and no SMTP protocol logger is enabled.
Caller cancellation propagates; deadline/network/authentication failures produce a sanitized EmailDeliveryException.

## Future transport and credential protection

A transactional-email HTTP API adapter can implement the same IEmailSender contract later, without coupling business callers
to a vendor. Provider selection, API credential handling, delivery/webhook evidence and retries/outbox need a separate slice.
Encrypted sensitive settings also remain a separate DERP.Configuration enhancement with key rotation, custody, migration and
backup/recovery requirements; write-only HTML fields and redaction do not encrypt stored credentials.

Filesystem writes use a temporary file and atomic rename in the same directory; errors propagate and temporary
files are cleaned up on normal exceptions/cancellation. Process crashes may leave .tmp files.
Directory creation is lazy at send time. Protect email content with OS permissions, keep it outside web roots,
and manage retention/mount persistence explicitly. Inspect a representative .eml on the target host after setup.

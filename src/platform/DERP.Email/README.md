# DERP.Email

Shared immediate email infrastructure. Consumers depend on `DERP.Abstractions.IEmailSender` and
`EmailMessage`; composition roots reference `DERP.Email`.

- `null`: deliberately discard; no files or network. Safe default when no provider is configured.
- `filesystem`: create one complete MIME `.eml` file per send, with unique generated filenames,
  UTF-8 subject/plain text/optional HTML, From, To, Date and Message-ID.
- SMTP: TODO, not implemented. Unknown/unsupported providers fail, never silently fall back.

## Settings screen

Open **Email settings** in navigation or visit `/settings/email` for everyday maintenance. Choose a provider
and an absolute output directory without editing keys or creating an FDD interview. The page edits the host's
environment scope, shows inherited sources/loaded runtime values, and rejects stale saves. Writes are authorized,
audited and atomic through `EmailSettingsOperations`; FDD and runtime reuse `EmailOptions` validation and key names.
No directory or test email is created by saving. Disabling email preserves the existing directory.
See [the settings-screen pattern](../../../docs/settings-screens.md) for future features.

## Configuration

Use **DERP.Configuration**, not appsettings. The FDD **How do you send email?** (`email-sending` v1)
offers reviewed, scoped application through existing UI/API/CLI. Or administer exact keys using `config set`:

| Key | Values |
| --- | --- |
| Email:Provider | `null` (literal string) or `filesystem` |
| Email:Directory | Absolute single-line path; required only for filesystem |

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
transactions: each call is an independent effect. Completion means discard/file publication, not delivery.

Filesystem writes use a temporary file and atomic rename in the same directory; errors propagate and temporary
files are cleaned up on normal exceptions/cancellation. Process crashes may leave .tmp files.
Directory creation is lazy at send time. Protect email content with OS permissions, keep it outside web roots,
and manage retention/mount persistence explicitly. Inspect a representative .eml on the target host after setup.

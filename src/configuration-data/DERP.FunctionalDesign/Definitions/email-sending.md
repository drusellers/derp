# How do you send email?

```fdd-definition
{"formatVersion":1,"id":"email-sending","version":1,"bindingVersion":1,"title":"How do you send email?"}
```

Email transport is technical configuration owned by DERP.Configuration. This interview does not
send test messages, enable business notifications or promise delivery. Never enter SMTP credentials.

## email-provider
How do you send email?

Choose **null** to deliberately discard messages (the safe unconfigured runtime default),
**filesystem** to inspect messages locally as .eml files, or record future SMTP intent.
Neither implemented provider delivers mail to recipients.

**Mapping notes:** null writes Email:Provider=null; filesystem writes Email:Provider=filesystem.
SMTP is a retained unsupported intention and blocks application; it writes no setting and never falls back.
Changing providers preserves any existing Email:Directory. No host appsettings changes are made.

```fdd-question
{"id":"email-provider","kind":"single","required":true,"binding":"email-provider","options":[{"id":"null","label":"Do nothing (discard email)"},{"id":"filesystem","label":"Save .eml files for inspection"},{"id":"smtp","label":"SMTP (not implemented yet)"}]}
```

## email-directory
Where should this host save .eml files?

Supply an absolute directory on the machine running DERP, for example /tmp/derp-email.
The runtime creates missing directories. Its OS identity needs write access; mount a persistent
volume if files should survive container replacement. Choose a private directory outside the
web root: email contains potentially sensitive content. Retention and permissions are operator-owned.

**Mapping notes:** Writes Email:Directory only when filesystem is selected. The path must be
absolute, nonblank, single-line and at most 4096 characters. Validation uses the reviewing host's
OS path rules; no directory is created or probed during preview/apply. Verify the target runtime's
mount, permissions and a representative send separately. No secrets or inferred paths.

```fdd-question
{"id":"email-directory","kind":"text","required":true,"binding":"email-directory","when":[{"questionId":"email-provider","equals":"filesystem"}]}
```

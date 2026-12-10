# How do you send email?

```fdd-definition
{"formatVersion":1,"id":"email-sending","version":2,"bindingVersion":1,"title":"How do you send email?"}
```

SMTP is immediate TLS submission, not guaranteed inbox delivery. This interview never sends mail.
Never enter usernames, passwords or other secrets in answers or notes. Use Settings → Email for credentials and an explicit test.
Configuration currently stores credentials in plaintext PostgreSQL; encrypted sensitive settings are future work.

## email-provider
Choose discard, local MIME files or TLS SMTP.

**Mapping notes:** Writes Email:Provider. No fallback on failure, network probes or notification activation.

```fdd-question
{"id":"email-provider","kind":"single","required":true,"binding":"email-provider","options":[{"id":"null","label":"Discard"},{"id":"filesystem","label":"Local .eml files"},{"id":"smtp","label":"TLS SMTP"}]}
```

## email-directory
Choose an absolute private server directory.

**Mapping notes:** Writes Email:Directory for filesystem only; saving does not create directories or verify permissions.

```fdd-question
{"id":"email-directory","kind":"text","required":true,"binding":"email-directory","when":[{"questionId":"email-provider","equals":"filesystem"}]}
```

## email-smtp-host
SMTP DNS hostname or IPv4 address, without scheme or port.

**Mapping notes:** Writes Email:Smtp:Host. Target server DNS/network access must be checked separately.

```fdd-question
{"id":"email-smtp-host","kind":"text","required":true,"binding":"email-smtp-host","when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-port
SMTP port, 1–65535; typically 587 for STARTTLS or 465 for implicit TLS.

**Mapping notes:** Writes Email:Smtp:Port; no port is inferred from TLS selection.

```fdd-question
{"id":"email-smtp-port","kind":"text","required":true,"binding":"email-smtp-port","when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-security
Require STARTTLS or implicit TLS with normal certificate verification.

**Mapping notes:** Writes Email:Smtp:Security. No plaintext or certificate bypass is supported.

```fdd-question
{"id":"email-smtp-security","kind":"single","required":true,"binding":"email-smtp-security","options":[{"id":"starttls","label":"Require STARTTLS"},{"id":"tls","label":"Implicit TLS"}],"when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-authentication
Choose an explicitly unauthenticated TLS relay or username/password authentication.

**Mapping notes:** Writes Email:Smtp:Authentication. Credentials are separately configured in Settings → Email and are never loaded into this interview.

```fdd-question
{"id":"email-smtp-authentication","kind":"single","required":true,"binding":"email-smtp-authentication","options":[{"id":"none","label":"Unauthenticated TLS relay"},{"id":"password","label":"Username/password"}],"when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-from
Sender mailbox for explicit test emails.

**Mapping notes:** Writes Email:Smtp:From. Business messages retain their own explicit From address; the server may restrict senders.

```fdd-question
{"id":"email-smtp-from","kind":"text","required":true,"binding":"email-smtp-from","when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-timeout
Overall send deadline in seconds, 1–120; recommended 30.

**Mapping notes:** Writes Email:Smtp:TimeoutSeconds. Failure/cancellation may leave acceptance unknown; no automatic retries.

```fdd-question
{"id":"email-smtp-timeout","kind":"text","required":true,"binding":"email-smtp-timeout","when":[{"questionId":"email-provider","equals":"smtp"}]}
```

## email-smtp-ready
Have you arranged any required credentials outside this interview and planned a test from Settings → Email?

**Mapping notes:** Retains a prerequisite declaration only. False blocks application. True does not verify credentials, send mail or certify delivery readiness.

```fdd-question
{"id":"email-smtp-ready","kind":"boolean","required":true,"binding":"email-smtp-ready","when":[{"questionId":"email-provider","equals":"smtp"}]}
```

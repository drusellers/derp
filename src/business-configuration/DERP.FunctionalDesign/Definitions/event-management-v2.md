# Runtime host, events and scheduling: deployment review

```fdd-definition
{"formatVersion":1,"id":"event-management","version":2,"bindingVersion":1,"title":"Runtime roles, events and scheduling deployment review"}
```

Review the unified runtime deployment with an operator. This version records **human-reviewed decisions only**, using the existing review-note binding. It does not validate live deployment settings, write configuration, grant permissions, create schedules or run migrations. Keep v1 answers/history intact: v1 describes the retired Worker/Web switch and must not be treated as current activation evidence. Never enter credentials, cookie keys or connection strings.

## runtime-roles

Who will operate the UI, API, scheduler and events roles, together or separately?

```fdd-question
{"id":"runtime-roles","kind":"essay","required":true,"binding":"review-note"}
```

**Mapping notes:** manual deployment decision targeting `Runtime:Roles` / `--roles`, not module enablement. The supported roles are ui, api, scheduler and events; all is shorthand. Default all applies only in Development. Background roles require no HTTP listener; separate operational health is explicitly enabled through `Runtime:OperationalHttp:Enabled` / `Urls`. This answer starts no process and cannot prove it exists. The former `Events:Worker:Enabled` no longer activates processing.

## service-authority

Which explicit system principal grants and company boundaries have been reviewed?

```fdd-question
{"id":"service-authority","kind":"essay","required":true,"binding":"review-note"}
```

**Mapping notes:** operator configures `Events:Worker:ActorId` / `AllowedOperations` and `Scheduling:Worker:ActorId` / `AllowedOperations` outside this interview. Empty grants mean idle workers. Events requires events.workers.run and exact consumer operations; Scheduling requires scheduling.workers.run and each definition's operations. Actor labels are not authentication. A supplied schedule CompanyId must match the persisted local database binding; null explicitly means global. This is not production tenancy or login.

## schedule-policy

How will administrators review schedules, missed times, parameters and manual runs?

```fdd-question
{"id":"schedule-policy","kind":"essay","required":true,"binding":"review-note"}
```

**Mapping notes:** real schedule fields are maintained through Runtime Administration, jobs schedules CLI and /api/jobs/schedules: cron, time zone, IsEnabled, CompanyId, typed JSON Parameters, and explicit Skip/FireOnce MisfirePolicy. No definition creates an enabled schedule automatically. Manual run accepts a stable request UUID and may bypass pause, never availability/grants. Diagnostic delaySeconds is bounded 0–30 and has no business effects. Planning's read-only check requires `Scheduling:Features:planning-shortage-check=true`, item/warehouse identities and a -365…365-day offset; it never refreshes proposals or buys. Quartz's deployment misfire threshold is `Scheduling:Worker:MisfireThresholdSeconds` (1–3600, default 60). This answer changes none of these values.

## recovery-observability

Who will inspect interrupted work, traces and heartbeat/readiness differences?

```fdd-question
{"id":"recovery-observability","kind":"essay","required":true,"binding":"review-note"}
```

**Mapping notes:** initial job recovery records Interrupted, never automatically replays business effects. Business idempotency remains owner responsibility; no exactly-once guarantee. Host shutdown is bounded by `Runtime:ShutdownSeconds` (1–120, default 30). Heartbeats use `Runtime:HeartbeatSeconds` (1–300, default 15) and `Runtime:UnavailableAfterSeconds` (at least twice interval, at most 3600, default 60). Availability does not prove execution ownership/readiness. OpenTelemetry sources correlate execution IDs; `OTEL_EXPORTER_OTLP_ENDPOINT` enables standard OTLP export. No payloads/secrets belong in telemetry or this answer.

## deployment-evidence

Record the reviewed migration command, shared cookie-key storage and combined/split acceptance evidence.

```fdd-question
{"id":"deployment-evidence","kind":"essay","required":true,"binding":"review-note"}
```

**Mapping notes:** operator explicitly invokes the separate migration executable before runtime rollout. `Runtime:DataProtection:KeyPath` points UI/API instances at shared ASP.NET Data Protection storage (application name DERP); never paste keys. Local Compose publishes only loopback UI/API ports and no scheduler/event/database ports. Record actual tests and human disposition. Reviewed intent is not automatic deployment, observed health or a production-security certification.

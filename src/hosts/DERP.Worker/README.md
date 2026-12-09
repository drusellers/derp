# DERP.Worker

Thin continuous Event Management host. Uses the same registered module handlers, claim/lease/attempt engine and finite dispatcher as optional Web hosting and `derp events drain`. No HTTP listener, queue broker, schema creation or posting-account defaults.

Apply reviewed deployment migrations first. Supply `ConnectionStrings__Derp` explicitly. Consumer identity is separate from originating users; grants default to **none**. For example, set `Events__Worker__AllowedOperations__0=events.workers.run` and the exact required consumer business permissions in subsequent array entries. `Events__Worker__ActorId` defaults to `events-worker`; `Concurrency` defaults to 4. Startup/registry incompatibility fails closed. No wildcard service grants.

Run `dotnet run --project src/hosts/DERP.Worker`. SIGINT/SIGTERM cancel in-flight handlers and roll back their transaction; if the process dies, expired leases recover without resetting lifetime attempts. The same process can run in multiple replicas; this is at-least-once, not FIFO/exactly-once.

Web hosting is disabled unless `Events:Worker:Enabled=true`, and uses the same `Events:Worker` options. `derp events drain --max-deliveries 100 --max-seconds 60 --actor operator` is finite and stops when no delivery is immediately eligible; scheduled retries/paused backlog do not keep it running. CLI consumer grants use comma-separated `DERP_EVENTS_WORKER_OPERATIONS`; `DERP_EVENTS_WORKER_ACTOR` labels the service, not the operator. CLI database/actor conventions remain unchanged.

Handlers must use `EventContext.Transaction`, `Actor`, `Authorizer`, `Publisher` and cancellation token. Host handler DI scopes also bind actor/authorization to the consumer principal. Business writes, outgoing child events, completion and retained attempt outcome commit together. Independent business commits and external side effects are outside this V1 transactional handler contract. Exceptions retain/log only technical categories, never raw payload/SQL messages. Failed/abandoned attempts consume the same bounded budget; dead letters require an explicit audited redrive (subsequent operational gate).

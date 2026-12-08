# Observability: correlation ids, logs and health checks

> Question this answers: *when a user reports "my order failed", how do we find that one request in the logs, and how do we know the system is healthy without waiting for a complaint?*
> Related: [request-lifecycle.md](request-lifecycle.md), [error-handling-and-problem-details.md](error-handling-and-problem-details.md), [outbox-pattern.md](../05-infrastructure/outbox-pattern.md).

## Context

In production you cannot attach a debugger. What you have is logs, a few numbers and health probes. Three problems recur:

1. A single user request produces log lines in many classes, and thousands of requests interleave. Without something to group by, the log is noise.
2. An error shown to a user ("Unexpected error") must lead the support person to the exact log entry, **without** exposing internals to the user.
3. A process can be *running* and still be useless (database gone, the event publisher dead). "Is it up?" and "can it do its job?" are different questions.

## Decision

### 1. Correlation id

[CorrelationIdMiddleware](../../src/Ordering.Api/Observability/CorrelationIdMiddleware.cs) is the **first** middleware:

| Step | What happens |
|---|---|
| Caller sent `X-Correlation-ID`? | Use it **if** it is 1 to 64 characters of `[A-Za-z0-9_.-]`. Otherwise generate one. The value ends up in logs and a response header, so it is not trusted blindly (log forging, header injection). |
| Store it | `HttpContext.Items`, read through [CorrelationId.Get](../../src/Ordering.Api/Observability/CorrelationId.cs) (this is how problem details get it) |
| Return it | `X-Correlation-ID` response header (set in `OnStarting`, so it is present even on errors) |
| Log it | a **log scope**: `CorrelationId:{CorrelationId}` around the rest of the request |

```mermaid
flowchart LR
    Caller["Caller<br/>(X-Correlation-ID: abc, or none)"] --> MW["CorrelationIdMiddleware<br/>accept or generate"]
    MW --> Items["HttpContext.Items"]
    MW --> Scope["ILogger scope<br/>CorrelationId:abc"]
    MW --> Header["Response header<br/>X-Correlation-ID: abc"]
    Items --> Problem["ProblemFactory:<br/>correlationId in every error body"]
    Scope --> Logs["Every log line of the request<br/>(Api AND Application)"]
```

Because it is a **scope**, nobody passes the id around: the request logger, the Application's logging decorator (through [MicrosoftApplicationLogger](../../src/Ordering.Api/Composition/MicrosoftApplicationLogger.cs)) and EF Core all inherit it. This is real output from the running API (`GET` of an unknown order with `X-Correlation-ID: demo-123`; scope lines trimmed):

```text
info: Ordering.Api.Observability.RequestLoggingMiddleware[0]
      => ... => RequestPath:/api/v1/orders/55af1caf-... => CorrelationId:demo-123
      HTTP GET /api/v1/orders/55af1caf-... started
warn: Ordering.Application[0]
      => ... => RequestPath:/api/v1/orders/55af1caf-... => CorrelationId:demo-123
      Query GetOrderByIdQuery was rejected with OrderNotFound in 106.2316 ms
info: Ordering.Api.Observability.RequestLoggingMiddleware[0]
      => ... => RequestPath:/api/v1/orders/55af1caf-... => CorrelationId:demo-123
      HTTP GET /api/v1/orders/55af1caf-... finished with 404 in 165.6 ms
```

The console shows scopes because `Logging:Console:IncludeScopes` is `true` in [appsettings.json](../../src/Ordering.Api/appsettings.json). A log platform (Seq, Elastic, Application Insights) indexes the scope as a field, so "show me everything for `demo-123`" is one query.

The same id is in the `correlationId` field of every ProblemDetails, so the loop closes: *user quotes the id from the error, support searches the log, finds the full exception.*

> **Correlation id vs trace id.** `traceId` (also in every problem) is the W3C distributed-tracing id the framework creates. The correlation id is *ours to accept from upstream*, so one id can follow a business operation across services that do not share a tracing system. In a mature setup you would unify them (OpenTelemetry); both are kept here because they teach different things.

### 2. Request logging

[RequestLoggingMiddleware](../../src/Ordering.Api/Observability/RequestLoggingMiddleware.cs) writes one `started` and one `finished` line per request with method, path, status code and duration in milliseconds. By design it logs **only** those.

| Never logged | Why |
|---|---|
| request or response bodies | addresses, names: personal data |
| query string | can carry tokens or identifiers |
| headers | `Idempotency-Key`, future `Authorization` |
| exception messages in responses | the full exception goes to the *server* log only |

Health probes log at `Debug` so a load balancer polling every few seconds does not bury real traffic.

The Application layer logs through its own port ([IApplicationLogger](../../src/Ordering.Application/Abstractions/IApplicationLogger.cs)), so the *use case* decides what it reports (command name, outcome, duration) while the Api only supplies the sink.

### 3. Health checks: liveness vs readiness

| | `/health/live` | `/health/ready` |
|---|---|---|
| Question | Is the **process** running and responsive? | Should **traffic** be sent here? |
| Checks | none ([`Predicate = _ => false`](../../src/Ordering.Api/Composition/ApiServiceCollectionExtensions.cs)) | `database` and `outbox-lag` ([Infrastructure/Health](../../src/Ordering.Infrastructure/Health/)) |
| Used by | the orchestrator to decide **restart** | the load balancer to decide **route** |
| If it fails | the process is killed and restarted | the instance is taken out of rotation, but keeps running |

They must not be the same endpoint. If liveness included the database, a database outage would make the orchestrator **restart every healthy instance in a loop**, turning one outage into two. Liveness stays dumb on purpose.

| Check | Healthy | Degraded | Unhealthy |
|---|---|---|---|
| [`database`](../../src/Ordering.Infrastructure/Health/DatabaseHealthCheck.cs) | the database answers | n/a | cannot connect, or the check threw |
| [`outbox-lag`](../../src/Ordering.Infrastructure/Health/OutboxLagHealthCheck.cs) | no unprocessed message, or the oldest is younger than `Outbox:DegradedAfter` (1 min) | oldest older than `DegradedAfter` | oldest older than `Outbox:UnhealthyAfter` (10 min), or the outbox cannot be read |

HTTP: `Healthy` and `Degraded` answer **200** (the API itself still works; pulling it from rotation would not help, as every instance shares the same outbox); `Unhealthy` answers **503**. The JSON body lists each check ([HealthResponseWriter](../../src/Ordering.Api/Observability/HealthResponseWriter.cs)); the text of a check that *threw* is replaced by a generic sentence, because an exception message (a SQL error, a file path) must not be published on an endpoint probes and sometimes strangers can reach. Real output of a healthy system:

```json
{"status":"Healthy","totalDurationMs":30,"checks":[
  {"name":"database","status":"Healthy","description":"The database is reachable.","data":{}},
  {"name":"outbox-lag","status":"Healthy","description":"The outbox is empty.","data":{}}]}
```

#### Why outbox lag is a *business* health signal

Orders keep committing even when the outbox poller is dead: the write path never waits for the poller (that is the whole point of the [outbox](../05-infrastructure/outbox-pattern.md)). Every metric a generic dashboard shows (CPU, request rate, error rate, even database latency) can look perfect, while:

- Inventory is **not told** about new orders, so stock is never reserved;
- confirmations never arrive, so orders pile up in `Submitted`;
- the backlog grows and, when the poller returns, a burst of old events arrives.

The age of the **oldest unprocessed message** is the one number that says "the promise we make to other contexts is being broken", and it is cheap to compute. A poison message (retried to its limit) keeps its row unprocessed, so its age keeps growing until a human looks at it, which is exactly what we want the signal to do.

The tests ([HealthTests](../../tests/Ordering.Api.IntegrationTests/HealthTests.cs)) drive a `TestClock` and seed an old row: fresh is `Healthy`, five minutes is `Degraded` (still 200), thirty minutes is `Unhealthy` (503), and running the processor brings it back to `Healthy`.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Use only the framework's `TraceIdentifier` | It is per-process and not accepted from upstream callers. |
| Pass a correlation id through every method | Pollutes every signature; scopes do it for free. |
| Log request/response bodies "for debugging" | Personal data in logs is a compliance incident waiting to happen. |
| One `/health` endpoint | Cannot distinguish "restart me" from "do not route to me". |
| An external APM / OpenTelemetry now | Needs an exporter and a backend; outside the "only the .NET SDK and NuGet" rule for this phase. |

## Trade-offs

- A scope-based id works inside one process. Across services you must forward the header yourself on outgoing calls (we have none yet).
- `Degraded` returning 200 means a naive monitor that only checks status codes will not notice. Alert on the JSON `status`, or on `Unhealthy`.
- The health checks hit the database on every probe. With thousands of instances or sub-second probes you would cache the result for a few seconds.

## What would change in production

- OpenTelemetry for traces and metrics, with the correlation id as a baggage item; structured (JSON) console output.
- Metrics: request duration histograms, outbox age and size as gauges, replay and conflict counters.
- Per-environment thresholds, and alert routing for `Degraded` (warn) vs `Unhealthy` (page).
- Protect the readiness body (it names internal components) behind the internal network.

## Common mistakes

- Making liveness depend on the database (restart storm).
- Trusting an incoming `X-Correlation-ID` without a length and character check.
- Logging inside a `catch` *and* rethrowing: one failure, three log entries. Log where it is handled.
- Putting the correlation id in the log *message* (`"[abc] started"`) instead of a scope, so it cannot be indexed.
- Returning exception messages from a health check. They leak internals; the writer replaces them.
- Treating `Degraded` as "fine". It is the early warning you have time to act on.

## Exercise for the reader

1. Start the API (`dotnet run --project src/Ordering.Api`), send a request with `X-Correlation-ID: my-test-1` that fails (an unknown order id), and find its three log lines. Which two loggers produced them, and how did the Application's line get the id without being passed it?
2. Set `Outbox:RunProcessor` to `false` in `appsettings.Development.json`, submit an order, and poll `/health/ready` for a few minutes with `Outbox:DegradedAfter` set to `00:00:20`. When does it flip, and to what? What does the *liveness* probe say the whole time, and why is that the right answer?
3. Add a third readiness check of your own (for example "can the process write to its data folder"). Where should the class live, and which architecture test would stop you from putting it in the Api?

## Related documents

[The transactional outbox](../05-infrastructure/outbox-pattern.md) · [The life of one request: POST /api/v1/orders/{id}/submit](request-lifecycle.md) · [Error handling and ProblemDetails](error-handling-and-problem-details.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)

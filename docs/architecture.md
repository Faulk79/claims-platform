# Architecture and trade-offs

## Scope and stack

- **API:** .NET 10 minimal API. It owns validation, allowed state transitions, claimant/staff operations, and dashboard aggregation.
- **Portal:** Angular 21 standalone application. One client switches between claimant and staff workflows; role switching is a demo affordance, not access control.
- **Persistence:** One local JSON snapshot, protected by a process-local semaphore and replaced through a temporary file. This keeps first-run setup dependency-free and preserves claims across restarts. It is intentionally single-process and not appropriate for concurrent production instances.
- **Markets:** AU/AUD, SG/SGD, HK/HKD, NZ/NZD, MY/MYR, and JP/JPY are sample configurations. Exposure is grouped by market/currency; adding unlike currencies would be misleading.
- **Data:** Seed records and user-submitted prototype claims are synthetic. Claim documents are names in metadata only; no file upload occurs.

## Request and event boundaries

REST is used for user-driven actions that need an immediate result: submit, track, assign, request information, provide information, decide, settle, and dashboard reads. The API validates each transition before saving it. The claim update and its small domain-event record are serialized into the same local snapshot, so a failed file replacement does not update the in-memory state.

The event records are a local append-only audit history, not a running Kafka integration. Kafka is not required for this single-process walkthrough: adding a broker would increase setup and operational surface without improving the interactive flows. If downstream notifications, analytics, or regional integrations are added, persist an outbox record with the claim transaction and publish it asynchronously to Kafka. That production path needs delivery state, retries, idempotent consumers, monitoring, and a dead-letter policy; it is deliberately not simulated by an in-memory queue here.

## Claim lifecycle

```text
Submitted -> UnderReview -> InformationRequested -> UnderReview
                          -> Approved -> Settled
                          -> Rejected
```

Assignment moves `Submitted` to `UnderReview`; reassignment leaves a reviewed claim in `UnderReview`. Only `UnderReview` can request information or receive a decision. Only `Approved` can settle. Invalid transitions return HTTP 409, unknown claim identifiers return HTTP 404, and invalid input returns HTTP 400 with field errors.

## API outline

| Endpoint | Purpose |
|---|---|
| `GET /api/health`, `GET /api/markets` | Local health and supported markets |
| `POST /api/claims` | Submit a claim |
| `GET /api/claims`, `GET /api/claims/{id}` | Staff queue and claim detail |
| `GET /api/claims/track/{reference}` | Claimant-safe status view |
| `POST /api/claims/{id}/assign` | Pick up or reassign a claim |
| `POST /api/claims/{id}/request-information` | Ask claimant for more information |
| `POST /api/claims/{id}/information` | Add claimant reply and document-name metadata |
| `POST /api/claims/{id}/decision` | Approve or reject with reason |
| `POST /api/claims/{id}/settle` | Close an approved claim as settled |
| `GET /api/dashboard`, `GET /api/events` | Workload/exposure summary and event history |

## Local safety and production gaps

The API binds to loopback in the documented run command and CORS is limited to the local Angular origin. There is no authentication or authorization, database encryption, malware scanning, actual document upload, retention policy, or production secrets management. The demo uses `.test` email addresses and is not suitable for real claimant data.

Before any non-demo use, add an identity provider and server-enforced roles, move to a transactional database, introduce market-specific currency/locale and policy validation, implement audited access and retention controls, secure document storage/scanning, and add integration tests. If async integrations become necessary, implement the transactional outbox and Kafka consumer protections described above. Keep the system private; this project is not configured for public hosting.

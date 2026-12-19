# Implementation audit

## Core invariants

| Checkpoint | Status | Evidence |
|---|---|---|
| Decimal-only persisted numerics and `decimal(19,4)` mappings | Pass | `PersistenceGuardrailTests` inspects the complete EF model. |
| Shipment and escrow `rowversion` | Pass | Both mappings use `IsRowVersion()` and are asserted as generated concurrency tokens. |
| Encapsulated state and balances | Pass | `Shipment.Status` and `EscrowAccount.AvailableBalance` have private setters; mutation occurs through aggregate methods. |
| Concurrent outbox claim | Pass (static) | Worker query uses `WITH (UPDLOCK, READPAST)` and the guardrail test asserts it. |
| Retry and circuit breaker | Pass (static) | The typed EDI client uses the standard resilience handler, exponential jittered retries, and a circuit breaker. |

## Runtime verification

| Scenario | Status |
|---|---|
| Domain and persistence model tests | 14 passing locally in Release |
| Browser workflow against a disposable local SQL Server database | Passed role handoff, permit access, competing escrow reservations, reversals and settlement |
| SQL Server/Testcontainers pre-clearance scenarios | Not implemented yet |
| Docker Compose SQL Server/Aspire startup | Blocked locally: Docker is not installed |
| Live Aspire trace screenshot | Not captured; the dashboard has not been run locally |

This file intentionally distinguishes inspected code from executed integration evidence. A passing unit/model suite is not represented as proof of the required SQL concurrency behavior.

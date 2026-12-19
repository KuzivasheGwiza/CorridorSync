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

[GitHub Actions run on 19 December 2026](https://github.com/KuzivasheGwiza/CorridorSync/actions/runs/50487671600) · [Current CI status](https://github.com/KuzivasheGwiza/CorridorSync/actions/workflows/ci.yml)

| Scenario | Status |
|---|---|
| Domain and persistence model tests | 20 passed in Release on GitHub Actions, including six escrow cases |
| Browser workflow against SQL Server in Docker Compose | Passed role handoff, permit access, competing escrow reservations, reversals and settlement |
| SQL Server/Testcontainers pre-clearance scenarios | Not implemented yet |
| Docker Compose API and SQL Server startup | Passed in CI. The [runner](../../tests/browser/run-compose.sh) checks API health before opening Chrome. Aspire is outside this check. |
| Live Aspire trace screenshot | Not captured |

This file intentionally distinguishes inspected code from executed integration evidence. A passing unit/model suite is not represented as proof of the required SQL concurrency behavior.

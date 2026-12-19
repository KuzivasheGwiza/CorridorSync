# ADR 001: SQL Server rowversion optimistic concurrency

Status: Accepted

Escrow accounts and shipments use SQL Server `rowversion` concurrency tokens. Reserving funds remains an ordinary ACID transaction, while competing requests fail deterministically rather than overwriting balances. Callers translate the EF concurrency exception to HTTP 409 and may retry from fresh state.

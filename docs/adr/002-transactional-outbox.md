# ADR 002: Transactional outbox

Status: Accepted

Escrow reservation and EDI intent must succeed or fail together. The API therefore writes `OutboxMessages` in the same transaction as the balanced journal. Workers claim rows with `UPDLOCK, READPAST`; EDI idempotency keys make retries safe and failed messages remain durable.

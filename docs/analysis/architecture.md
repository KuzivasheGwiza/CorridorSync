# Architecture diagrams

## Use cases

```mermaid
flowchart LR
  Agent[Clearing agent] --> Create[Create shipment]
  Agent --> Preclear[Execute pre-clearance]
  Officer[Compliance officer] --> Risk[Resolve risk hold]
  Border[Border official] --> Settle[Settle crossing]
  Preclear --> Rules[Compliance pipeline]
  Preclear --> Escrow[Reserve duty escrow]
  Escrow --> Outbox[Transactional outbox]
  Outbox --> EDI[Customs EDI]
```

## Pre-clearance sequence

```mermaid
sequenceDiagram
  participant C as Client
  participant A as API
  participant R as Compliance Rules
  participant DB as SQL Server
  participant W as Outbox Worker
  participant E as Customs EDI
  C->>A: POST /shipments/{id}/pre-clear
  A->>R: Evaluate manifest
  R-->>A: Findings
  A->>DB: Begin transaction
  A->>DB: Reserve escrow + balanced journal
  A->>DB: Insert outbox message
  A->>DB: Commit
  A-->>C: 202 Accepted
  W->>DB: Claim WITH (UPDLOCK, READPAST)
  W->>E: Submit declaration
  E-->>W: MRN
  W->>DB: Mark processed
```

## Core ERD

```mermaid
erDiagram
  SHIPMENT ||--|{ MANIFEST_LINE_ITEM : contains
  ESCROW_ACCOUNT ||--o{ JOURNAL_HEADER : owns
  SHIPMENT ||--o{ JOURNAL_HEADER : references
  JOURNAL_HEADER ||--|{ LEDGER_ENTRY : balances
  SHIPMENT ||--o{ OUTBOX_MESSAGE : emits
```

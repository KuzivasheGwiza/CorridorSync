# ADR 003: Hybrid EF Core and Dapper

Status: Accepted

EF Core owns state-changing aggregate transactions, concurrency tokens, and schema mappings. Dapper owns statement and analytics projections where window functions and shaped SQL are clearer and faster. Dapper never mutates escrow or shipment state.

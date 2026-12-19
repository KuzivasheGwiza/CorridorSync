# CorridorSync

[![CI](https://github.com/KuzivasheGwiza/CorridorSync/actions/workflows/ci.yml/badge.svg)](https://github.com/KuzivasheGwiza/CorridorSync/actions/workflows/ci.yml)

CorridorSync simulates how a clearing agent submits a shipment, reserves customs duty and settles it at a border crossing in Southern Africa. It runs locally with ASP.NET Core and SQL Server using simulated funds and customs responses.

The key design question is what happens if the customs gateway is offline after funds have been reserved. The [shipment controller](src/CorridorSync.Api/Controllers/ShipmentsController.cs) saves the hold, balanced journal entries and a queued declaration in one transaction. A [background worker](src/CorridorSync.Infrastructure/BackgroundJobs/OutboxBackgroundWorker.cs) then submits the declaration and schedules retries if delivery fails.

[Run locally](#quickstart) · [Walk through a shipment](#run-a-shipment) · [Design decisions](docs/adr/) · [Verification status](docs/analysis/implementation-audit.md)

## Shipment walkthrough

[Watch the 25-second tour (MP4)](https://raw.githubusercontent.com/KuzivasheGwiza/CorridorSync/main/docs/media/CorridorSync-Walkthrough.mp4) · [Try the workflow locally](#run-a-shipment)

Follow shipment **CS-10842** to Beitbridge. Match its **$4,280** duty hold to the escrow register, then compare traffic across the three crossings.

![Sample shipment in the operations dashboard, shipment register, escrow ledger and corridor charts](docs/media/CorridorSync-Walkthrough.gif)

The tour uses the frontend’s built-in, read-only demo records with a simulated session. To test a transaction against SQL Server, run the stack locally and switch off **Demo data**.

## Architecture

```mermaid
flowchart LR
  Client --> API[ASP.NET Core API]
  API --> Rules[Compliance and duty engine]
  API --> SQL[(SQL Server)]
  SQL --> Worker[Outbox worker]
  Worker --> EDI[SARS / ZIMRA simulator]
  API -. OTLP .-> Aspire[Aspire Dashboard]
  Worker -. OTLP .-> Aspire
```

Detailed [use-case, sequence, and ER diagrams](docs/analysis/architecture.md) and [architecture decisions](docs/adr/) are maintained under `docs`.

## Quickstart

For existing databases created before the dashboard, run the [empty-schema upgrade](src/CorridorSync.Infrastructure/Persistence/UpgradeEmptyShipmentSchema.sql) against CorridorSyncDb once. It refuses to backfill populated legacy tables. Fresh databases and account tables are initialized on startup.

For Docker Compose, copy `.env.example` to `.env` and set `MSSQL_SA_PASSWORD` to a strong local password without semicolons or quotes. For an existing database volume use its current SQL password. The non-container Windows configuration uses integrated authentication against the default local SQL Server instance.

```bash
docker compose up --build -d
curl http://localhost:8080/health
```

The Aspire dashboard receives OTLP over `http://aspire-dashboard:18889` and is available at <http://localhost:18888>. OpenAPI is available at <http://localhost:8080/openapi/v1.json> in Development.

### Workspace and roles

The API serves the [sign-in screen](http://localhost:8080/) at its root. No frontend build is required. **Create a workspace** registers an independent owner with clearing-agent access. Existing teams should use **Manage team** to create email-bound, single-use invitation links. Copy and share each link privately; no email is sent. Links expire after 24 hours. A localhost link requires the same machine. Use separate browser profiles for simultaneous accounts.

| Role | Tasks |
|---|---|
| Clearing agent | Create, edit, preview or submit a manifest, correct a returned shipment, cancel before settlement, and track test funds. Agents see only their own records. |
| Compliance officer | Inspect assigned shipments and permit files in **My tasks**, supply missing simulation duty percentages and approve or return with a note. |
| Border official | Confirm a simulated crossing after the outbox records the customs reference. This settles the hold. |

The owner can revoke invitations and disable or restore teammates. Signing out invalidates the user's other sessions too. The **Demo data** switch displays browser-only examples, not actionable tasks. Legacy drafts created before accounts existed are not silently assigned to a new owner.

**Local training simulation only.** Do not expose this environment to the public internet, use real identity or permit documents, or rely on these rates for customs filings. Each agent starts with USD 50,000 of test funds. Escrow shows the available and held balances, up to 50 recent journal transactions and a simulated top-up action. No bank, real FX provider or customs authority is connected.

### Run a shipment

1. Select **New shipment**, set the route and arrival, and enter vehicle and driver details. These are display references for simulated fleet records, not verified registrations. Enter the cargo as described on the invoice. Search by product or code and select a result. Add up to 30 lines with individual quantities, currencies, carton counts and weights. Clear the matching packing-list checkbox to enter actual differences.
2. The five training profiles have predefined rates and SADC thresholds. For a normal simulation use laptop profile 84713000 at USD 650 per unit; USD 125 triggers valuation review. Training medicine and steel profiles require both the permit number and a file to pass clearance. Upload a PDF, PNG or JPEG (4 MiB each, 12 MiB total). The API checks extensions and file signatures, not document authenticity or malware. SQL stores the bytes separately from list results. Only the owning agent or an officer currently assigned to that shipment can download them.
3. **Save draft** runs a read-only preview. Edit before submitting, or submit to record the outcome. A block or pending review makes no hold. Corrections update the same shipment and retain event history. An approved or automatically accepted declaration atomically reserves USD escrow and queues simulated dispatch. A border official confirms the crossing after an MRN is returned. Cancelling a pre-cleared simulation releases the hold with a reversal; a shipment in transit to the simulator cannot be cancelled.
4. The search index contains 8,592 abbreviated entries from [SARS Schedule 1 Part 1, 13 November 2026](https://www.sars.gov.za/wp-content/uploads/Legal/SCEA1964/Legal-LPrim-CE-Sch1P1Chpt1-to-99-Schedule-No-1-Part-1-Chapters-1-to-99.pdf) alongside the existing training profiles. These are search hints, not binding classifications or destination duty rates. For non-profile entries an officer must enter a simulated duty percentage (0–100) before approval; automated SADC claims are disabled for those entries. The [index builder](tools/build_hs_index.py) takes the downloaded PDF as input and requires PyMuPDF. The app runs offline with the bundled index.

Map data: [Natural Earth](https://www.naturalearthdata.com/). Interface assets: [Inter](src/CorridorSync.Api/wwwroot/assets/inter-license.txt), [Lucide](src/CorridorSync.Api/wwwroot/assets/icons-license.txt), and [flag-icons](src/CorridorSync.Api/wwwroot/assets/flags-license.txt).

## Verification

[GitHub Actions](.github/workflows/ci.yml) runs the .NET suite and a separate browser job against a fresh SQL Server volume. [Escrow tests](tests/CorridorSync.Domain.Tests/EscrowAccountTests.cs) check partial settlement, a rejected second reservation and duplicate releases.

To run the isolated browser check with Docker Compose, Chrome, Node, OpenSSL and curl, install the test dependency with `npm install --prefix tests/browser` and run `bash tests/browser/run-compose.sh`. The script requests temporary loopback ports and removes only its own Compose project and volume on exit. The regular local stack also binds to loopback. Set `CORRIDOR_API_PORT` or `CORRIDOR_SQL_PORT` to change the default host ports.

```bash
dotnet test CorridorSync.sln
```

Domain tests cover state transitions, SADC chapter rules, TBML variance, manifest tolerances, and exact four-decimal tariff math. The browser test covers SQL-backed competing holds, reversal, role isolation, multi-line edits, permit access, corrections, manual pricing and settlement. Gateway outage recovery and a Testcontainers harness remain separate work.

For the role handoff test, run the API on port 8080 with a disposable SQL Server database. The test writes users and simulated shipments. With Chrome and Node installed, run `npm install --prefix tests/browser`, set `CORRIDORSYNC_TEST_ORIGIN=http://localhost:8080` in the test environment and run `npm test --prefix tests/browser`.

The [implementation audit](docs/analysis/implementation-audit.md) records which scenarios have run locally and which still need verification.

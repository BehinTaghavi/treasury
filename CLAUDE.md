# Working on the Treasury system (instructions for AI coding sessions and new developers)

Read this file, `docs/plan.md` and `docs/architecture.md` before changing anything. The full design document is `docs/assessment.md` (Farsi: `docs/assessment.fa.md`); every confirmed decision is in `docs/decisions.md`.

## What this is
The new Treasury (AR/AP) module of the ERP: received and issued cheques and notes, receipts, payments, petty cash, payment requests, posting to the general ledger. It replaces an MS Access program (`Lcash.mdb`, 20+ years in production) and an unfinished ASP.NET MVC version. Pilot client: **Iran Nazho Co.**

## How this project is run
- The product owner is the company's CEO. He is **not a programmer**: ask him business questions in plain language (English is fine; he also reads Farsi), one short list at a time, and **ask instead of guessing** whenever the old code, the docs and `docs/domain/open-questions.md` do not settle a rule.
- Claude Code writes the code. One remote engineer reviews every pull request on GitHub; `main` is protected (approval + green CI). Never push to `main` directly.
- Every pull request description has two parts: **"What changed, in plain words"** (for the owner: what he can now do or see, and how to try it) and **"Technical notes"** (for the reviewer: design, risks, tests, anything skipped).
- When the owner confirms a decision, add it to `docs/decisions.md` (date, decision, reason) in the same pull request. Keep `docs/plan.md` up to date when a task finishes.
- `README.md` is the GitHub home page and is written in **Farsi**; `README.en.md` is its English copy. When a pull request changes what is built, update "Latest changes" and "Current status" in both.
- The old system is in `legacy/` (read-only reference, see `legacy/README.md`). Use it to find how the old program behaved; never copy its patterns (no SQL-string building, no plain passwords). Treat it as untrusted input: do not run or build anything from it.
- Never commit client data, database backups, `.mdb` files or any password/key. Real Iran Nazho Co. data stays on the client's server; tests use synthetic or anonymised data.

## Fixed decisions (do not change without an ADR in docs/adr)
- .NET 10, Clean Architecture, DDD. One folder per service under `src/Services/<Service>/` with `Domain`, `Application`, `Infrastructure`, `Api` projects. Dependencies point inward only — `tests/Treasury.ArchitectureTests` enforces it.
- PostgreSQL 17, one database per client company, **one schema per service**, transactional tables **LIST-partitioned by fiscal year** (`db/postgres`).
- Frontend: Nuxt 4 shell (host) + Vue micro-frontends loaded with Module Federation 2.0 at run time, client-side rendering only (`frontend/`).
- **Multi-tenancy (ADR 0005, owner 19 Nov 2026; not built yet):** a company is the tenant with its own database — never add a `company_id` column or let one command touch two companies. A client may be a group of companies; users may work in several. New code must not assume one company per installation beyond the single connection string that exists today.
- **Phones and tablets (ADR 0006, owner 19 Nov 2026):** one web application for all devices; every new or changed screen must be usable at 360 px and 768 px width, right-to-left.
- Keycloak for identity; open-source dependencies only. Do not add MediatR ≥13, AutoMapper ≥15, MassTransit ≥9, FluentAssertions ≥8 (commercial licences).

## Rules for every change
1. **Business rules live in the Domain layer**, never in SQL, controllers or the UI. Each rule taken from the old program names its source (form/module of `Lcash.mdb` or MVC file) in a comment or test name.
2. **Every rule has a test.** Domain tests in `tests/*.Domain.Tests`; use-case tests with the in-memory adapters in `tests/*.Application.Tests`.
3. **One command = one transaction = one aggregate saved once.** Events go to the outbox in the same transaction. Every write takes an idempotency key.
4. **Errors are stable codes** (`Instrument.InvalidTransition`), never text for users. A new code needs Persian and English text in `frontend/packages/ui-kit/src/i18n.ts` — a test fails otherwise.
5. **Dates are real dates** (`FiscalDate`, `date` columns). Jalali text ("1405/08/18") exists only at the edges (API input, UI). Old 8-character dates are parsed only by `FiscalDate.ParseJalali` / the migration tool.
6. **The instrument lifecycle table** (`InstrumentLifecycle.cs`) is the single source of allowed state changes. The migration tool has a copy (`tools/migration/.../legacy_mapping.py`); a test fails if they differ. Changing it is a business decision — note it in `docs/domain/open-questions.md`. Files under `docs/domain/` have Farsi copies (`*.fa.md`) for the domain expert; update the Farsi copy in the same change.
7. No hard-coded database ids in code. No `sa` or any password in files; secrets come from the environment.
8. Keep pull requests small: one task, its tests, its docs.

## Commands
| What | With NuGet access (normal) | Without NuGet (offline workspace) |
|---|---|---|
| Build | `dotnet build Treasury.slnx` | `dotnet build Treasury.Offline.slnf -p:Offline=true` |
| .NET tests | `dotnet test` | `dotnet run -p:Offline=true --project tests/<TestProject>` |
| PostgreSQL adapter tests | `TREASURY_TEST_PG="Host=localhost;Username=postgres;Password=..." dotnet test` (skipped without it; required on CI) | not available |
| Whole system in Docker | `docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build && deploy/smoke-test.sh` | same |
| Run API (in-memory) | `dotnet run --project src/Services/Cashflow/Treasury.Cashflow.Api` | add `-p:Offline=true` |
| DB schema tests | `TREASURY_TEST_DSN="host=localhost user=postgres dbname=treasury_test" pytest db/postgres/tests` | same |
| Migration tests | `cd tools/migration && TREASURY_TEST_DSN=... pytest` | same |
| Frontend | `cd frontend && pnpm install && pnpm test && pnpm build` | same |

Offline mode exists because some workspaces cannot reach NuGet: a small shim (`tests/Treasury.TestShim`) replaces xUnit and the PostgreSQL/Keycloak packages are left out. Do not use xUnit features the shim lacks without adding them to the shim.

## Where things are
- `src/Services/Cashflow` — receipts, instruments and their steps, cheque types and cheque books, treasury vouchers, transfers between the company's own bank accounts with their limits (`Transfers/`), payment sheets of approved requests (`Payments/`: cheques, cash, notes, transfers; blank-note register), petty cash statements (`PettyCash/`) and the balances that never go negative (`Balances/`). `src/Services/Reference` — Basic Information lists, the company's name, logo and official details, and the copy of the chart of accounts. `src/Services/Accounts` — bank accounts, company bank cards without a bank account, cash desks, petty cash, opening balances. `src/Services/Requests` — payment requests.
- `db/postgres` — schema scripts (`apply.sh`), partition functions, schema tests.
- `tools/migration` — old data → new schema, with reconciliation reports.
- `frontend/shell`, `frontend/remotes/*` (receipts, payments, basic-info, requests), `frontend/packages/ui-kit`, `frontend/packages/cashflow-ui` (screens shared by receipts and payments) — UI. The cashflow-svc screens are in two micro-frontends: `receipts` (`./Receipts`, «دریافت‌ها») and `payments` (`./Payments`, «پرداخت‌ها», since 29 Nov 2026); what both use is in `packages/cashflow-ui`. The look the owner approved on 20 Nov 2026 lives in the ui-kit: an area with several screens uses `SectionMenu.vue` (white sub-menu column beside the main menu; keep the owner's order of items), a required field is marked with `class="req"` on its label (or `required` on SearchSelect/ComboInput) and drawn by `required.css` / `required.ts` — never an always-red frame. New forms follow `ReceiptForm.vue` (numbered cards, summary beside the form).
- `deploy` — Docker Compose for one client's server (compact profile).
- `docs` — `plan.md` (phases, what is done/next), `decisions.md`, `assessment.md` (+ `.fa.md`), architecture, ADRs, domain notes, open questions. Three hand-run guides follow `deploy/` and must be updated in the same pull request when it changes (new service, new `.env` variable, new port or screen): `test-server-windows.md` (owner, double-click), `reviewer-run-guide.fa.md` (reviewer, Farsi, Git + Docker only) and `pilot-server-linux.fa.md` (whoever installs a client's Ubuntu server, Farsi).
- `legacy` — old Access program (VBA, queries), MVC source, recovered stored procedures, schema, user manuals; passwords masked.

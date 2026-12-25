# Smart Task Management API (Open Source)

> **Fork notice** — This repository is a derivative work based on
> [Emmanuel-Ejeagha/Smart_Task_Management_API](https://github.com/Emmanuel-Ejeagha/Smart_Task_Management_API) (MIT License).
> The upstream copyright notice is kept in [LICENSE](LICENSE). Changes made in this fork: self-hosted JWT authentication,
> upgrade to .NET 10, work-item assignment / state machine / filtering, Scalar + unified ProblemDetails error responses,
> Testcontainers integration tests and a GitHub Actions CI workflow. Details: [docs/PROGRESS.md](docs/PROGRESS.md).

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-16-336791?logo=postgresql)
![JWT](https://img.shields.io/badge/Authentication-Self--hosted%20JWT-512BD4)
![Hangfire](https://img.shields.io/badge/Hangfire-Background%20Jobs-00a1e0)
![License](https://img.shields.io/badge/license-MIT-blue)
![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)
![Open Source](https://badges.frapsoft.com/os/v1/open-source.svg?v=103)

---

## 🚀 Smart Task Management API

Enterprise-grade, open-source Task Management API built with Clean Architecture, .NET 10, PostgreSQL, self-hosted JWT authentication, and Hangfire.

This project demonstrates a production-ready, multi-tenant task management system that you can use, learn from, and contribute to. It strictly follows Clean Architecture and SOLID principles, with zero external dependencies in the Domain layer. The codebase is fully tested and containerized — ready for cloud deployment.

---

## ✨ Why Open Source?

We believe in sharing knowledge and building better software together.

This project is free and open source because:

* 🧠 **Learn** — Study a real-world Clean Architecture implementation
* 🛠️ **Use** — Integrate it into your own projects, modify it, and extend it
* 🤝 **Contribute** — Help fix bugs, add features, and improve documentation
* 📈 **Grow** — Build your portfolio with a production-grade .NET project

Every contribution, no matter how small, is welcome.

---

## 🌟 Features

### Core Domain

* ✅ **WorkItem** (instead of Task) — title, description, priority, due date, tags
* ✅ **WorkItemState lifecycle** — Draft / InProgress / OnHold / Completed / Cancelled / Archived with a validated state machine
* ✅ **Assignment** — assign or unassign a work item to an active user of the same tenant; rules enforced on create, update and state changes
* ✅ **Querying** — pagination, sorting and filtering by title, state, priority, due date, tag and assignee
* ✅ **Reminders** — scheduled per WorkItem, triggered via Hangfire
* ✅ **Multi-tenancy** — full tenant isolation via JWT tenant claims
* ✅ **Audit fields** — CreatedBy, UpdatedBy, DeletedBy, timestamps
* ✅ **Soft delete** — data is never permanently removed (only admins can permanently delete)

### API & Architecture

* ✅ Clean Architecture — Domain, Application, Infrastructure, API layers
* ✅ CQRS with MediatR — commands and queries separated
* ✅ FluentValidation — request validation
* ✅ Explicit entity projections — transparent, allocation-light DTO mapping with no commercial mapper dependency
* ✅ Result pattern — consistent error handling
* ✅ API versioning — URL, header, query string
* ✅ OpenAPI document — Swagger UI at `/swagger` and **Scalar** UI at `/scalar` (Development), both JWT-aware
* ✅ Unified errors — every non-2xx response (exceptions, model validation, 401/404/405/429, concurrency conflicts) is RFC 9457 ProblemDetails (`application/problem+json`)

### Infrastructure

* ✅ PostgreSQL 16 — main and Hangfire databases
* ✅ Entity Framework Core 10 — code-first with migrations
* ✅ Hangfire — background job processing for reminders
* ✅ Self-hosted JWT — local accounts, PBKDF2-SHA256 password hashing, short-lived access tokens, rotating refresh tokens, role and tenant claims
* ✅ Auth endpoints — register, login, refresh, logout and current-user profile
* ✅ Serilog — structured logging (Console, File, Seq)
* ✅ Health checks — database, Hangfire, custom
* ✅ Rate limiting — sliding window per IP
* ✅ CORS — configurable allowed origins

### Testing

* ✅ Unit tests — Domain & Application (xUnit, Moq, FluentAssertions)
* ✅ Integration tests — Infrastructure & API (Testcontainers, Respawn, WebApplicationFactory)
* ✅ Testcontainers — real PostgreSQL container for integration tests
* ✅ Respawn — fast database cleanup between tests

### DevOps & Deployment

* ✅ Docker — multi-stage build with Docker Compose
* ✅ CI — GitHub Actions workflow (`.github/workflows/ci.yml`): Release build, unit tests, Testcontainers integration tests, TRX artifacts
* ✅ Production hardening — `appsettings.Production.json`, secrets via environment variables
* ✅ Reverse proxy ready — designed for Traefik or Nginx with Let's Encrypt

---

## 🏗️ Architecture Overview

```text
┌─────────────────┐     ┌─────────────────┐     ┌─────────────────┐     ┌─────────────────┐
│   Domain Layer  │────▶│ Application     │────▶│ Infrastructure  │────▶│ API Layer       │
│   (Pure C#)     │     │ Layer           │     │ Layer           │     │ (Controllers)   │
│                 │     │ (Use Cases)     │     │ (EF, Hangfire,  │     │                 │
│                 │     │                 │     │ JWT auth, etc.) │     │                 │
└─────────────────┘     └─────────────────┘     └─────────────────┘     └─────────────────┘
         ▲                       ▲                       ▲                       ▲
         └───────────────────────┴───────────────────────┴───────────────────────┘
                           Dependency Direction (Inward)
```

**Domain** — No external dependencies. Contains entities, value objects, enums, domain services, and domain events. <br/>
**Application** — Depends only on Domain. Contains MediatR handlers, DTOs, validators, mapping profiles, and repository interfaces.<br/>
**Infrastructure** — Implements Application interfaces. Contains EF Core DbContext, repositories, Hangfire jobs, self-hosted JWT configuration, email services, etc.<br/>
**API** — Entry point. Depends on Application and Infrastructure. Contains controllers, middleware, filters, and Swagger configuration.

---

## 🛠️ Technology Stack

| Category          | Technology                                            |
| ----------------- | ----------------------------------------------------- |
| Framework         | .NET 10                                               |
| Database          | PostgreSQL 16                                         |
| ORM               | Entity Framework Core 10                              |
| Authentication    | Self-hosted JWT (HS256) / JWT Bearer                  |
| Background Jobs   | Hangfire                                              |
| Mapping           | Explicit projections (`EntityMappings`)               |
| Validation        | FluentValidation                                      |
| CQRS / Mediator   | MediatR                                               |
| Logging           | Serilog (Console, File, Seq)                          |
| Testing           | xUnit, Moq, FluentAssertions, Testcontainers, Respawn |
| Containerization  | Docker / Docker Compose                               |
| API Documentation | Microsoft.AspNetCore.OpenApi + Swashbuckle / Swagger UI + Scalar |

---

## 📁 Project Structure

```text
SmartTaskManagement/
├── src/
│   ├── SmartTaskManagement.Domain/
│   ├── SmartTaskManagement.Application/
│   ├── SmartTaskManagement.Infrastructure/
│   └── SmartTaskManagement.API/
├── tests/
│   ├── SmartTaskManagement.Domain.UnitTests/
│   ├── SmartTaskManagement.Application.UnitTests/
│   ├── SmartTaskManagement.Infrastructure.IntegrationTests/
│   └── SmartTaskManagement.API.IntegrationTests/
├── scripts/
├── docker-compose.yml
├── Dockerfile
├── LICENSE
└── SmartTaskManagement.sln
```

---

## 🚀 Getting Started

### Prerequisites

* .NET 10 SDK
* Docker Desktop (or Docker Engine + Compose)

No external identity provider account is required. Authentication uses local accounts and self-issued JWTs.

---

### Quick Start (local development on Windows)

#### 1. Start PostgreSQL and Seq

From the project root:

```powershell
docker compose up -d postgres seq
```

PostgreSQL listens on `5432`; Seq UI is at http://127.0.0.1:8081. The first database
initialization creates both `SmartTaskManagement` and `Hangfire`.

#### 2. Configure the JWT signing key

For `dotnet run` / Visual Studio, keep the key in the .NET user-secrets store:

```powershell
dotnet user-secrets set "Jwt:SigningKey" "<replace-with-at-least-32-random-characters>" --project src/SmartTaskManagement.API/SmartTaskManagement.API.csproj
```

The key must be at least 32 bytes (UTF-8). The repository already contains a
`UserSecretsId` for the API project. For Docker Compose, the value comes from the
`JWT_KEY` variable in `.env` and is mapped to `Jwt__SigningKey` by the compose file.
If you do not have a `.env`, copy `.env.example` and replace `JWT_KEY` with your own
random value.

#### 3. Run the API

```powershell
dotnet run --project src/SmartTaskManagement.API/SmartTaskManagement.API.csproj
```

Swagger is available at http://127.0.0.1:5000/swagger. On startup in Development,
the API applies EF Core migrations, seeds sample data and schedules Hangfire jobs.
Scalar (a modern OpenAPI UI) is available at http://127.0.0.1:5000/scalar and reads the
same `/swagger/v1/swagger.json` document. Both UIs are mapped only in Development.

#### 4. Register and sign in

The auth endpoints are:

| Method | Route | Description |
|---|---|---|
| `POST` | `/api/v1/auth/register` | Create a local account (`email`, `password`, `fullName`, optional `workspaceName`) |
| `POST` | `/api/v1/auth/login` | Exchange email/password for an access token and refresh token |
| `POST` | `/api/v1/auth/refresh` | Rotate a refresh token; the old token is revoked |
| `POST` | `/api/v1/auth/logout` | Revoke the supplied refresh token |
| `GET` | `/api/v1/auth/me` | Current profile; send `Authorization: Bearer <accessToken>` |

The **first registered account** becomes `Admin` and joins the seeded default
tenant. Later accounts get the `User` role and their own workspace. Access tokens
expire after 15 minutes by default and refresh tokens after 7 days; refresh tokens
are stored only as SHA-256 hashes and are rotated on every use. Reusing an already
rotated refresh token revokes the user's remaining active refresh tokens.

Configuration lives under `Jwt` (`Issuer`, `Audience`, `AccessTokenMinutes`,
`RefreshTokenDays`, `ClockSkewSeconds`). `SigningKey` is intentionally not stored
in appsettings; use user-secrets or an environment variable.

#### 5. Work item assignment, state changes and filtering

All routes below require `Authorization: Bearer <accessToken>` and are scoped to the caller's tenant.

| Method | Route | Description |
|---|---|---|
| `GET` | `/api/v1/WorkItems` | Paged list. Query parameters: `pagination.PageNumber`, `pagination.PageSize`, `sorting.Field`, `sorting.Direction`, `filtering.Field`, `filtering.Operator`, `filtering.Value` |
| `POST` | `/api/v1/WorkItems` | Create a work item. Optional `assignedToUserId` must be an active user of the same tenant |
| `PATCH` | `/api/v1/WorkItems/{id}/state` | Change state: body `{ "newState": "InProgress" }` (string enum values) |
| `PUT` | `/api/v1/WorkItems/{id}/assignee` | Assign or unassign: body `{ "assigneeUserId": "<guid>" }`; `null` clears the assignee |

**State machine**

```text
Draft ──▶ InProgress / OnHold / Cancelled / Archived
InProgress ──▶ Completed / OnHold / Cancelled / Archived / Draft
Completed ──▶ Archived / Draft / InProgress
OnHold ──▶ InProgress / Cancelled / Archived
Cancelled ──▶ Draft / Archived
Archived ──▶ (terminal)
```

Invalid transitions return `400` with `success: false` and a message such as
`Cannot transition from Draft to Completed`.

**Assignment rules**

* Only an active user of the same tenant can be assigned; otherwise the request returns `400`
  (`Assignee must be an active user in the same tenant`).
* Work items in `Completed`, `Cancelled` or `Archived` state cannot be (re)assigned or unassigned.
* Assigning the current assignee again, or unassigning an unassigned item, is a no-op.
* Create, assign and unassign are all covered by the same validation.

**Filtering (`filtering.Field` / `filtering.Value`)**

| Field | Behaviour |
|---|---|
| `title` | Operators `Contains` / `StartsWith` / `Equals` |
| `state` | Enum name, case-insensitive (`Draft`, `InProgress`, `OnHold`, `Completed`, `Cancelled`, `Archived`) |
| `priority` | Enum name, case-insensitive (`Low`, `Medium`, `High`, `Critical`) |
| `dueDate` | Operators `GreaterThan` / `LessThan` / `Equals`. Known limitation (existing, not changed in this round): on a non-UTC host `DateTime.TryParse` yields `Local`/`Unspecified`, which Npgsql rejects for `timestamptz`; a `dueDate` filter with a valid date therefore currently returns 500. Invalid dates are ignored. Fix (TODO): parse with `DateTimeStyles.AdjustToUniversal | AssumeUniversal`. |
| `tag` (or `tags`) | Exact, **case-sensitive** tag match: `urgent` matches a tag `urgent` but not `urgent-2` or `URGENT`; the operator is ignored |
| `assignedTo` (aliases `assignedToUserId`, `assignee`, `assigneeId`) | A user id (GUID), or `unassigned` / `null` for work items without an assignee; operators `Equals` / `Contains`; any other value returns an empty list |

---

### Access the API

* Swagger UI: [http://127.0.0.1:5000/swagger](http://127.0.0.1:5000/swagger)
* Scalar UI: [http://127.0.0.1:5000/scalar](http://127.0.0.1:5000/scalar)
* OpenAPI document: [http://127.0.0.1:5000/swagger/v1/swagger.json](http://127.0.0.1:5000/swagger/v1/swagger.json)
* API Base URL: [http://127.0.0.1:5000](http://127.0.0.1:5000)
* Seq (logs): [http://localhost:8081](http://localhost:8081)
* Hangfire Dashboard: [http://127.0.0.1:5000/hangfire](http://127.0.0.1:5000/hangfire) (Admin role required)

### Error responses

Every non-2xx response uses RFC 9457 ProblemDetails with `Content-Type: application/problem+json`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The resource was modified by another request. Reload the latest version and try again.",
  "instance": "/api/v1/workitems/{id}",
  "errorCode": "CONCURRENCY_CONFLICT",
  "traceId": "0HN...:00000001",
  "timestamp": "2026-12-25T05:40:00.0000000Z"
}
```

Model validation failures return `ValidationProblemDetails` with the same standard members plus
`errors` (field → messages) and `errorCode: "VALIDATION_ERROR"`. Stable `errorCode` values:
`VALIDATION_ERROR`, `UNAUTHORIZED`, `FORBIDDEN`, `NOT_FOUND`, `CONFLICT`, `CONCURRENCY_CONFLICT`,
`RATE_LIMIT_EXCEEDED`, `INVALID_JSON`, `BAD_REQUEST`, `GENERIC_ERROR` (business-rule failures, HTTP 400),
`INTERNAL_SERVER_ERROR`. Successful (2xx) responses keep the existing `ApiResponse<T>` envelope
(`success`, `message`, `data`, `timestamp`) — this contract did not change.

Implementation: `ErrorHandling/ApiProblemDetails.cs` (factory and exception mapping),
`ErrorHandling/GlobalExceptionHandler.cs` (`IExceptionHandler`), `ErrorHandling/ProblemDetailsResult.cs`,
`[ApiController]` model-state factory, `UseStatusCodePages`, `TenantMiddleware` and the JWT challenge handler.
`DbUpdateConcurrencyException` is mapped to **409** `CONCURRENCY_CONFLICT`. See [`docs/TERMS.md`](docs/TERMS.md) for the glossary.

---

## 🧪 Testing

### Unit Tests

```bash
dotnet test tests/SmartTaskManagement.Domain.UnitTests
dotnet test tests/SmartTaskManagement.Application.UnitTests
```

Current status (2026-12-25): **Domain 54 + Application 23 = 77 unit tests passing**, plus
61 end-to-end HTTP checks covering registration/login, assignment/unassignment rules,
state transitions and query filters (tag / assignee / state) against the running API and PostgreSQL.

### Integration Tests (Docker required)

```bash
dotnet test tests/SmartTaskManagement.Infrastructure.IntegrationTests
dotnet test tests/SmartTaskManagement.API.IntegrationTests
```

Integration tests use Testcontainers — a real PostgreSQL (`postgres:16-alpine`) container is spun up
automatically per test fixture. Ensure Docker is running before execution. Each fixture applies EF Core
migrations to the throw-away database and uses Respawn to reset data between tests
(`__EFMigrationsHistory` is preserved). `SmartTaskManagement.API.IntegrationTests` boots the real
`Program` through a `CustomWebApplicationFactory`, so requests travel the full HTTP pipeline.

Coverage added in this round (56 integration tests):

| Test class | Tests | What it verifies |
|---|---|---|
| `ErrorHandlingTests` (API) | 11 | validation 400, duplicate registration 409, wrong password 401, protected endpoint without token 401, forbidden role 403, unknown route 404, wrong method 405, unsupported media type 415, business-rule failure 400 `GENERIC_ERROR`, unhandled exception 500 without leaking internals, `DbUpdateConcurrencyException` → 409 `CONCURRENCY_CONFLICT` — all ProblemDetails |
| `ScalarAndOpenApiTests` (API) | 2 | OpenAPI JSON is public and describes the real endpoints; `/scalar` redirects to `/scalar/` and the HTML references the OpenAPI document |
| `WorkItemStateMachineTests` (API) | 8 | allowed/forbidden transitions per state; invalid enum and negative hours rejected by model validation with ProblemDetails |
| `WorkItemAssignmentTests` (API) | 10 | assign/unassign rules (active same-tenant user, inactive user, other tenant, unknown user, completed/cancelled/archived items, on-hold allowed), create with assignee, cross-tenant isolation |
| `WorkItemFilteringTests` (API) | 6 | jsonb tag exact/case-sensitive matching and wildcard quoting, tag tenant scoping, assignee filter, state/priority/title filters, pagination and sorting |
| Infrastructure integration tests | 19 | migrations on an empty database (idempotent, indexes), repository pagination/tenant isolation/state/tag/assignee filters, `xmin` concurrency exception, JWT/password services, reminder background job |

Current status (2026-12-25): **Domain 54 + Application 23 + Infrastructure 19 + API 37 = 133 tests passing**
(Release build, executed with the xUnit console runner on this machine).

### Continuous Integration

`.github/workflows/ci.yml` runs on every `push` and `pull_request` on `ubuntu-latest`:

1. `actions/checkout` + `actions/setup-dotnet` (10.0.x)
2. `dotnet restore SmartTaskManagement.sln`
3. `dotnet build SmartTaskManagement.sln --no-restore -c Release`
4. `dotnet test` for Domain.UnitTests, Application.UnitTests, Infrastructure.IntegrationTests, API.IntegrationTests
   (`--no-build -c Release`, each writing a TRX file into `TestResults/`)
5. `actions/upload-artifact` (`if: always()`) uploads `TestResults/*.trx`

The hosted runner has Docker, so the Testcontainers-based integration suites need no local setup.
**Verified on GitHub Actions** — [run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646)
(pushed commit `7303b71`, 2026-12-25): **success**, all steps green — checkout, setup-dotnet 10.0.x, restore, Release build,
unit tests (Domain + Application) and integration tests (Testcontainers PostgreSQL). The job
"Build, unit tests, integration tests" ran from 13:47:21Z to 13:49:01Z (~1 min 40 s) on the hosted `ubuntu-latest` runner.

---

## 🤝 Contributing

We welcome contributions.

1. Fork the repository
2. Create a feature branch

   ```bash
   git checkout -b feature/amazing-feature
   ```
3. Commit your changes
4. Push to your branch
5. Open a Pull Request

Please read `CONTRIBUTING.md` for development guidelines.

---

## 📜 License

This project is licensed under the MIT License — see the `LICENSE` file for details.
You are free to use, modify, and distribute it for any purpose, including commercial applications.

---

## 🙏 Acknowledgements

* Clean Architecture by Robert C. Martin
* Jason Taylor’s Clean Architecture template
* ASP.NET Core authentication libraries and the open-source community
* All open-source libraries used in this project

---

## 📬 Contact & Community

Maintainer: **Your Name** — [your.email@example.com](mailto:emma.ejeagha@gmail.com)

* GitHub Issues — report bugs
* Discussions — start a discussion
* Twitter — @Emma_Ejeagha

If you find this project useful, consider giving it a ⭐.

---

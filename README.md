![CI](https://github.com/youssef142/EcommerceStore-API/actions/workflows/ci.yml/badge.svg)

# E-Commerce Store API

A RESTful e-commerce backend built with **ASP.NET Core (.NET 10)**. It started as an MVC web app and was redesigned as a stateless API so any front end (a React SPA is planned in a separate repo) can consume it.

It covers the full shop flow (catalog, guest and signed-in carts, checkout, orders, admin management) plus production-style concerns: **JWT authentication, layered caching with Redis, background jobs with Hangfire, rate limiting, structured logging and Docker Compose**.

**Live API:** https://ecommercestore-api-production.up.railway.app (hosted on Railway, PostgreSQL on Neon)

```bash
curl "https://ecommercestore-api-production.up.railway.app/api/products?pageSize=5"
curl "https://ecommercestore-api-production.up.railway.app/health"
```
Swagger and the Hangfire dashboard are enabled in Development only, so they are not exposed on the live URL.

---

## Features

**Shop**
- Product catalog with search, category filter, price range, sorting and pagination
- Guest carts (identified by an `X-Cart-Id` header) and user carts, merged automatically at login
- Checkout with transactional stock handling; orders can be cancelled and stock is restored
- Order history and order details (users only ever see their own orders)

**Admin** (role-based)
- Product and category management (soft delete), product image upload
- Order management and status updates
- Dashboard statistics

**Platform**
- JWT authentication with ASP.NET Core Identity, roles (`Admin`, `Customer`) and **Google sign-in** (ID-token validation)
- **Layered caching**: output cache + HybridCache (in-memory + Redis)
- **Background jobs** with Hangfire: order-confirmation and contact-form emails, low-stock alerts, pending-order checks and a daily guest-cart cleanup, with automatic retries
- Rate limiting on login, register and contact endpoints
- Global exception handling with RFC 7807 problem responses
- Swagger/OpenAPI (Development), Serilog logging (console everywhere; rolling file and Seq in Development)
- **Two databases by environment**: SQL Server in Development, PostgreSQL in production (Neon), each with its own EF Core migrations
- Docker Compose setup for development and production-style runs; deployed on Railway

---

## Architecture

```mermaid
flowchart LR
    SPA["Front end (React, separate repo)"] -->|"HTTPS + JWT / X-Cart-Id"| API["ASP.NET Core Web API"]
    API -->|"catalog GET"| OC["Output cache (60 s)"]
    OC -->|miss| HC["HybridCache: memory (L1)"]
    HC -->|miss| RD[("Redis (L2)")]
    HC -->|miss| DB[("SQL Server (dev) / PostgreSQL (prod)")]
    API -->|"Enqueue"| HF["Hangfire workers"]
    HF --> DB
    HF --> SMTP["SMTP email"]
```

**Layers:** `Controllers` (HTTP only) → `Services` (business logic) → `Repositories` + `UnitOfWork` (data access) → EF Core.
Entities never leave the API: controllers map them to DTOs.

### Project structure

```
EcommerceStore/
├── Controllers/            Public API (+ Admin/ for role-protected endpoints)
├── Dtos/                   Request/response models and mapping
├── Infrastructure/         Base controller, exception handler, JWT service, cache helpers
├── Jobs/                   Hangfire background jobs
├── Models/                 EF Core entities, DbContexts, seed data
├── Migrations/             SQL Server (dev) and PostgreSQL (prod) migrations
├── Repositories/           Generic + specific repositories, Unit of Work
├── Services/               Business logic, email, image storage
└── wwwroot/
    ├── images/products/    Seeded product images (committed)
    └── uploads/products/   Admin uploads (git-ignored)
```

---

## Tech stack

| Area | Technology |
|---|---|
| Framework | ASP.NET Core Web API, .NET 10, C# |
| Data | Entity Framework Core 10 (Code-First), SQL Server (development), PostgreSQL via Npgsql (production, Neon) |
| Auth | ASP.NET Core Identity, JWT bearer, Google ID-token sign-in |
| Caching | Output caching (tags), HybridCache, Redis |
| Background jobs | Hangfire (SQL Server storage in development, in-memory in production) |
| Email | MailKit (SMTP) |
| Logging | Serilog (console; rolling file and Seq in Development) |
| API docs | Swagger / Swashbuckle |
| DevOps | Docker, Docker Compose (health checks, named volumes), GitHub Actions CI, Railway (hosting), Neon (PostgreSQL) |
| Patterns | Repository, Unit of Work, Service layer, DTOs, dependency injection |

---

## Getting started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Docker Desktop (for the Docker route, or just to run Redis/SQL Server)
- SQL Server (local) if you run without Docker
- PostgreSQL is **not** needed locally: it is only used when the app runs outside Development

### Option A: Docker (recommended)

1. Copy the example environment files and set a strong password:
   ```bash
   cp .env.app.dev.example .env.app.dev
   cp .env.db.dev.example .env.db.dev
   ```
   `.env.db.dev` holds the SQL Server `sa` password. `.env.app.dev` holds the app settings: `ConnectionStrings__SqlServerConnection` (use the same password), the Redis connection string and job settings. Both are git-ignored.
2. Start the stack (API + SQL Server + Redis):
   ```bash
   docker compose -f docker-compose.yml -f docker-compose.dev.yml up --build
   ```
3. Open:
   - API: `http://localhost:8080`
   - Swagger: `http://localhost:8080/swagger`
   - Hangfire dashboard (Development only): `http://localhost:8080/hangfire`

The app applies EF Core migrations and seeds demo data on startup.

### Option B: run locally

```bash
cd EcommerceStore
dotnet user-secrets set "Jwt:Key" "<a random string, 32+ characters>"   # Development has a dev-only fallback
dotnet run
```
Redis is optional locally. Without `ConnectionStrings:Redis`, the cache runs in memory only. To use Redis:
```bash
docker run -d --name redis -p 6379:6379 redis:7-alpine
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,abortConnect=false"
```
The app logs `Cache provider: Redis` (or `in-memory`) at startup.

### Production-style run
```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```
Copy `.env.example` to `.env` and set `JWT_KEY`, `CORS_ORIGIN` and `POSTGRES_PASSWORD`.

This starts the API, a **PostgreSQL 17** container (data in the `pgdata` volume, no published port, health-checked before the API starts) and Redis as a cache-only container (no persistence, 128 MB, LRU eviction). Uploads use a named volume. The app applies the PostgreSQL migrations on startup.

---

## Deployment (Railway + Neon)

The live API runs from the repository's `Dockerfile` (`production` stage) on Railway, with PostgreSQL on Neon. Railway ignores the compose files and reads its variables from the service settings:

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Jwt__Key` | Random string, 32+ characters |
| `ConnectionStrings__PostgresConnection` | Npgsql format: `Host=<neon-host>;Database=<db>;Username=<user>;Password=<pwd>;SSL Mode=Require`. Use Neon's **direct** (non-pooler) host, because the app runs migrations on startup |
| `Cors__Origins__0` | Front-end origin |
| `App__PublicBaseUrl` | `https://ecommercestore-api-production.up.railway.app` |
| `Smtp__*`, `Contact__SupportEmail` | Email delivery |

Notes:
- **Redis is optional.** Leave `ConnectionStrings__Redis` empty and the cache runs in memory only (the startup log shows `Cache provider: in-memory`).
- **Hangfire uses in-memory storage in production**, so queued jobs are lost on restart and the recurring cleanup job re-registers at startup. This also lets Neon's free compute suspend when idle; polling a database-backed Hangfire store would keep it awake.
- **Logs:** Railway collects the console output. Use the service's *Deployments* tab (Deploy Logs) or `railway logs`.
- Uploaded images are stored on the container's file system. Mount a Railway volume at `/app/wwwroot/uploads` if they must survive redeploys.

---

## Configuration

Settings come from `appsettings.json`, user secrets or environment variables (`__` replaces `:`).

| Setting | Purpose |
|---|---|
| `Jwt:Key` / `Jwt:Issuer` / `Jwt:Audience` / `Jwt:ExpiryMinutes` | Token signing and lifetime (key must be 32+ characters) |
| `ConnectionStrings:SqlServerConnection` | Database in Development (SQL Server) |
| `ConnectionStrings:PostgresConnection` | Database outside Development (PostgreSQL) |
| `ConnectionStrings:Redis` | Redis for HybridCache. Empty = in-memory only |
| `Cors:Origins` | Allowed front-end origins (array) |
| `App:PublicBaseUrl` | Public URL used to build image URLs (set in production) |
| `Authentication:Google:ClientId` | Enables `POST /api/auth/google` |
| `Smtp:*` and `Contact:SupportEmail` | Email delivery. In Development, unsent emails are logged instead |
| `Images:MaxBytes` | Maximum upload size |

> Never commit real secrets. Use user-secrets locally and environment variables or a secret store in deployment.

---

## API overview

| Area | Endpoints |
|---|---|
| Auth | `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/google`, `GET /api/auth/me` |
| Products | `GET /api/products` (`searchTerm`, `categoryId`, `minPrice`, `maxPrice`, `sortBy`, `pageNumber`, `pageSize`), `GET /api/products/{id}` |
| Categories | `GET /api/categories` |
| Cart (guest or user) | `GET /api/cart`, `GET /api/cart/count`, `POST /api/cart/items`, `PUT /api/cart/items/{productId}`, `DELETE /api/cart/items/{productId}`, `DELETE /api/cart` |
| Orders (signed in) | `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders`, `POST /api/orders/{id}/cancel` |
| Contact | `POST /api/contact` |
| Admin (role `Admin`) | `/api/admin/products` (CRUD + `POST {id}/image`), `/api/admin/categories` (CRUD), `/api/admin/orders`, `GET /api/admin/dashboard` |

Errors are returned as RFC 7807 problem JSON. Enums are serialized as strings.

**Guest carts:** the client generates a GUID once, stores it, and sends it as `X-Cart-Id`. When the user logs in or registers, passing `guestCartId` merges the guest cart into the user's cart.

### Try it

```bash
# browse
curl "http://localhost:8080/api/products?pageSize=5"

# guest cart
CART=$(uuidgen)
curl -X POST http://localhost:8080/api/cart/items \
  -H "Content-Type: application/json" -H "X-Cart-Id: $CART" \
  -d '{"productId":1,"quantity":2}'

# register (merges the guest cart)
curl -X POST http://localhost:8080/api/auth/register \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"me@example.com\",\"password\":\"Passw0rd\",\"guestCartId\":\"$CART\"}"
```

---

## Caching

Two layers cache only the public catalog; everything private is never cached.

| Layer | Caches | Lifetime |
|---|---|---|
| **Output cache** (HTTP response, in memory, tagged `catalog`) | `GET /api/products`, `GET /api/products/{id}`, `GET /api/categories` | 60 s |
| **HybridCache** (memory L1 + **Redis** L2) | `product:{id}`, `categories` | 5 / 10 min in Redis, 1 / 2 min in memory |

- **Never cached:** cart, checkout/orders, authentication/account and admin endpoints (`Cache-Control: no-store`).
- **Custom output-cache policy:** the built-in policy skips requests that carry an `Authorization` header, so a small policy caches the catalog for signed-in users too. It only stores 200 responses and never stores cookies.
- **Invalidation:** after product/category writes, image upload, checkout and order cancellation (stock changes), one `CatalogCache` helper clears the data layer first and then the HTTP layer.
- **Resilience:** cache failures are logged and treated as misses, so Redis being down does not break reads.
- **Cache-key safety:** only whitelisted query parameters and the `Origin` header vary the cache key.

---

## Background jobs

[Hangfire](https://www.hangfire.io/) runs work outside the request:

| Job | Trigger | Notes |
|---|---|---|
| Order confirmation email | After a successful checkout | Fire-and-forget, 5 retries with back-off |
| Contact form email | `POST /api/contact` (returns `202 Accepted`) | Same retry policy |
| Low-stock alert | After checkout, for products at or below `Inventory:LowStockThreshold` | Same retry policy |
| Pending-order check | Scheduled after an order is placed (`Jobs:PendingOrderAlertHours`) | Flags orders that are still pending |
| Guest cart cleanup | Recurring, daily at 03:00 UTC | Deletes abandoned guest carts (`Jobs:GuestCartRetentionDays`) |

Storage is SQL Server in Development (jobs survive restarts) and in-memory in production. The dashboard is exposed at `/hangfire` **in Development only**.

---

## Security notes

- JWT bearer authentication; passwords hashed by ASP.NET Core Identity; account lockout after repeated failures
- Rate limiting on `register`, `login`, `google` and `contact`
- Order ownership is enforced (other users' orders return 404)
- Uploaded images are validated by file signature (JPEG, PNG, WebP), size-limited and renamed
- Request DTOs prevent over-posting; entities are never exposed
- A demo admin account is seeded by `DbInitializer`. **Change its password (or seed only in Development) before any real deployment.**

---

## Database migrations

The project keeps one migration set per provider: SQL Server for Development and PostgreSQL for production. Whenever you change an entity, add a migration to **both**.

```bash
# SQL Server (Development)
dotnet ef migrations add <Name> --context SqlServerDbContext --output-dir Migrations/SqlServerMigrations

# PostgreSQL (the app registers it only outside Development, so run the tools in that mode).
# A live PostgreSQL server is NOT needed: the tools only read the model.
export ASPNETCORE_ENVIRONMENT=Production
export Jwt__Key="temporary-key-for-ef-tools-0123456789abcdef"
export ConnectionStrings__PostgresConnection="Host=localhost;Database=x;Username=x;Password=x"
dotnet ef migrations add <Name> --context PostgresDbContext --output-dir Migrations/PostgresMigrations
```
(PowerShell: `$env:ASPNETCORE_ENVIRONMENT="Production"` and so on for each variable.)
Check for drift with `dotnet ef migrations has-pending-model-changes --context <Context>`. Migrations are applied automatically on startup.


## License

This project is licensed under the MIT License.

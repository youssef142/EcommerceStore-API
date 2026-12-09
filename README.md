![CI](https://github.com/youssef142/EcommerceStore-API/actions/workflows/ci.yml/badge.svg)

# E-Commerce Store API

A RESTful e-commerce backend built with **ASP.NET Core (.NET 10)**. It started as an MVC web app and was redesigned as a stateless API so any front end (a React SPA is planned in a separate repo) can consume it.

It covers the full shop flow (catalog, guest and signed-in carts, checkout, orders, admin management) plus production-style concerns: **JWT authentication, layered caching with Redis, background jobs with Hangfire, rate limiting, structured logging and Docker Compose**.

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
- **Background jobs** with Hangfire: order-confirmation and contact-form emails with automatic retries
- Rate limiting on login, register and contact endpoints
- Global exception handling with RFC 7807 problem responses
- Swagger/OpenAPI (Development), Serilog logging (console, file, Seq)
- Docker Compose setup for development and production-style runs

---

## Architecture

```mermaid
flowchart LR
    SPA["Front end (React, separate repo)"] -->|"HTTPS + JWT / X-Cart-Id"| API["ASP.NET Core Web API"]
    API -->|"catalog GET"| OC["Output cache (60 s)"]
    OC -->|miss| HC["HybridCache: memory (L1)"]
    HC -->|miss| RD[("Redis (L2)")]
    HC -->|miss| DB[("SQL Server")]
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
├── Migrations/             SQL Server and SQLite migrations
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
| Data | Entity Framework Core 10 (Code-First), SQL Server (development), SQLite (temporary production profile) |
| Auth | ASP.NET Core Identity, JWT bearer, Google ID-token sign-in |
| Caching | Output caching (tags), HybridCache, Redis |
| Background jobs | Hangfire (SQL Server storage in development, in-memory otherwise) |
| Email | MailKit (SMTP) |
| Logging | Serilog (console, rolling file, Seq) |
| API docs | Swagger / Swashbuckle |
| DevOps | Docker, Docker Compose (health checks, named volumes) |
| Patterns | Repository, Unit of Work, Service layer, DTOs, dependency injection |

---

## Getting started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Docker Desktop (for the Docker route, or just to run Redis/SQL Server)
- SQL Server (local) if you run without Docker

### Option A: Docker (recommended)

1. Copy the example environment file and set a strong password:
   ```bash
   cp .env.dev.example .env.dev
   ```
   `.env.dev` holds the SQL Server password, the SQL Server connection string and the Redis connection string. It is git-ignored.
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
Required variables: `JWT_KEY`, and `CORS_ORIGIN` if you use it in your compose file. Redis runs as a cache-only container (no persistence, 128 MB, LRU eviction); uploads use a named volume.

---

## Configuration

Settings come from `appsettings.json`, user secrets or environment variables (`__` replaces `:`).

| Setting | Purpose |
|---|---|
| `Jwt:Key` / `Jwt:Issuer` / `Jwt:Audience` / `Jwt:ExpiryMinutes` | Token signing and lifetime (key must be 32+ characters) |
| `ConnectionStrings:SqlServerConnection` | Database in Development |
| `ConnectionStrings:SqliteConnection` | Database outside Development |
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

Storage is SQL Server in Development (jobs survive restarts) and in-memory elsewhere while the production database is temporary. The dashboard is exposed at `/hangfire` **in Development only**.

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

```bash
# SQL Server (Development)
dotnet ef migrations add <Name> --context SqlServerDbContext --output-dir Migrations/SqlServerMigrations

# SQLite (the app registers it only outside Development, so run the tools in that mode)
export ASPNETCORE_ENVIRONMENT=Production Jwt__Key="temporary-key-for-ef-tools-0123456789abcdef"
dotnet ef migrations add <Name> --context SqliteDbContext --output-dir Migrations/SqliteMigrations
```
(PowerShell: `$env:ASPNETCORE_ENVIRONMENT="Production"; $env:Jwt__Key="..."`.)
Check for drift with `dotnet ef migrations has-pending-model-changes --context <Context>`.


## License

This project is licensed under the MIT License.

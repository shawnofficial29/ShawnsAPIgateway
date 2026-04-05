# Shawn's API Gateway

.NET 8 solution: a **YARP** reverse-proxy gateway with **three** sample backend APIs, optional **Auth0** JWT validation at the edge, **rate limiting** (in-memory or **Redis**), **Serilog** JSON logging, **liveness/readiness** health checks, **Docker** images, **Docker Compose** (+ optional **Nginx**).

[![Build](https://github.com/shawnofficial29/ShawnsAPIGateway/actions/workflows/dotnet.yml/badge.svg)](https://github.com/shawnofficial29/ShawnsAPIGateway/actions/workflows/dotnet.yml)

## What this project implements

| Area | Implementation |
|------|----------------|
| Multi-service API | Three minimal APIs (`Api1`–`Api3`) on ports **5001**–**5003** |
| API gateway | **Gateway** on **5000** by default; **YARP** routes `/api/service-a`, `/api/service-b`, `/api/service-c` to backends with path transforms |
| Request forwarding | Method, query, body; **X-Correlation-Id** generated/propagated to downstream |
| Authentication | **JWT Bearer** via **Auth0** (`Auth0:Domain`, `Auth0:Audience`) when configured; proxied routes require auth |
| Rate limiting | **Fixed window** per IP; **Redis**-backed counters when `ConnectionStrings:Redis` is set |
| Caching / Redis | Redis used for **distributed rate limit** keys (not response caching) |
| Observability | **Serilog** compact JSON; `/health` (live), `/health/ready` (backends + Redis) |
| Security headers | Custom middleware (X-Content-Type-Options, X-Frame-Options, Referrer-Policy); **CORS** from config |
| Containers | **Dockerfile** per project; **docker-compose** wires gateway, APIs, Redis, Nginx |
| Secrets | **User secrets** / env vars for Auth0 and Redis — **never committed** |

## Architecture

```mermaid
flowchart LR
  subgraph clients [Clients]
    C[HTTP_client]
  end
  subgraph local [Local_dev]
    G[Gateway]
    A1[Api1_5001]
    A2[Api2_5002]
    A3[Api3_5003]
    R[(Redis_optional)]
  end
  Auth0[Auth0]
  C --> G
  G --> A1
  G --> A2
  G --> A3
  G --> R
  Auth0 -.->|JWT_JWKS| G
```

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) — optional for Compose; required if you use **Redis** at `localhost:6379` via a container
- [Auth0](https://auth0.com/) free tenant — optional until you enable JWT on the gateway

## Build

```bash
dotnet build ShawnApiGateway.sln -c Release
```

CI runs the same on **push** / **PR** (see [.github/workflows/dotnet.yml](.github/workflows/dotnet.yml)).

## Run locally (development)

1. Start the three APIs (separate terminals):

   ```bash
   dotnet run --project src/Api1/Api1.csproj
   dotnet run --project src/Api2/Api2.csproj
   dotnet run --project src/Api3/Api3.csproj
   ```

2. Start the gateway:

   ```bash
   dotnet run --project src/Gateway/Gateway.csproj
   ```

   Default URL: **http://localhost:5000** (see [launchSettings](src/Gateway/Properties/launchSettings.json)).

3. **If port 5000 fails on Windows** (nothing listening / connection refused), bind another port:

   ```bash
   dotnet run --project src/Gateway/Gateway.csproj --urls "http://localhost:5080"
   ```

   Use that port in all URLs below instead of `5000`.

### Smoke tests

Replace `PORT` with `5000` or your chosen port (e.g. `5080`).

| Check | URL / action |
|-------|----------------|
| Liveness | `GET http://localhost:PORT/health` → `{ "status": "live" }` |
| Readiness | `GET http://localhost:PORT/health/ready` → JSON with `api1` / `api2` / `api3` (and `redis` if Redis is configured) |
| Routing | `GET http://localhost:PORT/api/service-a/api/whoami` → Api1 (anonymous if Auth0 not configured) |
| Echo | `POST http://localhost:PORT/api/service-c/api/echo` with a body → Api3 echoes |

## Auth0 (JWT at the gateway)

1. **Auth0 Dashboard** → **Applications** → **APIs** → **Create API**  
   - Note the **Identifier** (this is your **audience**), e.g. `https://shawn-api-gateway`.

2. **Applications** → **Create Application** → type **Machine to Machine** → authorize it for **your API** and grant at least one **permission** (define permissions under the API’s **Permissions** tab if the list is empty).

3. Configure the gateway (**do not commit** secrets):

   ```bash
   dotnet user-secrets set "Auth0:Domain" "your-tenant.us.auth0.com" --project src/Gateway/Gateway.csproj
   dotnet user-secrets set "Auth0:Audience" "https://your-api-identifier" --project src/Gateway/Gateway.csproj
   ```

4. Restart the gateway.

5. Obtain an **access token** (client credentials), then call the gateway:

   ```http
   Authorization: Bearer <access_token>
   ```

### End-to-end token test (PowerShell)

After setting user secrets and restarting the gateway:

```powershell
$tenant = "your-tenant.us.auth0.com"
$body = @{
  client_id     = "YOUR_M2M_CLIENT_ID"
  client_secret = "YOUR_M2M_CLIENT_SECRET"
  audience      = "https://your-api-identifier"
  grant_type    = "client_credentials"
} | ConvertTo-Json

$r = Invoke-RestMethod -Uri "https://$tenant/oauth/token" -Method Post -Body $body -ContentType "application/json"

curl.exe -H "Authorization: Bearer $($r.access_token)" http://localhost:5000/api/service-a/api/whoami
```

- **401** without `Authorization` on proxied routes when Auth0 is configured = expected.  
- **200** with a valid **access token** for your API audience = JWT validation working.

Auth0’s **Quickstart** for your M2M app also shows a **cURL** example; on Windows prefer **`curl.exe`** instead of `curl`.

## Redis and rate limiting

- **No** `ConnectionStrings:Redis`: in-memory **fixed-window** rate limiter per IP on proxied routes.
- **With** Redis (`localhost:6379` locally, or a cloud URL such as Upstash `rediss://...`): Redis-backed rate limiting and a **`redis`** entry on `/health/ready`.

```bash
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379" --project src/Gateway/Gateway.csproj
```

If this is set, run Redis (e.g. `docker run -d -p 6379:6379 redis:7-alpine`) before starting the gateway.

## Docker

From the repository root:

```bash
docker compose up --build
```

- Gateway: **http://localhost:5000** (host → container `8080`)
- Nginx in front of the gateway: **http://localhost:8080**
- Redis: **localhost:6379**

Set `Auth0__Domain` and `Auth0__Audience` in [docker-compose.yml](docker-compose.yml) (or an env file) for JWT enforcement in containers.

## Deployment (Render, AWS EC2, Oracle Cloud, etc.)

- Publish: `dotnet publish -c Release` per project, or deploy the Docker images.
- Configure: `ConnectionStrings__Redis`, `Auth0__Domain`, `Auth0__Audience`, and `ReverseProxy__Clusters__...` / `Backends__Api*` for real service URLs.
- Keep secrets in the host’s secret manager.

## Technologies

Libraries and patterns used in this repo (for orientation when reading the code):

- C#, **.NET 8**, **ASP.NET Core**, minimal APIs, middleware pipeline  
- **YARP**: clusters, routes, path transforms, forwarded headers  
- **OAuth 2.0 / OIDC**: JWT validation, **Auth0**, client-credentials flow  
- **Rate limiting**, optional **Redis** (StackExchange.Redis)  
- **Health checks** (liveness vs readiness)  
- **Structured logging** (Serilog)  
- **Docker**, **Docker Compose**, **Nginx** in Compose  
- **GitHub Actions** for `dotnet build` on push/PR  

## Security

Auth0, Redis URLs, and other secrets belong in **user secrets**, **environment variables**, or your host’s secret store — not in git. [appsettings.json](src/Gateway/appsettings.json) uses empty placeholders by design.

## Local run verification (screenshots)

The images below were taken while running this solution on a developer machine. They document **what was run** and act as **evidence** that routing, health checks, Auth0 client-credentials, JWT validation at the gateway, and a Release build all work as intended. **Tokens and client secrets are redacted** in the captures; they are not stored in the repository.

To refresh these files from Cursor’s local asset cache (Windows; long paths supported), run:

`python scripts/copy_screenshots_to_docs.py`

---

### 1. Auth0 client credentials token request (PowerShell)

![Auth0 client credentials token request in PowerShell](docs/screenshots/01-auth0-client-credentials.png)

**What I did:** In PowerShell I set my Auth0 tenant, built a JSON body with the M2M application’s `client_id`, `client_secret`, audience `https://shawn-api-gateway`, and `grant_type` `client_credentials`, then called `Invoke-RestMethod` against `https://<tenant>/oauth/token` and printed `access_token`.

**What this shows:** The identity provider accepts the machine-to-machine application and returns an **access token** for my API audience. That is the same OAuth 2.0 flow the gateway relies on when clients send a Bearer JWT.

---

### 2. Authenticated request through the gateway to Api1 (JWT Bearer)

![curl with JWT Bearer through gateway to Api1 whoami](docs/screenshots/02-jwt-bearer-gateway-api1.png)

**What I did:** With Api1–Api3 and the Gateway running, I called `curl.exe` against `http://localhost:5080/api/service-a/api/whoami` with header `Authorization: Bearer <access_token>` (token from step 1).

**What this shows:** The **gateway validated the JWT** and forwarded the request to the **service-a** route; the response `{"service":"Api1"}` proves **YARP routing** and **end-to-end auth** to the correct backend.

---

### 3. Four .NET services running locally (Api1, Api2, Api3, YARP Gateway)

![Four terminals: Api1 Api2 Api3 and Gateway with YARP](docs/screenshots/03-four-services-yarp-gateway.png)

**What I did:** I opened four terminals, `cd`’d to the solution root, and ran `dotnet run` for `src/Api1`, `src/Api2`, `src/Api3`, and `src/Gateway` so each process stayed up with its own listening URL.

**What this shows:** A **multi-service** setup: backends on **5001–5003** and the gateway loading **YARP** configuration. This matches how the gateway is meant to be exercised in development.

---

### 4. Gateway readiness probe — Redis and Api1–Api3 healthy

![Browser JSON for GET /health/ready on localhost:5000](docs/screenshots/04-health-ready-redis-apis.png)

**What I did:** With all services and Redis running, I opened `http://localhost:5000/health/ready` in a browser.

**What this shows:** The gateway’s **readiness** endpoint aggregates checks: **redis**, **api1**, **api2**, **api3** all **Healthy**. That confirms the gateway can reach its dependencies before you treat the stack as “ready.”

---

### 5. Release build — entire solution

![dotnet build ShawnApiGateway.sln Release succeeded](docs/screenshots/05-release-build-succeeded.png)

**What I did:** From the solution root I ran `dotnet build ShawnApiGateway.sln -c Release`.

**What this shows:** **Api1**, **Api2**, **Api3**, and **Gateway** all compile in **Release** with **0 errors** and **0 warnings**, i.e. the full solution is in a shippable configuration from a build perspective.

---

## Solution layout

| Path | Role |
|------|------|
| [ShawnApiGateway.sln](ShawnApiGateway.sln) | Solution |
| [src/Gateway](src/Gateway) | YARP, JWT, rate limits, Serilog, health |
| [src/Api1](src/Api1)–[Api3](src/Api3) | Sample backends |
| [docker-compose.yml](docker-compose.yml) | Full stack + Redis + optional Nginx |
| [nginx/nginx.conf](nginx/nginx.conf) | Reverse proxy to gateway |
| [docs/screenshots/](docs/screenshots/) | Local verification images (see README section) |

## License

No license file is included yet. Add a `LICENSE` file if you want to specify terms for reuse.

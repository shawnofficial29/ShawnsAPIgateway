# Shawn's API Gateway

I built a **.NET 8** solution that acts as an **API gateway** in front of **three** small backend APIs. The gateway uses **YARP** for reverse proxying, optional **Auth0** JWT validation, **rate limiting** (in-memory or **Redis**), **Serilog** JSON logging, **liveness/readiness** health checks, and **Docker** / **Docker Compose** (with optional **Nginx**). I host the code on **GitHub** and wired **GitHub Actions** so every push builds the full solution.

[![Build](https://github.com/shawnofficial29/ShawnsAPIGateway/actions/workflows/dotnet.yml/badge.svg)](https://github.com/shawnofficial29/ShawnsAPIGateway/actions/workflows/dotnet.yml)

## What I built

| Area | What I did |
|------|------------|
| Backends | Implemented **three** minimal APIs (`Api1`–`Api3`) on **5001–5003** with health and echo-style endpoints. |
| Gateway | Implemented a **Gateway** on **5000** by default (I used **5080** on my machine when 5000 was unavailable). **YARP** routes `/api/service-a`, `/api/service-b`, and `/api/service-c` to the right service with path prefix stripping. |
| Forwarding | Forwarded method, query string, and body; added **X-Correlation-Id** middleware and forwarded that header downstream. |
| Auth | Integrated **Auth0**: JWT Bearer validation using my tenant and API **audience**; when configured, proxied routes require a valid **access token**. I used a **Machine-to-Machine** app and the **client credentials** flow to test locally. |
| Rate limiting | Added ASP.NET Core **fixed-window** rate limiting per IP; when I set **Redis**, I switched to **Redis-backed** counters for distributed-style limits. |
| Redis | Used **Redis** for rate-limit keys (not response caching). I ran Redis in **Docker** locally and pointed the gateway at `localhost:6379` via **user secrets**. |
| Observability | Added **Serilog** compact JSON logs and **health** endpoints: **`/health`** for liveness and **`/health/ready`** for readiness (backends + Redis). |
| Security | Added middleware for common security headers and **CORS** from configuration. |
| Containers | Wrote a **Dockerfile** for each project and a **docker-compose** file that runs gateway, APIs, Redis, and optional Nginx. |
| Secrets | Stored **Auth0** and **Redis** settings in **dotnet user-secrets** locally — nothing sensitive is committed; **appsettings** only has placeholders. |
| CI | Added a **GitHub Actions** workflow that runs **`dotnet build`** on push/PR. |

## How I structured it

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

## What I ran and verified locally

I typically started **four** processes: **Api1**, **Api2**, **Api3**, and **Gateway** (`dotnet run` per project). I confirmed **liveness** at **`/health`** and **readiness** at **`/health/ready`** (including **redis** and **api1–api3** when Redis and all APIs were up). I exercised routing through the gateway to each backend (e.g. **`/api/service-a/api/whoami`** → **Api1**).

I integrated **Auth0** with my own API identifier and M2M application, stored **Domain** and **Audience** in user secrets, obtained an **access token** with **Invoke-RestMethod** against the token endpoint, and called the gateway with **`curl.exe`** and **`Authorization: Bearer`**. A **401** without a token and **200** with a valid token matched what I expected.

I ran **`dotnet build ShawnApiGateway.sln -c Release`** and got **Build succeeded** with **zero errors and zero warnings** across **Api1**, **Api2**, **Api3**, and **Gateway**.

I also brought up **Docker Compose** to mirror a containerized layout (gateway on host port **5000**, Nginx on **8080**, Redis on **6379**). I have not deployed this to a cloud provider yet; the compose file and env-var patterns are there for when I do.

## Tech I used

- **C#**, **.NET 8**, **ASP.NET Core** (minimal APIs, middleware)  
- **YARP** (clusters, routes, transforms)  
- **OAuth 2.0 / OIDC**, **Auth0**, JWT Bearer, client credentials  
- **Rate limiting**, **StackExchange.Redis**  
- **Health checks** (live vs ready)  
- **Serilog**  
- **Docker**, **Docker Compose**, **Nginx**  
- **Git**, **GitHub**, **GitHub Actions**

## How I handled secrets

I kept **Auth0** and **Redis** connection details out of the repository — **user secrets** locally, and the same values would go in environment variables or a host secret store in production. [appsettings.json](src/Gateway/appsettings.json) intentionally leaves empty placeholders.

## Screenshots (proof of my local run)

These are captures from **my** machine while everything was working. Sensitive values (**client_secret**, **tokens**) are **redacted** in the images; they are not in git.

---

### 1. Auth0 client credentials (PowerShell)

![Auth0 client credentials token request in PowerShell](docs/screenshots/01-auth0-client-credentials.png)

I used PowerShell to POST to my Auth0 tenant’s **`/oauth/token`** with **`client_credentials`**, my M2M **client_id** / **client_secret**, and audience **`https://shawn-api-gateway`**, then read **`access_token`** from the response. This proved my M2M app is authorized for my API and that I can mint tokens the same way a service client would.

---

### 2. JWT through the gateway to Api1

![curl with JWT Bearer through gateway to Api1 whoami](docs/screenshots/02-jwt-bearer-gateway-api1.png)

With all services running, I called **`http://localhost:5080/api/service-a/api/whoami`** using **`curl.exe`** and a **Bearer** token from the previous step. The **`{"service":"Api1"}`** response showed the gateway **validated the JWT** and **routed** to the right backend.

---

### 3. Four services running at once

![Four terminals: Api1 Api2 Api3 and Gateway with YARP](docs/screenshots/03-four-services-yarp-gateway.png)

I ran **dotnet** for **Api1**, **Api2**, **Api3**, and **Gateway** in separate terminals. The logs show listening URLs **5001–5003** and the gateway loading **YARP** configuration — my usual layout for end-to-end tests.

---

### 4. Readiness: Redis + three APIs healthy

![Browser JSON for GET /health/ready on localhost:5000](docs/screenshots/04-health-ready-redis-apis.png)

I opened **`http://localhost:5000/health/ready`** in a browser while Redis and all backends were up. The JSON shows **redis**, **api1**, **api2**, and **api3** all **Healthy** — confirmation my readiness checks and wiring worked.

---

### 5. Release build of the full solution

![dotnet build ShawnApiGateway.sln Release succeeded](docs/screenshots/05-release-build-succeeded.png)

I built **`ShawnApiGateway.sln`** in **Release**. The output shows all four projects compiling cleanly with **no errors or warnings**.

---

### 6. GitHub Actions — CI build on GitHub’s runners

![GitHub Actions: successful Build workflow run](docs/screenshots/06-github-actions-build-success.png)

After I pushed to **`main`**, the **Build** workflow (see [.github/workflows/dotnet.yml](.github/workflows/dotnet.yml)) ran on GitHub. The run I captured shows the **`build`** job **succeeded**: **checkout**, **Setup .NET 8**, **Restore**, and **Build** all completed with green checks (about **23s** total). That matches what I already verify locally with **`dotnet build`**, but proves the same solution also compiles in a clean **Ubuntu** CI environment.

---

## Repo layout

| Path | What it is |
|------|------------|
| [ShawnApiGateway.sln](ShawnApiGateway.sln) | Solution file |
| [src/Gateway](src/Gateway) | Gateway: YARP, JWT, rate limits, Serilog, health |
| [src/Api1](src/Api1)–[Api3](src/Api3) | My three sample APIs |
| [docker-compose.yml](docker-compose.yml) | How I compose gateway, APIs, Redis, Nginx |
| [nginx/nginx.conf](nginx/nginx.conf) | Nginx proxy in front of the gateway in Compose |
| [docs/screenshots/](docs/screenshots/) | The screenshots above |
| [scripts/copy_screenshots_to_docs.py](scripts/copy_screenshots_to_docs.py) | Helper I use on Windows to recopy images from Cursor’s asset folder into **`docs/screenshots`** (long-path safe) |

## License

I have not added a **`LICENSE`** file yet.

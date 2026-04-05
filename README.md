# Shawn's API Gateway

.NET 8 solution with a **YARP** gateway (port **5000** locally), three sample APIs (**5001**–**5003**), optional **Auth0** JWT validation, **rate limiting** (in-memory or **Redis**), structured **Serilog** JSON logs, **health** endpoints, and **Docker Compose** (plus optional **Nginx** on port **8080**).

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (required for `dotnet build` / `dotnet run`)
- Docker Desktop (optional, for Compose)
- An Auth0 tenant (optional until you configure JWT)

## Run locally (development)

1. Start the three APIs in separate terminals:

   ```bash
   dotnet run --project src/Api1/Api1.csproj
   dotnet run --project src/Api2/Api2.csproj
   dotnet run --project src/Api3/Api3.csproj
   ```

2. Start the gateway:

   ```bash
   dotnet run --project src/Gateway/Gateway.csproj
   ```

3. Try routing (no JWT until Auth0 is configured):

   - `GET http://localhost:5000/api/service-a/api/whoami` → Api1  
   - `GET http://localhost:5000/api/service-b/api/health` → Api2  
   - `POST http://localhost:5000/api/service-c/api/echo` with a JSON body → Api3  

4. Health:

   - `GET http://localhost:5000/health` — liveness  
   - `GET http://localhost:5000/health/ready` — Redis (if configured) + backend URL checks  

## Auth0

1. In the [Auth0 Dashboard](https://auth0.com/docs), create an **API** and note the **Identifier** (this is your `Audience`, often a URL).
2. Create an application (SPA, Native, or Machine to Machine) authorized to call that API.
3. Configure the gateway (do not commit secrets):

   - **User secrets** (recommended for local dev):

     ```bash
     dotnet user-secrets set "Auth0:Domain" "your-tenant.auth0.com" --project src/Gateway/Gateway.csproj
     dotnet user-secrets set "Auth0:Audience" "https://your-api-identifier" --project src/Gateway/Gateway.csproj
     ```

   - Or set `Auth0:Domain` and `Auth0:Audience` in environment variables / platform config.

4. Call the gateway with header `Authorization: Bearer <access_token>` where the token is an **access token** issued for your API audience.

To obtain a test token: use the Auth0 dashboard **Test** tab for your API, a Machine-to-Machine grant, or your SPA’s login flow.

## Redis and rate limiting

- **Without** `ConnectionStrings:Redis`: fixed-window **per-IP** rate limiting uses in-memory `FixedWindowRateLimiter`.
- **With** Redis (local `localhost:6379` or **Upstash**): the gateway uses a Redis-backed counter (same window/limit settings). Upstash often uses `rediss://...`; set the full connection string in configuration.

## Docker

From the repository root:

```bash
docker compose up --build
```

- Gateway: `http://localhost:5000`
- Nginx in front of the gateway: `http://localhost:8080`
- Redis: `localhost:6379`

Set `Auth0__Domain` and `Auth0__Audience` in `docker-compose.yml` (or an env file) when you want JWT enforcement in containers.

## Deployment (Render, AWS EC2, Oracle Cloud)

- Build and publish each project (`dotnet publish -c Release`) or deploy container images built from the provided Dockerfiles.
- Configure environment variables on the host:

  - `ConnectionStrings__Redis` (if using Redis)
  - `Auth0__Domain`, `Auth0__Audience` (production)
  - `ReverseProxy__Clusters__...__Address` and `Backends__Api*` to your real service URLs

- Store secrets in the platform’s secret manager, not in source control.
- Terminate TLS at your load balancer or Nginx, then forward to Kestrel.

## GitHub

```bash
git init
git add .
git commit -m "Initial API gateway solution"
git remote add origin <your-repo-url>
git push -u origin main
```

## Solution layout

| Project | Role |
|--------|------|
| `src/Gateway` | YARP reverse proxy, JWT, rate limits, Serilog, health |
| `src/Api1`–`Api3` | Sample backends |

# B2B Energy Customer Onboarding Portal

This is a prototype for a B2B energy customer onboarding portal, built as part of the probationary work assignment for **OK Energy Group GmbH**.

## 🚀 Features

- **Self-Service Registration Wizard (React)**: A 4-step wizard for B2B customers to enter company details, multiple power supply locations (up to 10), and upload the signed PDF contract. Includes strict validation for German energy market specifics (IBAN, Tax Number / USt-IdNr, MaLo-ID).
- **Admin Dashboard**: An interface for OK Energy admins to see incoming registrations, review data, download contracts, and either approve or reject them. Changing the status automatically tracks who and when reviewed the application.
- **Export API**: A dedicated API endpoint (`GET /api/onboarding/export/{id}`) to securely export approved customer data in a standardized JSON format for integration with the main platform.

## 🏗️ Technology Stack & Architectural Decisions

### 1. Frontend Architecture (React)
- **Framework**: Built with React (Vite) and TypeScript.
- **Styling**: Tailwind CSS is used to quickly build a responsive, modern, and clean UI without external component libraries, keeping the bundle small.
- **Forms**: `react-hook-form` is used to handle complex validation efficiently (e.g., regex checks for IBAN, 13-digit Tax Numbers, and 11-digit MaLo-IDs) without re-rendering the entire wizard on every keystroke. It also simplifies managing the dynamic "Supply Locations" array (`useFieldArray`).

### 2. Backend Architecture (.NET 8)
- **Framework**: Built using ASP.NET Core Web API (.NET 8).
- **Separation of Concerns**: Kept the architecture clean but pragmatic for a prototype. Controllers handle HTTP requests, DTOs (Data Transfer Objects) handle request validation, and Entity Framework Core manages the Database layout. 
- **Domain Modeling**: The core entity `Customer` has a one-to-many relationship (`1..N`) with `SupplyLocation`. This exactly matches the real-world domain where a single B2B company has multiple consumption points.
- **State Machine**: The `RegistrationStatus` enum (Pending ➝ UnderReview ➝ Approved/Rejected) creates a transparent audit trail.

### 3. Database (PostgreSQL & EF Core)
- **Choice of DB**: PostgreSQL running inside a Docker container ensures an easy, reproducible dev environment and is highly scalable for production use.
- **ORM**: Entity Framework Core automatically maps the C# Domain Models into database tables and handles migrations.

### 4. Code Quality & Security
- **Defense in Depth**: Validation is implemented on the frontend (for fast feedback) AND on the backend (for security). 
- **File Uploads**: PDFs are stored with generated UUIDs to prevent Path Traversal attacks and avoid naming collisions. Max file size constraints are enforced by the API.

## 🛠️ How to run locally

1. **Start the Database**
   ```bash
   docker-compose up -d
   ```
   *This starts the PostgreSQL database on port 5432.*

2. **Run Backend API (.NET)**
   ```bash
   cd Backend
   dotnet restore
   dotnet ef database update  # Optional if EF tools installed
   dotnet run
   ```
   *The API will run on `http://localhost:5000`.*

3. **Run Frontend (React)**
   ```bash
   cd Frontend
   npm install
   npm run dev
   ```
   *The Frontend will be available at `http://localhost:5173`.*

## 📋 End-to-End Flow
1. Go to the Wizard at `http://localhost:5173`.
2. Fill out Company Details.
3. Add 1 or 2 Supply Locations (fill out required fields and MaLo-ID).
4. Upload a PDF document and submit.
5. Go to the Admin dashboard at `http://localhost:5173/admin` (configured locally or simply switch the primary component in `App.tsx` for demo purposes).
6. Click on the new registration to change its status to `UnderReview` and then `Approved`.
7. Retrieve the JSON export payload via `http://localhost:5000/api/onboarding/export/<id>`.

## 🚢 Production deployment

The portal is configured entirely through environment variables and JSON
appsettings files; no production-specific values are baked into the binaries.
See [`docs/adr/0001-domain-model-and-roadmap.md`](docs/adr/0001-domain-model-and-roadmap.md)
for the full roadmap; this section covers what an operator needs on the
target host today.

### Backend — required environment variables

| Variable | Purpose | Example |
|----------|---------|---------|
| `ASPNETCORE_ENVIRONMENT` | Selects `appsettings.{Environment}.json` and gates Swagger/HSTS/HTTPS redirect. | `Production` |
| `ASPNETCORE_URLS` | The URLs Kestrel binds. Behind a reverse proxy, plain HTTP on loopback is fine. | `http://0.0.0.0:8080` |
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection string. The portal will **refuse to start** if this is missing or empty. | `Host=db.internal;Database=OnboardingDb;Username=portal;Password=...;SSL Mode=Require;Trust Server Certificate=true` |
| `Cors__AllowedOrigins__0` | First allowed origin. Add `__1`, `__2`, etc. for more. Empty list → all cross-origin requests are rejected. | `https://portal.ok-energygroup.de` |
| `Smtp__Host` | SMTP server hostname. **If empty, all email sends are no-oped (logged only).** | `smtp.office365.com` |
| `Smtp__Port` | SMTP port. STARTTLS-compatible. | `587` |
| `Smtp__Username` / `Smtp__Password` | SMTP credentials. Treat the password as a secret. | `no-reply@ok-energygroup.de` / `...` |
| `Smtp__FromAddress` / `Smtp__FromName` | Envelope sender. | `no-reply@ok-energygroup.de` / `OK Energy Group Onboarding` |
| `Smtp__UseStartTls` | If `true` (default) and port ≠ 465, STARTTLS is required. | `true` |
| `EmailNotifications__AdminRecipients__0` | First admin email recipient for new-registration notifications. Add `__1`, `__2`, etc. | `onboarding@ok-energygroup.de` |
| `EmailNotifications__PortalUrl` | Public URL of the portal, used in email body deep-links. No trailing slash. | `https://portal.ok-energygroup.de` |
| `Webhooks__Inbound__Secret` | HMAC-SHA256 shared secret used to verify inbound webhooks from the CRM. Per CRM ADR-002 this lives in AWS Secrets Manager in prod. | `<32+ char random>` |
| `Webhooks__OutboundToCrm__BaseUrl` | CRM base URL for status-echo webhooks. **Required** to activate the CRM echo emitter; absent → emitter silently no-ops. | `https://crm.ok-energygroup.de` |
| `Webhooks__OutboundToCrm__Secret` | HMAC-SHA256 shared secret for outbound calls to the CRM. | `<32+ char random>` |
| `Webhooks__OutboundToOperations__BaseUrl` | Operations base URL. **Empty in v1** (operations endpoint not yet provided). When operations comes online, set this + Secret and the emitter activates. | `https://ops.ok-energygroup.de` |
| `Webhooks__OutboundToOperations__Secret` | HMAC-SHA256 shared secret for outbound calls to operations. | `<32+ char random>` |

A starter `appsettings.Production.json.example` is included in `Backend/`; either
copy it next to the binaries and edit, or rely entirely on environment variables
(preferred for secrets).

### Backend — runtime behaviour in non-Development

- **HTTPS redirect** and **HSTS** (180 days, includeSubDomains, preload) are
  enabled automatically. Terminate TLS at the reverse proxy (Caddy / Nginx) and
  forward the `X-Forwarded-Proto` header.
- **Swagger UI is disabled.** Re-enable temporarily only for diagnostics.
- **Structured logs** are written to stdout (for the orchestrator) and to a
  rolling `logs/portal-{date}.log` (kept for 14 days). The `logs/` folder must
  be writable by the service account.
- **`/health`** returns 200 when the DB is reachable and 503 otherwise — wire
  it to the load balancer's health probe.
- **Rate limiting** is applied to `POST /api/registrations`: 1 request per IP
  per 5 minutes. The middleware partitions on `RemoteIpAddress`, so behind a
  reverse proxy you must register `app.UseForwardedHeaders` upstream (or set
  `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`) for the real client IP to reach
  the partitioner.
- **Email notifications** for the four registration lifecycle events fire when
  `Smtp__Host` is set. With SMTP unconfigured, sends are logged but not
  delivered — useful for staging without a real mail server.
- **Webhook integration with CRM** (per CRM ADR-002) is HMAC-SHA256 signed on
  both legs. Inbound `POST /api/webhooks/crm-deal-won` requires headers
  `X-Webhook-Timestamp` (Unix epoch seconds) and `X-Webhook-Signature: sha256=<hex>`;
  timestamps further than 5 minutes from server clock are rejected. The
  receiver is idempotent on the CRM Deal ID — replays return 200 with
  `action="duplicate"`. Outbound status echoes back to the CRM use the same
  format with `Webhooks__OutboundToCrm__Secret`; if `BaseUrl` or `Secret` is
  empty the emitter silently no-ops.

### Frontend — required environment variables (build-time)

Only variables prefixed with `VITE_` are exposed to the bundle. Set them before
running `npm run build`:

- `VITE_API_BASE_URL` — base URL of the backend API (no trailing slash).
  Example: `https://portal-api.ok-energygroup.de`.

`Frontend/.env.example` documents the format; copy to `Frontend/.env.production`
on the build host or set the variable in CI.

### Reverse proxy expectations

The portal expects to sit behind a TLS-terminating reverse proxy. The proxy
should:

1. Forward `X-Forwarded-Proto: https` so the redirect middleware sees the
   correct scheme.
2. Forward `X-Forwarded-For` so request logs carry the client IP.
3. Limit upload size to ≥ 10 MB (the API itself caps a single PDF at 10 MB).

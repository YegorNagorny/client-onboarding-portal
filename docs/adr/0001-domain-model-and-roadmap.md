# ADR-001: Domain model, current state, and roadmap to production

- **Status:** Proposed
- **Date:** 2026-06-11
- **Deciders:** Portal architect + Platform engineering team + Operations team + Product owner
- **Supersedes:** —
- **Related:**
  - CRM repository ADR-002 — *Master data ownership and dataflow* (the portal is one node in that flow)
  - Probearbeit specification `04_Prozessbeschreibung_Onboarding.md` (the original requirements)

## Context

The customer onboarding portal was originally built as the **probationary work task** for OK Energy Group GmbH: an 8-hour B2B self-service registration flow for new energy clients. The implementation covers the structural happy path (4-step wizard, admin review, export API) and matches the stack used elsewhere at OK Energy (.NET 8, React + TypeScript, PostgreSQL, Docker Compose).

It is now being considered for **production deployment** as a subdomain of `ok-energy.group`, with Microsoft OAuth login and integration into the broader sales-to-operations data flow described in the CRM repository's ADR-002.

This document:

1. Documents the **domain model and current state** of the portal as-is.
2. Lays out an honest **gap analysis** between what's implemented today and what the probationary task specification described.
3. Defines the **integration point** between the portal, the CRM, and the operations platform.
4. Proposes a **phased roadmap** to a production-ready deployment.
5. Lists the **open questions** that need answers from operations and platform before implementation can proceed.

## Decision

**The portal stays as an independent application** (separate repository, separate database, separate domain) and integrates with the rest of the OK Energy stack via signed webhooks. It is positioned as the **technical-data gateway** between the CRM (where the sales relationship lives) and the operations platform (where Standorte, MaLo, devices, telemetry live).

Five principles drive the work below:

1. **Customer-facing, self-service.** Real customers fill in their own legal info, IBAN, USt-IdNr, supply locations, and signed contract. Sales reps don't transcribe this from phone calls; operations doesn't enter it manually.

2. **Stateful audit trail.** Every registration's lifecycle (`Pending → UnderReview → Approved/Rejected`) is recorded with who reviewed and when. Required for both audit and DSGVO.

3. **No shared databases.** The portal does not share tables or DB connections with the CRM or operations. Cross-system data movement is via HMAC-signed webhooks only.

4. **CRM owns the customer business record; portal owns the technical onboarding record.** They are linked by `crmCustomerId` (set on creation from CRM) and `portalRegistrationId` (returned to CRM after submission). The two records reference each other but neither is a copy of the other.

5. **Operations owns the post-approval handoff.** Once a registration is approved by an admin, the portal POSTs the full validated dataset to operations, which then creates its Customer record, Standorte, MaLo entries, and devices.

## Current state — what's actually in the code

The repository at present contains roughly 470 lines of application code across backend and frontend. Stack: .NET 8 + EF Core + Npgsql + React 18 + Vite + TypeScript + Tailwind.

### Implemented

- **4-step React wizard** for self-registration (company details, supply locations, document upload, summary & confirmation). Uses `react-hook-form` for validation; layout is responsive Tailwind.
- **Admin dashboard** with table view of incoming registrations and a per-record detail view. Status auto-flips from `Pending` to `UnderReview` when an admin opens the detail page (creates a "someone is on this" signal for other admins).
- **State machine** on the `Customer.Status` field: `Pending → UnderReview → Approved` or `Rejected`. Rejection captures a free-text reason.
- **PDF upload** with 10 MB cap, UUID-based filename storage (prevents path traversal), and a download endpoint.
- **Export API** at `GET /api/onboarding/export/{id}` that returns the full validated payload for an approved registration in a stable JSON shape — designed to be the consumption point for the operations platform.
- **PostgreSQL via Docker Compose** for local development.
- **Auto-schema** via EF Core `EnsureCreated()` (no migrations yet; suitable for prototype, needs replacement for prod).

### Repository layout

```
client-onboarding-portal/
├── Backend/                       # ASP.NET Core 8 Web API
│   ├── Controllers/
│   │   └── RegistrationsController.cs   # registration CRUD + export endpoint
│   ├── Data/
│   │   └── AppDbContext.cs              # EF Core context
│   ├── Models/
│   │   └── DomainModels.cs              # Customer, SupplyLocation, RegistrationStatus
│   ├── Program.cs                       # service wiring (CORS, controllers, EF, Swagger)
│   └── Backend.csproj
├── Frontend/                      # React 18 + Vite + TypeScript + Tailwind
│   └── src/
│       ├── App.tsx
│       └── components/
│           ├── Wizard.tsx               # 4-step self-registration wizard
│           └── Admin.tsx                # admin dashboard
├── docker-compose.yml             # PostgreSQL container for dev
└── README.md
```

## Domain model

### Entity diagram

```
┌───────────────────────────────────────────────┐
│ Customer                                      │
│ (acts as both Registration and Customer —    │
│  see "Architectural debt" below)              │
├───────────────────────────────────────────────┤
│ Id                  Guid          PK          │
│ CompanyName         string                    │
│ CommercialRegister  string                    │
│ VatId               string                    │
│ ContactPerson       string                    │
│ Email               string                    │
│ Phone               string                    │
│ Iban                string                    │
│ Country             string        default DE  │
│ TaxNumber           string                    │
│ ContractualNotes    string?                   │
│ ContractPdfPath     string?       UUID-name   │
│ Status              enum                      │
│ RejectionReason     string?                   │
│ CreatedAt           DateTime      UTC         │
└───────────┬───────────────────────────────────┘
            │ 1 .. N
            ▼
┌───────────────────────────────────────────────┐
│ SupplyLocation                                │
├───────────────────────────────────────────────┤
│ Id                    Guid        PK          │
│ CustomerId            Guid        FK → Customer
│ LocationName          string                  │
│ Street, HouseNumber   string                  │
│ ZipCode               string                  │
│ City                  string                  │
│ Latitude, Longitude   double?                 │
│ Notes                 string?                 │
│ MaloId                string      11 digits   │
│ ConsumptionType       enum                    │
│ AnnualConsumptionKwh  int                     │
│ MeterNumber           string                  │
└───────────────────────────────────────────────┘
```

### State machine

```
                    ┌──────────┐
   submit wizard →  │ Pending  │
                    └─────┬────┘
                          │ admin opens detail
                          ▼
                    ┌──────────────┐
                    │ UnderReview  │
                    └──┬───────┬───┘
                       │       │
                approve│       │ reject + reason
                       ▼       ▼
                ┌──────────┐ ┌──────────┐
                │ Approved │ │ Rejected │
                └──────────┘ └──────────┘
                       │
                       │ export API available
                       ▼
              operations consumes
              the JSON payload
              and creates its own
              Customer + Standorte
```

### Enums

| Enum | Values |
|---|---|
| `RegistrationStatus` | `Pending`, `UnderReview`, `Approved`, `Rejected` |
| `ConsumptionType`    | `Office`, `Industry`, `Logistics`, `Retail`, `Other` |

### API surface (current)

| Endpoint | Method | Purpose | Auth |
|---|---|---|---|
| `/api/registrations` | POST | Submit a new registration | none today |
| `/api/registrations/{id}/upload-contract` | POST | Upload a contract PDF (≤ 10 MB) | none today |
| `/api/registrations` | GET | List all registrations | none today |
| `/api/registrations/{id}` | GET | Detail view (auto-flips status to UnderReview) | none today |
| `/api/registrations/{id}/status` | PUT | Approve / reject | none today |
| `/api/registrations/{id}/download-contract` | GET | Download stored PDF | none today |
| `/api/onboarding/export/{id}` | GET | Export approved registration as JSON | none today |

**None of the endpoints are authenticated today.** This is the single largest production blocker and is addressed in Phase 2 of the roadmap.

## Gap analysis vs Probationary specification

The probationary specification (`04_Prozessbeschreibung_Onboarding.md`) describes a more complete process than what was implemented in the 8-hour window. This is normal and expected for that scope; the gap below is the work needed to close before production.

### Security — must close before production

| Item | Spec asks for | Currently |
|---|---|---|
| Login (customer-facing) | Microsoft OAuth | none |
| Login (admin) | Admin / SuperAdmin role | none |
| Authorization | RBAC by role | no policies wired |
| CORS | restricted to known origins | `AllowAnyOrigin` |
| HTTPS redirect | enforced | commented out |
| Rate limiting on registration | 1 reg / IP / 5 min, 1 reg / email / 24 h | none |
| Connection string | env-only, no hardcoded fallback | hardcoded fallback with default password |
| PDF signature check | magic-bytes (not extension) | extension only |

### Validation — must close before production

| Field | Spec rule | Currently |
|---|---|---|
| Company name | regex `^[a-zA-Z0-9äöüßÄÖÜ\s\-&.,()]+$`, 3–255 chars | none |
| Postal code | exactly 5 digits | none |
| IBAN | Mod-97 check digit | accepts any string |
| USt-IdNr / tax number | 11 or 13 digits | none |
| Supply locations | min 1, max 10 per registration | not enforced |
| Latitude / longitude | symmetric (one without the other is invalid) | none |
| PDF upload | up to 5 files per registration | stores only 1 |
| Duplicate company name | warn but allow | none |

### Business logic — important for usability

| Feature | Spec asks for | Currently |
|---|---|---|
| Email — registration confirmation | sent to customer immediately | not sent |
| Email — approval notification | sent to customer with login link | not sent |
| Email — rejection notification | sent with reason | not sent |
| Email — admin notification on new submission | optional, delayed | not sent |
| Admin comments field | editable on detail view | missing |
| Rejection reason | enum dropdown (4 reasons + Sonstige) | free text |
| Bulk admin actions | select-multiple → status change | missing |
| Admin filter / sort / search | by status, date, name | missing |
| Audit fields | `ReviewedBy`, `ApprovedAt`, `ReviewedAt` | only `Status` and `RejectionReason` |
| Optional outbound webhook on approval | `OnboardingApproved` event to main platform | missing |

### Production operations — close before launch

| Concern | State |
|---|---|
| Structured logging | none (Console only) |
| Health endpoints | none |
| Monitoring hooks | none |
| Backup strategy | none |
| EF Core migrations | not used (relies on `EnsureCreated`) |
| CI/CD | none |
| Unit tests | none |
| Integration tests | none |

### Architectural debt — address during cleanup phase

- **`Customer` entity is doing double duty.** It acts as both the *registration request* and the *approved customer*. The spec separates these conceptually. As long as the portal is the only consumer it's fine; once operations starts consuming the export, the conflation will create ambiguity (e.g., is "Customer with status=Rejected" a customer?).
- **No `CrmCustomerId` foreign key.** Required by the CRM ↔ portal integration described in CRM ADR-002.
- **No audit log.** Reviewer identity and timestamps are not captured. Required for both internal audit and DSGVO.
- **Single PDF per registration** despite the spec allowing up to 5. Schema needs a `Documents` table.

## Integration with CRM and operations

The portal sits between the CRM (sales) and operations (technical) systems. The dataflow defined in the CRM repository's ADR-002 places the portal as **the technical-data gateway**:

```
┌──────────────┐   Won    ┌────────────────┐  Approved  ┌─────────────┐
│   CRM        │ ────────▶│ Onboarding     │ ─────────▶ │ Operations  │
│  (sales)     │          │ Portal         │            │ (technical) │
│              │          │  (this repo)   │            │             │
└──────────────┘          └────────────────┘            └─────────────┘
```

### Three webhooks

1. **CRM → Portal** when a deal closes Won:
   ```
   POST {portal}/integrations/crm/new-registration
   Auth: HMAC-signed body
   Body: { crmCustomerId, primaryContact: { email, name }, companyName }
   ```
   The portal creates a registration with `Status = Pending`, generates a single-use customer invite token, and sends a welcome email with the wizard URL.

2. **Portal → Operations** when an admin approves:
   ```
   POST {operations}/integrations/portal/customer-approved
   Auth: HMAC-signed body
   Body: full export payload (Customer + SupplyLocations + Documents + crmCustomerId)
   ```
   Operations creates its Customer record (with `crmCustomerId` as FK), assigns Kundennummer, and creates Standorte from `SupplyLocations`.

3. **Portal → CRM** when status changes:
   ```
   POST {crm}/integrations/portal/registration-completed
   Auth: HMAC-signed body
   Body: { crmCustomerId, portalRegistrationId, status, completedAt }
   ```
   CRM updates the customer's display badge to "Onboarding: Submitted" or "Onboarding: Approved".

### Ownership boundaries (refined from CRM ADR-002)

| Field | CRM owns | Portal owns | Operations owns |
|---|---|---|---|
| Sales pipeline (Lead, Deal, Activity) | yes | — | — |
| Sales-rep-entered company name | yes (CRM display) | — | — |
| **Customer-confirmed company name, legal info, IBAN, USt-IdNr** | cached for display | **yes** | cached for invoicing |
| **Customer-confirmed billing address** | cached | **yes** | cached |
| **Signed contract PDF** | — | **yes** | — |
| **Supply locations (customer-entered)** | — | **yes** | imported on approval as Standorte |
| Kundennummer | cached | — | yes |
| Standorte (technical, post-survey) | — | — | yes |
| Devices, telemetry, billing, EDIFACT | — | — | yes |

The portal is the canonical source for customer-confirmed business master data. The CRM has the sales-rep approximation; on portal approval, the CRM record is updated with the confirmed values.

## Roadmap to production

Seven phases. Phases 1–4 are independent of platform-side blockers. Phases 5–7 depend on access and decisions from operations and platform teams.

| Phase | Scope | Estimate | Depends on |
|---|---|---|---|
| **1. This document** | Domain model + gap analysis + roadmap (this artifact) | done | — |
| **2. Microsoft OAuth + RBAC** | Login (customer + admin), Cookie sessions, `Customer` / `Admin` / `SuperAdmin` policies, dev-bypass for local testing | ~1.5 days | Platform team: tenant ID, client ID, redirect URI, app roles or group claims |
| **3. Production hardening** | env-only secrets, CORS lock, HTTPS redirect, structured logging (Serilog), health endpoints, rate limiting, EF Core migrations | ~1 day | — |
| **4. Spec gap closure** | IBAN / Tax / PLZ check-digit validation, SMTP email service (confirmation / approval / rejection), max-5-PDFs, admin comments field, rejection reason enum, audit fields (`ReviewedBy`, `ReviewedAt`, `ApprovedAt`) | ~2 days | Operations: SMTP credentials or relay |
| **5. Strato deployment** | Subdomain `onboarding.ok-energy.group`, Caddy with Let's Encrypt, Postgres backup to BackupSpace or equivalent | ~0.5–1 day | Operations: Strato server access, DNS A-record |
| **6. CRM ↔ Portal ↔ Operations webhooks** | Three signed webhooks per ADR-002, HMAC shared secrets per environment, retry queue, idempotency on `crmCustomerId` | ~1.5 days | CRM ADR-002 sign-off; operations endpoint for inbound webhook |
| **7. Architectural cleanup** | Split `Registration` from `Customer`, add `CrmCustomerId` FK, add multi-document support, add audit log table | ~1 day | After phase 5 |

**Total: ~7.5 – 9 working days** from the current prototype state to a production-ready, CRM- and operations-integrated portal.

## Open questions for operations and platform teams

These do not block the structural decision in this document, but each one blocks a specific phase.

- **Q1 (blocks phase 2).** What Entra ID tenant ID and application (client) ID should the portal register against? Same registration as CRM, or a separate one? If a separate one, where will the client secret be stored — AWS Secrets Manager, or somewhere else?

- **Q2 (blocks phase 4).** Which SMTP relay should the portal use for outbound emails (registration confirmation, approval, rejection)? A managed service (SES, SendGrid), an internal SMTP server, or something else? What sender address — `onboarding@ok-energy.group` or a different mailbox?

- **Q3 (blocks phase 5).** Which Strato product is the target — vServer, Cloud Server, dedicated? What are the minimum specs available? How will SSH access be provisioned — public key in `authorized_keys` or sub-account in Strato Customer Login?

- **Q4 (blocks phase 5).** Where do nightly Postgres dumps land — Strato BackupSpace, an S3-compatible bucket already in use elsewhere, or local volume with offsite rotation?

- **Q5 (blocks phase 6).** Same as the open questions in CRM ADR-002 — HMAC shared secret storage, backfill scope for existing customers (if any), and the GDPR tombstone webhook timeline.

- **Q6 (clarification).** The probationary spec mentioned a "Hauptplattform" that consumes the export. Is that the operations platform, or a separate customer-facing portal that exists today? If a separate portal exists, how does it relate to this onboarding flow?

## Consequences

### Positive

- **Clean separation of sales (CRM) from technical onboarding (portal) from operations.** Each team owns its domain; cross-system data movement is explicit and auditable.
- **Customer self-fills technical data.** Sales reps don't have to extract IBAN, USt-IdNr, MaLo-IDs from phone conversations; operations gets validated data on receipt.
- **Validated single point of customer intake.** Operations no longer needs to manually create customer records — the portal does it after admin review, with check digits and structured payload.
- **Audit trail is built into the lifecycle.** Status changes are logged with who and when, satisfying both internal audit and DSGVO Article 30 (record of processing activities).
- **Phased delivery.** Each phase is shippable independently; the portal is usable for admin-side review even before CRM and operations webhooks land.

### Negative / mitigations

- **Three-system data dependency.** A bug in any of CRM, portal, or operations can break the end-to-end flow. *Mitigation:* idempotent webhooks, retry queues, and a manual fallback (admin can re-trigger any of the three webhooks from the dashboard).
- **Email is a hard dependency for customer experience.** No SMTP means customer never receives the welcome link. *Mitigation:* SMTP is wired up in phase 4 before deployment; portal will not be deployed without it.
- **Strato hosting is separate from the CRM's eventual home.** Two infrastructure surfaces to monitor. *Mitigation:* both run Docker Compose with similar Caddy / Postgres patterns; one operational playbook serves both.
- **Single-PDF storage today.** Existing data needs migration when multi-document support lands. *Mitigation:* migration is straightforward (existing PDF becomes the first document in a new `Documents` table) and is part of phase 7.

## Alternatives considered

### Alternative A — Build the portal inside the CRM repository as a second frontend

Co-locate the wizard with the existing CRM React app, share the .NET backend, share the database.

**Rejected because:**

- The portal is **customer-facing** (logged in via Microsoft personal accounts or external account); the CRM is **employee-only** (logged in via OK Energy work accounts). Mixing auth contexts in one app is a security risk.
- The portal needs to be reachable from outside the corporate network; the CRM does not.
- Independent deployment cycles — the portal will see customer traffic with different patterns than internal CRM use.
- The probationary repo already exists and Fabian has reviewed the link; reorganising now creates more confusion than clarity.

### Alternative B — Replace this portal with a fresh build inside the operations monorepo

Throw away the probationary work and rebuild the wizard as an operations-team feature.

**Rejected because:**

- The existing prototype already covers the structural happy path (~470 lines of working code, validated against the spec).
- Operations team capacity is constrained (per the AWS deployment discussion); adding "build customer portal" to their backlog isn't realistic in the available window.
- The four phases of work that *are* needed (auth, hardening, validation, integration) are well-scoped against the existing code.

### Alternative C — Skip the portal entirely and have customers email their data to a sales rep

The customer sends the company info and contract PDF; sales transcribes into CRM; admin reviews; operations creates Standorte from the email.

**Rejected because:**

- Manual transcription is error-prone for fields like IBAN, USt-IdNr, MaLo-ID where a single character flip causes downstream invoicing or grid-connection problems.
- No audit trail of what the customer actually provided vs what was transcribed.
- Defeats the point of the probationary work and the broader sales-to-operations automation story.

## Decision review trigger

This ADR is **proposed**. It should be promoted to **accepted** once the operations team and the platform team sign off on the integration story and the open questions above. Target sign-off: 2026-06-13.

If subsequent operational experience shows that the three-webhook model is too brittle for the rate of new customers (more than ~5% of webhook deliveries fail per quarter), the portal can be refactored to a polling model where operations pulls approved registrations from the portal's export API on a schedule.

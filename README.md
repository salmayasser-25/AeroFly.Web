# AeroFly Flight Reservation API (.NET 8)

Production-grade **ASP.NET Core 8 Web API** following **Clean Architecture**, featuring dual-scheme authentication (JWT Bearer + HttpOnly Secure Cookie + CSRF), Stripe payment intents & signature-verified webhooks, QuestPDF + QRCoder boarding passes, Redis caching & distributed locks, Hangfire background job processing, and RBAC administration.

---

## Architecture Overview

```text
AeroFly.Web/
├── Domain/                    # Enterprise core (Entities, Enums, BaseAuditableEntity, State Transitions)
├── Application/               # DTOs, PagedResult<T>, FluentValidation rules, Service Interfaces, Domain Exceptions
├── Infrastructure/            # EF Core DbContext (soft-delete filters, UTC auditing), Redis, Hangfire, Stripe, MailKit, QuestPDF, BCrypt, JWT
├── Api/                       # GlobalExceptionHandler (RFC 7807 ProblemDetails), SecurityHeadersMiddleware, CSRF/Content-Type/Hangfire Filters
└── Controllers/V1/            # Versioned RESTful [ApiController] endpoints + RBAC Admin controllers
```

### Key Security & Engineering Highlights
- **Password & Token Security**: BCrypt (`workFactor: 12`) password hashing, SHA-256 hashed single-use opaque tokens with fixed-time comparison, 6-digit OTPs with 5-attempt lockout, refresh token family rotation with reuse detection, and DNS MX validation.
- **Dual-Scheme Auth (`SmartAuth`)**: Automatic forwarding between **JWT Bearer** (mobile/API clients) and **HttpOnly Secure Strict Cookies** + **`X-CSRF-TOKEN`** anti-forgery enforcement (browser clients), guarded by a global `[Authorize]` fallback policy.
- **Booking & Seat Concurrency**: Distributed Redis locks combined with SQL Server transactions using `WITH (UPDLOCK, ROWLOCK)` on flights, cabin classes, and physical seats.
- **Stripe Payments & Refunds**: Mandatory `Idempotency-Key` header persisted in `PaymentIdempotencyRecords`, HMAC-verified webhooks with `ProcessedWebhookEvents` replay guard, minor-unit tampering detection, and concurrent-safe refunds within a 30-day window.
- **PDF Boarding Passes**: Pure .NET generation via **QuestPDF** + **QRCoder** PNG QR codes (no external native WKHtmlToPdf binaries).
- **Observability & Protection**: RFC 7807 `ProblemDetails`, PII-masked `AuditLogs`, per-endpoint rate limiting (`auth`, `otp`, `payment`, `search`, global), and `/health` + `/health/ready` checks.

---

## Local Setup & EF Core Migrations

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server 2022 (or LocalDB / Docker)
- Redis 7+ (or Docker)
- Optional: Stripe CLI (`stripe listen --forward-to localhost:5001/api/v1/webhooks/stripe`)

### 1. Clean Legacy MVC Files (Before First Build)
If migrating in-place from the earlier MVC layout, archive or remove the superseded legacy directories (`Models/`, `Data/`, `Areas/`, `Services/`, `ViewModels/`, `Views/`, `Repository/`, `Controllers/HomeController.cs`, and old `Migrations/`) before compiling so only the Clean Architecture layers under `Domain/`, `Application/`, `Infrastructure/`, `Api/`, and `Controllers/V1/` are built.

### 2. Configure Secrets (User Secrets)
```bash
cd AeroFly.Web
dotnet restore
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=AeroFlyDb_Dev;User Id=sa;Password=YourStrong!SqlPassword2026;Encrypt=True;TrustServerCertificate=True;"
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379"
dotnet user-secrets set "Jwt:SigningKey" "ReplaceThisWithACryptographicallyRandom64CharacterSecretKey!"
dotnet user-secrets set "Stripe:SecretKey" "sk_test_your_key"
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_your_secret"
dotnet user-secrets set "EmailSettings:SmtpHost" "localhost"
dotnet user-secrets set "EmailSettings:SmtpPort" "1025"
```

### 3. Generate & Apply EF Core Migrations
```bash
dotnet ef migrations add CleanArchitectureInitial --output-dir Infrastructure/Data/Migrations
dotnet ef database update
dotnet run
```
Swagger UI is available in `Development` mode at `/swagger`. Hangfire Dashboard is available to Admins at `/admin/jobs`.

---

## Docker Deployment

```bash
# 1. Copy environment template and fill in real secrets
cp .env.example .env

# 2. Build and start SQL Server, Redis, Mailpit, and AeroFly Web API
docker compose up -d --build
```

- **API & Health**: `http://localhost:8080/health`
- **Mailpit SMTP Web UI**: `http://localhost:8025`

---

## Required Environment Variables / Configuration Keys

| Configuration Key | Env Var Override (`docker-compose`) | Description |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | SQL Server connection string (EF Core + Hangfire) |
| `ConnectionStrings:Redis` | `ConnectionStrings__Redis` | StackExchange.Redis connection string |
| `Jwt:Issuer` / `Jwt:Audience` | `Jwt__Issuer` / `Jwt__Audience` | JWT token issuer and audience |
| `Jwt:SigningKey` | `Jwt__SigningKey` | HMAC-SHA256 secret (minimum 32 bytes / 256 bits) |
| `Stripe:SecretKey` | `Stripe__SecretKey` | Stripe API secret key (`sk_test_...` / `sk_live_...`) |
| `Stripe:WebhookSecret` | `Stripe__WebhookSecret` | Stripe webhook signing secret (`whsec_...`) |
| `EmailSettings:SmtpHost` / `SmtpPort` | `EmailSettings__SmtpHost` / `SmtpPort` | SMTP server host & STARTTLS port |
| `EmailSettings:SenderEmail` / `SenderPassword` | `EmailSettings__SenderEmail` / `SenderPassword` | SMTP sender credentials |
| `App:FrontendBaseUrl` | `App__FrontendBaseUrl` | Base URL used in verification & password reset links |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0` | Allowed browser origins for credentialed requests |

---

## API Endpoints Reference (`/api/v1`)

### Authentication (`/api/v1/auth`)
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/auth/csrf-token` | `AllowAnonymous` | Issues anti-forgery cookie + `X-CSRF-TOKEN` header value |
| `POST` | `/api/v1/auth/register` | `AllowAnonymous` (`auth`) | Registers Customer, hashes password with BCrypt, queues verification email |
| `POST` | `/api/v1/auth/confirm-email` | `AllowAnonymous` (`auth`) | Confirms email using single-use hashed token |
| `POST` | `/api/v1/auth/validate-otp` | `AllowAnonymous` (`otp`) | Validates 6-digit OTP (5-attempt lockout) |
| `POST` | `/api/v1/auth/resend-otp` | `AllowAnonymous` (`otp`) | Generates & emails fresh 6-digit OTP (10 min expiry) |
| `POST` | `/api/v1/auth/login` | `AllowAnonymous` (`auth`) | Authenticates via Cookie (`useCookie=true`) or JWT + Refresh Token |
| `POST` | `/api/v1/auth/refresh` | `AllowAnonymous` (`auth`) | Rotates refresh token with token-family reuse detection |
| `POST` | `/api/v1/auth/forgot-password` | `AllowAnonymous` (`auth`) | Sends 1-hour password reset token |
| `POST` | `/api/v1/auth/reset-password` | `AllowAnonymous` (`auth`) | Resets password & revokes active refresh tokens |
| `POST` | `/api/v1/auth/logout` | `Authorize` | Revokes refresh token and clears auth cookie |
| `GET` | `/api/v1/auth/me` | `Authorize` | Returns current authenticated user profile |

### Flights (`/api/v1/flights`)
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/flights/airports` | `AllowAnonymous` (`search`) | Lists supported airports (Redis cached) |
| `GET` | `/api/v1/flights` | `AllowAnonymous` (`search`) | Filtered search, multi-currency pricing, sorting, pagination |
| `GET` | `/api/v1/flights/{id}` | `AllowAnonymous` (`search`) | Flight details with cabin class pricing |
| `GET` | `/api/v1/flights/{id}/seats` | `AllowAnonymous` (`search`) | Live seat map with cabin class, row metadata, and availability |

### Bookings (`/api/v1/bookings`)
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/bookings` | `VerifiedUser` | Paginated booking history for current user |
| `GET` | `/api/v1/bookings/{id}` | `VerifiedUser` | Booking details (IDOR-protected) |
| `POST` | `/api/v1/bookings` | `VerifiedUser` | Multi-passenger booking with row-locked seat reservation, coupons & points |
| `PUT` | `/api/v1/bookings/{id}/seats` | `VerifiedUser` | Modifies or swaps seat assignments prior to departure |
| `POST` | `/api/v1/bookings/{id}/cancel` | `VerifiedUser` | Cancels booking, releases seats, restores redeemed points |
| `GET` | `/api/v1/bookings/{id}/receipt` | `VerifiedUser` | Returns itemized payment receipt |
| `GET` | `/api/v1/bookings/{id}/ticket/pdf` | `VerifiedUser` | Streams QuestPDF boarding pass PDF with embedded QR code |

### Saved Travelers (`/api/v1/travelers`)
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/travelers` | `VerifiedUser` | Lists user's saved traveler profiles (masked PII) |
| `GET` | `/api/v1/travelers/{id}` | `VerifiedUser` | Gets single saved traveler (IDOR-protected) |
| `POST` | `/api/v1/travelers` | `VerifiedUser` | Creates saved traveler profile |
| `PUT` | `/api/v1/travelers/{id}` | `VerifiedUser` | Updates saved traveler profile |
| `DELETE` | `/api/v1/travelers/{id}` | `VerifiedUser` | Soft-deletes saved traveler profile |

### Payments, Webhooks & Refunds
| Method | Route | Policy | Description |
|---|---|---|---|
| `POST` | `/api/v1/payments/intent` | `VerifiedUser` (`payment`) | Creates/reuses idempotent Stripe PaymentIntent (`Idempotency-Key` required) |
| `GET` | `/api/v1/payments/booking/{bookingId}` | `VerifiedUser` | Gets payment status for booking (IDOR-protected) |
| `POST` | `/api/v1/webhooks/stripe` | `AllowAnonymous` | Stripe webhook receiver (`Stripe-Signature` verified + replay guarded) |
| `GET` | `/api/v1/refunds` | `VerifiedUser` | Lists user's refund requests |
| `GET` | `/api/v1/refunds/{refundId}` | `VerifiedUser` | Gets single refund record (IDOR-protected) |
| `POST` | `/api/v1/refunds/booking/{bookingId}` | `VerifiedUser` (`payment`) | Processes idempotent Stripe refund within 30-day window |

### Coupons & Rewards
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/coupons/active` | `VerifiedUser` | Lists currently active promotions |
| `POST` | `/api/v1/coupons/validate` | `VerifiedUser` | Validates coupon eligibility, min spend, and estimated discount |
| `GET` | `/api/v1/rewards` | `VerifiedUser` | Returns reward points balance & transaction ledger |
| `POST` | `/api/v1/rewards/redeem` | `VerifiedUser` | Applies reward points discount to a pending booking |

### RBAC Administration (`/api/v1/admin/*`)
| Method | Route | Policy | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/dashboard/stats` | `AdminOnly` | Operational & USD revenue metrics |
| `GET` | `/api/v1/admin/dashboard/audit-logs` | `AdminOnly` | Filterable, paginated audit trail |
| `POST` | `/api/v1/admin/flights/airports` | `AdminOnly` | Adds airport & invalidates cache |
| `POST` | `/api/v1/admin/flights` | `AdminOnly` | Creates flight + cabin classes + physical seat grid |
| `PUT` | `/api/v1/admin/flights/{id}` | `AdminOnly` | Updates flight schedule, status & dynamic cabin pricing |
| `DELETE` | `/api/v1/admin/flights/{id}` | `AdminOnly` | Soft-deletes flight (blocked if active bookings exist) |
| `GET` | `/api/v1/admin/bookings` | `AgentOrAdmin` | Searches all bookings by status, flight, or PNR |
| `POST` | `/api/v1/admin/bookings/{id}/status` | `AgentOrAdmin` | Transitions booking status via state machine |
| `GET` | `/api/v1/admin/coupons` | `AdminOnly` | Lists all coupons |
| `POST` | `/api/v1/admin/coupons` | `AdminOnly` | Creates promo coupon |
| `PATCH` | `/api/v1/admin/coupons/{id}/deactivate` | `AdminOnly` | Deactivates coupon |
| `DELETE` | `/api/v1/admin/coupons/{id}` | `AdminOnly` | Soft-deletes coupon |
| `GET` | `/api/v1/admin/users` | `AdminOnly` | Lists users with lockout status & spend metrics |
| `POST` | `/api/v1/admin/users/{id}/block` | `AdminOnly` | Locks out user & revokes active refresh tokens |
| `POST` | `/api/v1/admin/users/{id}/unblock` | `AdminOnly` | Clears user lockout |
| `PUT` | `/api/v1/admin/users/{id}/role` | `SuperAdminOnly` | Elevates or modifies user RBAC role |

### System & Operations
- `GET /health` (`AllowAnonymous`) — Liveness probe
- `GET /health/ready` (`AdminOnly`) — Readiness probe checking SQL Server, Redis, and EF Core
- `GET /admin/jobs` (`AdminOnly`) — Hangfire Background Jobs Dashboard

### swagger
<img width="1076" height="980" alt="image" src="https://github.com/user-attachments/assets/d9badc17-3e91-4114-9e4e-e6fb9f4b678f" />
<img width="1138" height="978" alt="image" src="https://github.com/user-attachments/assets/4fc7a912-ce99-4116-96c5-7f82d444f534" />
<img width="981" height="976" alt="image" src="https://github.com/user-attachments/assets/5846ffda-5c64-4d09-b065-b0e5345e2188" />

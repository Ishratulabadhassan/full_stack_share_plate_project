# SharePlate – Food Donation & Redistribution Platform

Semester project · BSIT-VII-B Lab · Air University Islamabad
Stack: .NET 10 · .NET MAUI Blazor Hybrid · ASP.NET Core Web API · EF Core (Npgsql) on Supabase PostgreSQL · SQLite · SignalR · Semantic Kernel (RAG) · Docker · xUnit

Restaurants and donors list surplus food. NGOs request it. The donor accepts one request, and the NGO marks the food picked up and then delivered. An **AI matching agent** ranks nearby NGOs for every new donation using quantity, food type, timing and capacity, and notifies them live.

---

## 1. Solution structure (Clean Architecture)

```
SharePlate.sln
├─ src/
│  ├─ SharePlate.Domain          Entities + business rules. No dependencies.
│  ├─ SharePlate.Application     Use cases, interfaces, DTOs, matching rules. Depends on Domain only.
│  ├─ SharePlate.Infrastructure  EF Core/Npgsql, repositories, JWT, cache, queue, Semantic Kernel, embeddings.
│  ├─ SharePlate.Api             Controllers, SignalR hub, background workers, Dockerfile. Composition root.
│  ├─ SharePlate.Shared.UI       All Razor screens + typed HttpClients + SignalR client (written once).
│  ├─ SharePlate.Web             Thin Blazor WebAssembly PWA host (admin dashboard).
│  └─ SharePlate.Mobile          Thin .NET MAUI Blazor Hybrid host (donors & NGOs), SQLite offline store.
└─ tests/SharePlate.Tests        xUnit: domain, application/AI, and API tests.
```

Dependencies point inward: `Api → Application ← Infrastructure`, `Application → Domain`. The apps only talk to the API over REST and SignalR. **Only the API holds the Supabase connection string.**

## 2. Where each mandatory feature lives

| # | Feature | Where (open these files in the viva) |
|---|---|---|
| 1 | REST APIs + typed HttpClient | `Api/Controllers/Controllers.cs` · `Shared.UI/Services/ApiClients.cs` (AuthApi, DonorApi, NgoApi, AdminApi) |
| 2 | Data access (EF Core + migrations, repositories) | `Infrastructure/Persistence/AppDbContext.cs`, `Repositories.cs`; interfaces in `Application/Abstractions/Persistence.cs` |
| 3 | Local SQLite | `Mobile/Services/DeviceStores.cs` (`SqliteOfflineStore`), used by `RolePage.LoadWithOfflineAsync` |
| 4 | Cache strategy | `Infrastructure/Services/CoreServices.cs` (`MemoryCacheService`). Available donations: 2 min TTL; dashboard summary: 30 s. Both cleared on any create/request/accept/cancel (`RemoveByPrefix`) |
| 5 | Queue strategy | `ChannelMatchingQueue` (bounded `Channel<Guid>`) + `Api/Workers/Workers.cs` (`MatchingWorker` with 3 retries; `ExpiryWorker`) |
| 6 | Authentication + roles | `AuthService`, `JwtTokenService`, ASP.NET Core Identity `PasswordHasher`. Roles Donor / Ngo / Admin with `[Authorize(Roles=…)]` |
| 7 | SignalR live updates | `Api/Realtime/LiveHub.cs` (`SignalRNotifier`) · `Shared.UI/Services/LiveUpdates.cs`. New donation → NGOs; match → that NGO; stats → admin chart |
| 8 | AI + RAG (Semantic Kernel) | `Application/Matching/*` (rules, `KnowledgeService`, `MatchingService`) · `Infrastructure/Ai/AiServices.cs` (`SemanticKernelMatchRanker`, `HashingEmbeddingService`) |
| 9 | Docker | `src/SharePlate.Api/Dockerfile` |
| 10 | Automated tests | `tests/SharePlate.Tests` (domain rules, matching/AI parsing, full API flow, background agent) |

### How the AI agent works (explain this in the viva)
1. A donor posts food. `DonationService` saves it and **enqueues** its id, so the donor isn't kept waiting.
2. `MatchingWorker` picks it up and runs `MatchingService`:
   - **Rules** (`FoodTypeRule`, `CapacityRule`, `DistanceRule`, `TimingRule`) score each verified NGO from 0–100. The 5 best are shortlisted.
   - **Retrieval (RAG):** `KnowledgeService` embeds the donation text and finds the most similar *knowledge chunks*, which are NGO profiles and past deliveries from **our own database**.
   - **Generation:** `SemanticKernelMatchRanker` sends the donation, the shortlist and the retrieved context to the LLM through Semantic Kernel. It gets back a ranked JSON list with a reason for each NGO.
   - If no AI key is set, or the call fails, `RuleBasedMatchRanker` is used instead. It implements the same interface (Liskov).
3. Suggestions are saved, the top 3 NGOs get a notification, and they receive a **live SignalR** "MatchSuggested" event.
4. Every delivered pickup is indexed as new knowledge, so later matches learn from history.

### SOLID in the code
- **S**: `DonationService` only handles donation use cases. Mapping is in `Mapping.cs`, HTTP errors in `ExceptionHandlingMiddleware`, and scoring in `MatchScorer`.
- **O**: new matching criteria are new `IMatchRule` classes registered in `Application/DependencyInjection.cs`. `MatchScorer` never changes. The same goes for `IEmbeddingService`: you can add a hosted embedding model as a new class.
- **L**: `SemanticKernelMatchRanker` and `RuleBasedMatchRanker` are interchangeable behind `IMatchRanker`. `BrowserStorage` and `SqliteOfflineStore` are interchangeable behind `IOfflineStore`.
- **I**: small repository interfaces, one per aggregate. The queue is split into `IMatchingQueue` (producer) and `IMatchingQueueReader` (consumer). Client APIs are split per role.
- **D**: Application defines `IClock`, `ICacheService`, `IRealtimeNotifier`, repositories and so on. Infrastructure or the API implement them, and DI wires everything in `AddInfrastructure` and `Program.cs`.

## 3. Data model (PostgreSQL on Supabase)

```mermaid
erDiagram
  users ||--o| organizations : "NGO profile"
  users ||--o{ donations : "donates"
  users ||--o{ notifications : receives
  donations ||--o{ donation_requests : "requested by"
  organizations ||--o{ donation_requests : makes
  donations ||--o| pickups : "collected via"
  organizations ||--o{ pickups : performs
  donations ||--o{ match_suggestions : "AI ranks"
  organizations ||--o{ match_suggestions : "is suggested"
  organizations ||--o{ knowledge_chunks : "RAG context"
  users {
    uuid Id PK
    string Email UK
    string PasswordHash
    string Role
    string City
    float Latitude
    float Longitude
  }
  organizations {
    uuid Id PK
    uuid UserId FK
    string Name
    float CapacityKgPerDay
    string AcceptedFoodTypes
    int PickupStartHour
    int PickupEndHour
    bool IsVerified
  }
  donations {
    uuid Id PK
    uuid DonorId FK
    string Title
    string FoodType
    float QuantityKg
    datetime ExpiresAt
    string Status
    uuid AssignedOrganizationId FK
  }
  donation_requests {
    uuid Id PK
    uuid DonationId FK
    uuid OrganizationId FK
    string Status
  }
  pickups {
    uuid Id PK
    uuid DonationId FK
    uuid OrganizationId FK
    string Status
    int BeneficiariesServed
  }
  match_suggestions {
    uuid Id PK
    uuid DonationId FK
    uuid OrganizationId FK
    float Score
    string Reason
    string Source
  }
  notifications {
    uuid Id PK
    uuid UserId FK
    string Title
    string Message
  }
  knowledge_chunks {
    uuid Id PK
    string SourceType
    uuid SourceId
    uuid OrganizationId
    string Text
    real_array Embedding
  }
```

## 4. REST endpoints

| Method | Route | Role |
|---|---|---|
| POST | `/api/auth/register`, `/api/auth/login` | public |
| GET | `/api/donations/available?foodType=&city=` (cached) | Ngo, Admin |
| GET / POST | `/api/donations/mine`, `/api/donations` | Donor |
| GET | `/api/donations/{id}` | any signed-in user |
| POST | `/api/donations/{id}/cancel` | Donor |
| POST / GET | `/api/donations/{id}/requests` | Ngo / Donor |
| POST | `/api/requests/{id}/accept` | Donor |
| GET | `/api/donations/{id}/matches` · POST `/rematch` | Donor, Admin / Admin |
| GET | `/api/matches/mine` | Ngo |
| GET · POST | `/api/pickups/mine` · `/{id}/picked-up` · `/{id}/delivered` | Ngo |
| GET · POST | `/api/organizations` · `/mine` · `/{id}/verify` | Admin / Ngo / Admin |
| GET | `/api/reports/summary` · `/donations?status=&foodType=&city=&search=` · `/daily?days=7` | Admin |
| GET | `/api/notifications/mine` | any signed-in user |
| WS | `/hubs/live` (SignalR, token in `access_token`) | any signed-in user |

Swagger UI is at `/swagger`.

---

## 5. Run it on your PC

**Prerequisites:** the lab's Visual Studio 2022 with the *.NET MAUI* and *ASP.NET* workloads, .NET 10 SDK (or newer), Docker Desktop (for step 6), and a free Supabase project.

1. **Supabase**: create a project. Go to *Connect* → *Session pooler* and copy the .NET connection string (it uses IPv4).
2. **Secrets** (never put them in code or the apps). From the repo root:
   ```bash
   cd src/SharePlate.Api
   dotnet user-secrets set "ConnectionStrings:Supabase" "Host=...pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.xxxx;Password=...;SSL Mode=Require"
   dotnet user-secrets set "Ai:ApiKey" "<your Groq key>"      # optional; without it the rule ranker is used
   ```
   For development, `appsettings.Development.json` already has a JWT key, an admin password and demo data switched on.
3. **Create the migration**. Do this before the first run:
   ```bash
   dotnet tool install --global dotnet-ef
   dotnet ef migrations add InitialCreate -p src/SharePlate.Infrastructure -s src/SharePlate.Api
   ```
   The API applies migrations on start-up.
4. **Run the API**: `dotnet run --project src/SharePlate.Api`, then open http://localhost:5080/swagger.
   - Admin: `admin@shareplate.pk` / `Admin@12345`
   - Demo donor: `donor@demo.pk`. Demo NGOs: `ngo1@demo.pk`, `ngo2@demo.pk`, `ngo3@demo.pk`. Password for all demo accounts: `Demo@1234`
5. **Run the dashboard (PWA)**: `dotnet run --project src/SharePlate.Web` and open http://localhost:5090.
   **Run the mobile app**: in Visual Studio, set `SharePlate.Mobile` as the startup project, pick an Android emulator or Windows Machine, and press F5. The emulator reaches the API at `10.0.2.2:5080` automatically.
   Tip: right-click the solution → *Configure Startup Projects* → *Multiple* to start the API, Web and Mobile together.
6. **Tests**: `dotnet test tests/SharePlate.Tests`. These use an in-memory database and no AI key, so they run anywhere. Take a screenshot of the passing run for the viva.

## 6. Deploy

- **API (Docker).** From the repo root:
  ```bash
  docker build -f src/SharePlate.Api/Dockerfile -t shareplate-api .
  docker run -p 8080:8080 --env-file .env shareplate-api      # copy .env.example → .env first
  ```
  Push the repository to GitHub and create a *Web Service* from the Dockerfile on any Docker host (e.g. Render, Railway, Azure Container Apps). Set the same environment variables as in `.env.example` and port **8080**.
- **Dashboard (PWA).** Put the deployed API URL in `src/SharePlate.Web/wwwroot/appsettings.json`. Then run `dotnet publish src/SharePlate.Web -c Release` and host the `bin/Release/net10.0/publish/wwwroot` folder on Netlify, Azure Static Web Apps or GitHub Pages. Add that URL to `Cors__Origins__0` on the API. Open it in Chrome/Edge and choose **Install** to install it as an app.
- **Mobile.** Put the deployed API URL in `MauiProgram.DeployedApiUrl`, then build a Release APK and install it on real phones.

## 7. Testing with real users (≥ 5)

Give 3 donors (restaurants, home cooks or classmates acting as donors) and 2 NGO testers one task each: *list food* or *request → collect → deliver*. Then ask:
1. Could you finish the task without help? (yes / with help / no)
2. What confused you?
3. Did the AI suggestion make sense? (1–5)
4. How fast did it feel? (1–5)
5. One thing you would change.

Write every bug or complaint in a table with these columns: `# | Found by | Problem | Fix | Commit`. Bring it to the viva together with the passing test run.

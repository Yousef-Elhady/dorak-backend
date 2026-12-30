# Dorak Backend (دورك)

ASP.NET Core (.NET 9) Web API for **Dorak**, an Egyptian rotating savings (gam'iya) Flutter application, backed by Entity Framework Core and PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`).

## Project Structure

```text
dorak-backend/
├── Dorak.sln
├── .env.example
├── src/Dorak.Api/
│   ├── Common/
│   │   ├── Errors/          # Global exception middleware & unified error shape
│   │   └── Persistence/     # DorakDbContext, design-time factory, EF Core migrations
│   └── Features/
│       ├── Auth/            # Implemented: register, login, refresh rotation, profile
│       ├── Gamiyas/         # Planned
│       ├── Rounds/          # Planned
│       ├── Payments/        # Planned
│       ├── Memberships/     # Planned
│       └── Notifications/   # Planned
└── tests/Dorak.Api.Tests/   # xUnit end-to-end integration tests
```

## Getting Started

1. **Configure database & JWT secrets** (never commit real secrets):
   - Copy `.env.example` or use `dotnet user-secrets`:
     ```powershell
     dotnet user-secrets --project src/Dorak.Api init
     dotnet user-secrets --project src/Dorak.Api set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=dorak_dev;Username=postgres;Password=YOUR_PASSWORD"
     dotnet user-secrets --project src/Dorak.Api set "Jwt:SecretKey" "YOUR_32_PLUS_CHAR_RANDOM_SECRET"
     ```
2. **Apply EF Core migrations**:
   ```powershell
   dotnet ef database update --project src/Dorak.Api
   ```
3. **Run the API** (listens on `http://localhost:5000`, reachable from Android emulator via `http://10.0.2.2:5000`):
   ```powershell
   dotnet run --project src/Dorak.Api
   ```
   Swagger UI is available at `http://localhost:5000/swagger` in Development.

4. **Run automated tests**:
   ```powershell
   dotnet test
   ```

## Auth Endpoints

| Method | Route | Auth | Description |
| --- | --- | --- | --- |
| `POST` | `/auth/register` | Public | Register via email/phone, returns `201` with `user` + `tokens` |
| `POST` | `/auth/login` | Public | Authenticate via email or phone `identifier`, returns `200` with `user` + `tokens` |
| `POST` | `/auth/refresh` | Public | Rotate refresh token (revokes old token), returns `200` with `tokens` |
| `GET` | `/auth/profile` | Bearer JWT | Returns `200` with `{ "user": ... }` |

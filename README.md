# StageUP QR System

ASP.NET Core MVC application for managing events, invitations, digital QR tickets, attendance, users, and live attendance dashboards.

## Requirements

- .NET 8 SDK
- SQLite

## Local setup

1. Configure `ConnectionStrings:DefaultConnection` and `PublicHost` with environment variables or user secrets.
2. Set both `VIVUQE_ADMIN_EMAIL` and `VIVUQE_ADMIN_PASSWORD` as process environment variables only when provisioning the first administrator.
3. Run `dotnet restore` and `dotnet run`.
4. Remove both bootstrap environment variables after the administrator has been created.

The application applies EF Core migrations at startup and fails fast if migration fails. Runtime databases, Data Protection keys, generated QR files, and uploaded event images must not be committed.

Copy `.env.example` values into your local environment configuration; do not commit the resulting environment file. SQLite databases, Data Protection keys, generated QR codes, and runtime event uploads are ignored by Git.

## Roles

- `Admin`: manages events, users, imports, and settings.
- `User`: event operator restricted to the assigned event.
- `Senior`: read-only access restricted to the assigned event.

## Security notes

- Production must use HTTPS and persistent Data Protection keys stored outside the repository.
- Assign every non-admin user to an event before use.
- Ticket QR codes identify tickets by random token; scanning only opens a confirmation screen. Attendance changes are POST operations.

## Verification

```powershell
dotnet build
```

No automated test project is currently included.

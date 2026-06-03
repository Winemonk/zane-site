# Verification Commands

This project does not use CI in the first release. Run the relevant checks before marking a milestone complete.

## API

```powershell
dotnet test apps\api\Zane.Tests\Zane.Tests.csproj
dotnet build ZaneSite.slnx
```

## Frontend

```powershell
corepack enable
pnpm install
pnpm typecheck
pnpm build
```

## Docker

```powershell
docker compose -f deploy\docker-compose.yml up --build
```

Then verify:

- API health: `http://localhost:5080/api/health`
- Caddy route: `http://localhost:8080/home`
- Admin route: `http://localhost:8080/admin`

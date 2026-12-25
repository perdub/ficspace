# Ficspace

Лёгкий сайт для фанфиков на **ASP.NET Core (.NET 11) Razor Pages + PostgreSQL**.

## Docker Compose (готовый образ из GHCR)

```bash
cp .env.example .env
# Поменяй POSTGRES_PASSWORD и (опционально) SEED_ADMIN_PASSWORD
docker compose up -d
```

Сайт: `http://localhost:8080` · Health: `/health`, `/health/ready`.

## Docker Run

```bash
docker network create ficspace

docker run -d --name ficspace-db --network ficspace \
  -e POSTGRES_DB=ficspace \
  -e POSTGRES_USER=ficspace \
  -e POSTGRES_PASSWORD=change_me \
  -v ficspace_pg:/var/lib/postgresql/data \
  postgres:17-alpine

docker run -d --name ficspace --network ficspace -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="Host=ficspace-db;Port=5432;Database=ficspace;Username=ficspace;Password=change_me" \
  -e Ficspace__ApplyMigrationsOnStartup=true \
  -v ficspace_data:/app/data \
  ghcr.io/perdub/ficspace:latest
```

## Настройки

В env только подключение к БД и путь к данным (`/app/data`).
Всё остальное (квота **20 МБ**, лимиты файлов, кэш внешних `https://` медиа, **Argon2id PoW**, список путей для челленджа, Google OAuth, Turnstile) хранится в таблице **`AppSettings`** в PostgreSQL и меняется в **`/admin/security`**.

## Сборка и тесты

```bash
dotnet build Ficspace.slnx -c Release
dotnet test tests/Ficspace.Tests/Ficspace.Tests.csproj -c Release
```

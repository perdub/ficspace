# Ficspace

Лёгкая платформа для публикации и чтения фанфиков на **ASP.NET Core (.NET 11) Razor Pages + PostgreSQL**.

## Основные возможности

- **Каталог и читалка**: фандомы (с разделом обсуждений/форума), теги, новая шкала рейтингов (`0+`, `12+`, `16+`, `18+`, `Б/Р`), светлая/тёмная тема, настройки шрифта/ширины, PhotoSwipe для изображений.
- **Видимость**: `Public`, `Unlisted` (по `ShareToken`), `Private` — отдельно для фанфиков **и** глав.
- **Студия автора и редактор**: управление работой отдельно от текста, перетаскивание глав (**SortableJS**), ссылки между главами по стабильному ID (`[[chapter:{id}|Название]]`), шорткод аудио (`::audio[Название](/media/{id})`), санитайзинг через **Markdig + HtmlSanitizer**.
- **Медиа и квоты**:
  - Локальные загрузки и внешние ресурсы (**только `https://` и только по доменному имени**, без IP-литералов, с SSRF-защитой, проверкой magic bytes и локальным кэшем).
  - Квота **20 МБ на пользователя** по умолчанию (настраивается).
  - Поддержка **соавторов** — файлы, загруженные соавтором в фанфик, списываются с квоты **владельца фанфика**.
  - Защита от переиспользования чужих `/media/{guid}` в своих главах.
- **Права и безопасность**:
  - Гранулярные скоупы (`fandom.create`, `comment.create`, `message.send`, `media.upload`, `media.external`, `slug.claim` и др.) с суточными лимитами и точечными оверрайдами на пользователя.
  - **Argon2id Proof-of-Work** с адаптивным повышением сложности только для подозрительных запросов (`RequestRiskScorer`).
  - Автоматический заголовок целостности `X-Body-Sha256` через **Axios** (`window.fsHttp`) и проверка на сервере (`BodyHashMiddleware`).
  - Админка `/admin/security` (глобальные настройки Argon2id, список адресов с челленджем, квота медиа, строгий `X-Body-Sha256`), `/admin/scopes`, `/admin/slugs`.
- **Короткие адреса** (`example.com/name`) по заявке с проверкой зарезервированных имён.
- **Опциональный Google OAuth** (`GOOGLE_CLIENT_ID` / `GOOGLE_CLIENT_SECRET`).

## Быстрый старт через Docker Compose

```bash
cp .env.example .env
# Укажите надёжный POSTGRES_PASSWORD и при желании SEED_ADMIN_PASSWORD
docker compose up -d --build
```

Приложение будет доступно на `http://localhost:8080`.
Проверки состояния: `/health` (liveness) и `/health/ready` (доступность PostgreSQL).

## Запуск через `docker run` (образ из GHCR)

Для приватного пакета сначала авторизуйтесь в GHCR:

```bash
echo "$GHCR_TOKEN" | docker login ghcr.io -u perdub --password-stdin
docker pull ghcr.io/perdub/ficspace:latest
```

Запуск PostgreSQL и приложения в общей сети:

```bash
docker network create ficspace-net

docker run -d \
  --name ficspace-db \
  --network ficspace-net \
  -e POSTGRES_DB=ficspace \
  -e POSTGRES_USER=ficspace \
  -e POSTGRES_PASSWORD=change_me_in_production \
  -v ficspace_pgdata:/var/lib/postgresql/data \
  postgres:17-alpine

docker run -d \
  --name ficspace-app \
  --network ficspace-net \
  -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="Host=ficspace-db;Port=5432;Database=ficspace;Username=ficspace;Password=change_me_in_production" \
  -e Ficspace__ApplyMigrationsOnStartup=true \
  -e Ficspace__SeedAdminEmail=admin@ficspace.local \
  -e Ficspace__SeedAdminPassword=change_me_admin \
  -v ficspace_data:/app/data \
  ghcr.io/perdub/ficspace:latest
```

## Переменные окружения и настройки `AppSettings`

В переменных окружения оставлен только минимум для старта контейнера (`ConnectionStrings__DefaultConnection`, `Ficspace__Storage__DataPath=/app/data`, опционально `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD`).

Все остальные настройки (квота **20 МБ**, лимиты картинок/аудио, кэш внешних медиа, параметры **Argon2id PoW**, строгий хеш тела, Google OAuth, Turnstile) хранятся в **key-value таблице `AppSettings`** в PostgreSQL и редактируются прямо в `/admin/security`.

## CI/CD и очистка GHCR

- `.github/workflows/ci.yml` — на каждый push/PR в `main`: сборка Tailwind CSS, `dotnet build`, `dotnet test`, проверочная сборка Docker-образа.
- `.github/workflows/cd.yml` — публикация образа в `ghcr.io/perdub/ficspace:latest` и автоматическое удаление старых версий пакета (`min-versions-to-keep: 1`), чтобы не превышать лимит хранилища для приватных пакетов GitHub.

## Локальная разработка и тесты

```bash
# Сборка CSS (один раз / при изменении стилей)
cd src/Ficspace && npm install && npm run build:css && cd ../..

# Сборка и тесты .NET 11
dotnet build Ficspace.slnx -c Release
dotnet test tests/Ficspace.Tests/Ficspace.Tests.csproj -c Release
```

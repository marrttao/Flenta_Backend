# Flenta Backend

## Административный API

Админ-панель включает обзор, клиентов, операции, ручной KYC, уведомления и поддержку.
Контракты, права, миграции и проверка описаны в [docs/DESKTOP.md](docs/DESKTOP.md). Проверка доступа выполняется
по свежему профилю Supabase на каждом запросе. Нужны подтверждённый email
и точное значение admin в поле app_metadata.role. Изменяемые пользователем
user_metadata, параметры запроса и поля профиля из браузера прав не дают.
Роль назначает владелец Supabase доверенной серверной операцией; приложение
не назначает роли и не меняет системную роль authenticated.

Для каталога клиентов передай в backend переменную Admin__SupabaseSecretKey
с Supabase secret key (sb_secret_...) либо legacy service_role key. Обычная
авторизация продолжает использовать Supabase__PublishableKey. Секретный ключ
не передаётся во frontend. Используются существующие настройки Supabase и Banking;
для локального запуска их можно положить в .env.local (см. «Конфигурация»).

Overview возвращает UTC-день, число зарегистрированных пользователей, количество
клиентов с последним сохранённым статусом KYC Verified и семь последних операций.
Удалённые из Auth пользователи не входят в счётчики клиентов. Это отчёт по последним
записям, а доступ к банковским операциям по-прежнему определяет отдельная KYC policy.
Снимок каталога ограничен 100000 пользователей: при превышении или изменении
каталога во время чтения возвращается ошибка доступности, а не частичные счётчики.
Clients использует серверную пагинацию Supabase, фильтр каталога и статусы из
существующих таблиц KYC. Отсутствующие настройки и недоступные сервисы дают 503.

Все ответы административных маршрутов имеют Cache-Control: no-store.
Изменения баланса проводятся отдельной операцией ledger; административные решения
требуют подтверждения пароля, причины и неизменяемого журнала. Миграции подготовлены
для отдельной проверки; приложение не применяет их при запуске.
Обычным пользователям административный API возвращает 403, без сессии — 401.

## Что реализовано

ASP.NET Core API на .NET 10: регистрация, вход, MFA и сессии через Supabase Auth, KYC через Didit,
счета, карты, переводы, платежи, обмен, цели, выписки и аналитика на PostgreSQL, поддержка,
уведомления, восстановление пароля через Telegram и административный API. Банковская часть —
учебная песочница: внешних платежей нет. Полное описание — в [docs/DESKTOP.md](docs/DESKTOP.md).

## Структура

```text
src/
  Flenta.Domain/          Сущности, объекты-значения и бизнес-ошибки.
  Flenta.Application/     Сценарии приложения и интерфейсы внешних зависимостей.
  Flenta.Infrastructure/  Реализации интерфейсов и внешние интеграции.
  Flenta.Api/             Контроллеры, конфигурация HTTP и обработка ошибок.
tests/
  Flenta.Tests/           Тесты домена, границ архитектуры и HTTP API.
```

Направление ссылок между проектами:

```text
Application    -> Domain
Infrastructure -> Application, Domain
Api            -> Application, Infrastructure
```

Domain не зависит от других проектов и NuGet-пакетов. Application не знает о
Supabase, HTTP или конкретной базе данных. Api ссылается на Infrastructure для
регистрации реализаций в DI-контейнере; контроллеры используют интерфейсы Application.

## ООП и паттерны

- **Инкапсуляция:** идентификатор `Entity` нельзя изменить после создания;
  `EmailAddress` создаётся только через проверяющий фабричный метод и неизменяем.
- **Value Object:** адреса сравниваются по значению, а не по ссылке на объект.
  Проверка синтаксиса не подтверждает существование почты и не заменяет её верификацию.
- **Dependency Inversion / Adapter:** Application объявляет `IClock`,
  Infrastructure реализует его через `SystemClock`. Так же подключены Supabase (`IIdentityProvider`),
  Didit (`IKycProvider`) и Telegram.
- **Dependency Injection:** `Program.cs` собирает приложение; `StatusController`
  получает `IClock` через конструктор. В тестах часы заменяются фиксированными.
- **Repository:** `IBankingRepository`, `IFinanceRepository`, `IKycRepository` и другие интерфейсы
  описывают нужные сценариям запросы. Универсального CRUD-репозитория нет.
- **Unit of Work:** `IBankingUnitOfWork` проводит операцию, проводки и уведомления одной транзакцией.

`Application/Features` содержит сценарии по функциям, `AddApplication` регистрирует их сервисы.

## Запуск

Нужен SDK **.NET 10.0.402** (версия закреплена в `global.json`). Все команды ниже
выполняются из корня `Flenta_Backend`.

```sh
dotnet restore Flenta.Backend.sln --locked-mode
dotnet build Flenta.Backend.sln --no-restore --configuration Release
dotnet test Flenta.Backend.sln --no-build --no-restore --configuration Release
```

Для текущего облачного окружения сначала активируйте установленный SDK и каталоги:

```sh
export DOTNET_ROOT=/workspace/.dotnet
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_HOME=/workspace/.dotnet-cli
export NUGET_PACKAGES=/workspace/.nuget/packages
export TMPDIR=/workspace/.dotnet-tmp
export XDG_RUNTIME_DIR=/workspace/.dotnet-tmp
export XDG_DATA_HOME=/workspace/.dotnet-cli/share
export XDG_CONFIG_HOME=/workspace/.dotnet-cli/config
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
mkdir -p "$DOTNET_CLI_HOME" "$NUGET_PACKAGES" "$TMPDIR"
chmod 700 "$XDG_RUNTIME_DIR"
```

В облачной среде домашний каталог доступен только для чтения. Переменные XDG
переносят служебные данные и файлы синхронизации .NET в доступные каталоги.

API для разработки:

```sh
dotnet run --project src/Flenta.Api --no-launch-profile --configuration Release --no-build -- \
  --environment Development --urls http://127.0.0.1:5080
```

Проверки из другого терминала:

```sh
curl --fail http://127.0.0.1:5080/health
curl --fail http://127.0.0.1:5080/api/status
curl --fail http://127.0.0.1:5080/openapi/v1.json
```

- `GET /health` — работоспособность процесса; внешние сервисы пока не проверяет.
- `GET /api/status` — JSON с именем сервиса, статусом и временем UTC.
- `GET /openapi/v1.json` — документ OpenAPI с кодами ответов и схемой Bearer.
- `GET /swagger` — Swagger UI. Кнопка Authorize принимает access token.
  Обе страницы доступны в Development; в другом окружении их включает `OpenApi__Enabled=true`.
- Ошибки возвращаются в формате Problem Details с `traceId`; доменные ошибки
  валидации дают HTTP 400 и стабильный `code`. Неожиданные ошибки дают HTTP 500
  без внутренних сообщений в ответе. Стандартные HTTP-ошибки также используют Problem Details.

Зависимости с NuGet фиксируются в `packages.lock.json`. Обновлять их следует явно,
проверять изменения lock-файлов и повторно запускать сборку и тесты.

## Конфигурация

Настройки читаются из `appsettings.json` и переменных окружения. Для локального запуска:

```sh
cp .env.example .env.local
```

API ищет `.env.local`, затем `.env` от текущей папки до корня репозитория и берёт первый найденный файл.
Уже заданные переменные окружения имеют приоритет, пустые значения пропускаются. Оба файла исключены из Git.
Тесты эти файлы не читают.

- С примером настроек API запускается сразу: Didit и Telegram выключены, для входа нужны `Supabase__Url`
  и `Supabase__PublishableKey`, для банковских разделов — `Banking__ConnectionString`.
- `Banking__CardEncryptionKey` и `TelegramPasswordRecovery__HmacKey` — base64 от 32 случайных байт
  (`openssl rand -base64 32`). Неверный ключ останавливает запуск с понятной ошибкой.
- Чтобы работала регистрация из мобильного приложения, шаблон письма «Confirm signup» в Supabase
  должен содержать код `{{ .Token }}`.
- `AllowedHosts` при развёртывании нужно настроить под домен сервиса.

Миграции приложение не применяет. Список, порядок и предупреждения — в [docs/DESKTOP.md](docs/DESKTOP.md).

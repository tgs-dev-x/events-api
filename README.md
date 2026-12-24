# Events API

REST API для управления мероприятиями и бронированиями на ASP.NET Core (.NET 11).

Проект построен по принципам чистой архитектуры (Clean Architecture) 
с разделением на четыре слоя: Domain, Application, Infrastructure и Presentation.

## Стек

- .NET 11 / ASP.NET Core Web API
- Swagger (OpenAPI)
- Mapperly для маппинга DTO и доменных сущностей
- FluentValidation для проверки входных DTO на уровне Application
- xUnit v3 + FluentAssertions + NSubstitute для тестов
- PostgreSQL + Entity Framework Core (Npgsql)
- Microsoft Testing Platform (MTP) для запуска тестов
- Testcontainers для интеграционных тестов с PostgreSQL
- `BackgroundService` для отложенной обработки бронирований

## Требования

- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- Запущенный PostgreSQL и пользователь с правами на создание и изменение схемы базы данных (для запуска приложения)
- Docker (для запуска PostgreSQL через Docker Compose и выполнения интеграционных тестов)

## Сборка и запуск

```bash
git clone https://github.com/tgs-dev-x/events-api.git
cd events-api
```

### Подготовка базы данных

Можно использовать существующий экземпляр PostgreSQL или запустить его через Docker Compose.

Для запуска через Docker Compose необходимо создать файл `.env` в корне репозитория:

```
POSTGRES_PASSWORD=your_password
```

По умолчанию используются следующие параметры:

| Параметр | Значение |
|----------|----------|
| Версия PostgreSQL | 17 |
| Хост | localhost |
| Порт | 5432 |
| База данных | eventapi |
| Пользователь | postgres |

Имя базы данных и пользователя можно переопределить через переменные `POSTGRES_DB` и `POSTGRES_USER` в файле `.env`.

Запуск PostgreSQL:

```bash
docker compose up -d
```

Порт 5432 на хосте должен быть свободен.

Остановка и удаление контейнера с сохранением данных:

```bash
docker compose down
```

Данные PostgreSQL сохраняются в именованном Docker volume.

### Запуск приложения

Настройка строки подключения через User Secrets:

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=eventapi;Username=postgres;Password=your_password" --project EventsApi.Presentation
```

Параметры строки подключения должны соответствовать настройкам используемого экземпляра PostgreSQL.

```bash
dotnet build
dotnet run --project EventsApi.Presentation
```

После запуска Swagger UI доступен по адресу:

- http://localhost:5000/swagger

> **⚠️ Swagger доступен только в окружении `Development`.**
> При запуске с `ASPNETCORE_ENVIRONMENT=Production` эндпоинты `/openapi` и `/swagger` не регистрируются.
> По умолчанию `dotnet run` использует профиль из `launchSettings.json` с `ASPNETCORE_ENVIRONMENT=Development`, поэтому Swagger работает.

### Миграции базы данных

Схема PostgreSQL управляется миграциями EF Core.
Миграции и `AppDbContext` находятся в проекте `EventsApi.Infrastructure`.

При запуске приложения неприменённые миграции автоматически применяются через `MigrateDatabaseAsync()`.

Для выполнения команд требуется инструмент `dotnet-ef`. Если он ещё не установлен:

```bash
dotnet tool install --global dotnet-ef --version 11.0.1
```

Все команды выполняются из корня репозитория.

Пример создания миграции после изменения модели.

```bash
dotnet ef migrations add AddEventIndexes --project EventsApi.Infrastructure --startup-project EventsApi.Presentation --output-dir Data/Migrations
```

Ручное применение миграций со строкой подключения из User Secrets:

```bash
dotnet ef database update --project EventsApi.Infrastructure --startup-project EventsApi.Presentation -- --environment Development
```

- `--project` — проект, содержащий DbContext и миграции.
- `--startup-project` — запускаемый проект, содержащий конфигурацию приложения.

## Эндпоинты

### Мероприятия

| Метод  | Путь            | Описание                | Ответы        |
|--------|-----------------|-------------------------|---------------|
| GET    | `/events`       | Поиск мероприятий с фильтрацией, сортировкой и пагинацией | 200, 400 |
| GET    | `/events/{id}`  | Мероприятие по id       | 200, 404      |
| POST   | `/events`       | Создать мероприятие     | 201, 400      |
| PUT    | `/events/{id}`  | Обновить мероприятие    | 204, 400, 404 |
| DELETE | `/events/{id}`  | Удалить мероприятие     | 204, 404      |

При удалении мероприятия через `DELETE /events/{id}` связанные брони удаляются
каскадно. Последующий `GET /bookings/{id}` для такой брони возвращает `404 Not Found`.

#### Количество мест

Мероприятие содержит два поля:

| Поле | Тип | Описание |
|------|-----|----------|
| `totalSeats` | int | Общее количество мест; обязательно при создании и обновлении, должно быть больше нуля |
| `availableSeats` | int | Текущее количество свободных мест; вычисляется сервером |

При создании `availableSeats` равно `totalSeats`.
Каждая успешная заявка на бронирование сразу занимает одно место,
ещё до подтверждения фоновым сервисом.

Если свободных мест нет, `POST /events/{id}/book` возвращает
`409 Conflict`, новая бронь не создаётся.

При обновлении мероприятия количество уже занятых мест сохраняется.
Уменьшить `totalSeats` ниже количества занятых мест нельзя — API вернёт `400 Bad Request`.

### Бронирования

| Метод | Путь                  | Описание                              | Ответы        |
|-------|-----------------------|---------------------------------------|---------------|
| POST  | `/events/{id}/book`   | Создать бронь для мероприятия         | 202, 404, 409 |
| GET   | `/bookings/{id}`      | Получить бронь по идентификатору      | 200, 404      |

#### Модель `Booking`

| Поле          | Тип             | Описание                                             |
|---------------|-----------------|------------------------------------------------------|
| `id`          | Guid            | Уникальный идентификатор брони                       |
| `eventId`     | Guid            | Идентификатор мероприятия                            |
| `status`      | BookingStatus   | Текущий статус брони                                 |
| `createdAt`   | DateTime (UTC)  | Дата и время создания                                |
| `processedAt` | DateTime? (UTC) | Дата и время обработки; `null`, пока бронь `Pending` |

#### Статусы `BookingStatus`

| Значение    | Описание                            |
|-------------|-------------------------------------|
| `Pending`   | Бронь создана, ожидает обработки     |
| `Confirmed` | Бронь подтверждена                   |
| `Rejected`  | Бронь отклонена                      |

Статусы сериализуются строками (`JsonStringEnumConverter`).

## Фильтрация, сортировка и пагинация

`GET /events` поддерживает следующие query-параметры (все опциональны):

| Параметр   | Тип       | По умолчанию   | Описание                                                              |
|------------|-----------|----------------|-----------------------------------------------------------------------|
| `title`    | string    | —              | Поиск по названию. Регистронезависимый, частичное совпадение          |
| `from`     | DateTime (UTC)  | —              | События, начинающиеся не раньше указанной даты (`StartAt >= from`)    |
| `to`       | DateTime (UTC)  | —              | События, заканчивающиеся не позже указанной даты (`EndAt <= to`)      |
| `page`     | int       | `1`            | Номер страницы (>= 1)                                                  |
| `pageSize` | int       | `10`           | Размер страницы (1..100)                                               |
| `sort`     | string[]  | `StartAt:asc`  | Сортировка в формате `field:direction`. Можно передавать несколько раз |

Допустимые поля сортировки: `Title`, `StartAt`, `EndAt`.
Допустимые направления: `asc` (по умолчанию), `desc`.

Все фильтры объединяются логическим **И**.

### Поведение при некорректных параметрах

- `sort` с неизвестным полем или направлением — `400 Bad Request` (`DataValidationException`);
- `page` < 1 — нормализуется в `1`;
- `pageSize` вне диапазона `1..100` — обрезается до ближайшей границы.

## Фоновая обработка бронирований

Реализована в слое Application классом `BookingProcessingBackgroundService`,
зарегистрированным через `AddHostedService` в `AddApplicationServices()`.

Алгоритм:

1. В отдельном scope фоновый сервис получает идентификаторы броней со статусом `Pending`.
2. Обработка броней запускается параллельно. Для каждой брони выполняется задержка 2 секунды, имитирующая обращение к внешней системе.
3. После задержки сервис захватывает общий семафор и загружает бронь в новом scope. Если она всё ещё в `Pending`, сервис переводит её в `Confirmed`, заполняет `processedAt` и сохраняет изменения.
4. При ошибке обработки сервис пытается перевести ожидающую бронь в `Rejected` и освободить занятое ею место.
5. После завершения группы сервис ждёт 1 секунду перед следующим опросом.

Отмена во время задержки или ожидания семафора завершает обработку
через `CancellationToken`; ещё не обработанные брони остаются в `Pending`.
Ошибки логируются через `ILogger`.

## Синхронизация и защита от овербукинга

`BookingSynchronization` зарегистрирован как Singleton и содержит общий
`SemaphoreSlim(1, 1)`. Его используют `BookingService`, `EventService`
и фоновый сервис.

При создании брони семафор защищает всю последовательность:

- получение мероприятия;
- проверку и резервирование свободного места через `TryReserveSeats()`;
- создание и сохранение брони;
- сохранение нового количества свободных мест.

В пределах одного процесса семафор защищает проверку и резервирование места.
Новая бронь и изменение `availableSeats` сохраняются одним вызовом `SaveChangesAsync()`.

Тот же семафор используется при обновлении и удалении мероприятий,
а также при подтверждении или отклонении броней в фоне.
Это согласует операции, изменяющие состояние мероприятия и брони.

Сервисы и фоновый обработчик захватывают семафор через `WaitAsync()`.
Семафор освобождается в `finally`.

## Примеры

### Фильтрация по названию и датам + пагинация

```http
GET /events?title=конц&from=2026-01-01T00:00:00Z&to=2027-01-01T00:00:00Z&page=2&pageSize=5
```

### Несколько сортировок

```http
GET /events?sort=Title:asc&sort=StartAt:desc
```

### Успешный ответ (200)

```json
{
  "items": [
    {
      "id": "fc65fd3a-b6a5-4272-965a-1323b2ef0cf4",
      "title": "Концерт",
      "description": "Рок-концерт",
      "startAt": "2026-06-01T18:00:00Z",
      "endAt": "2026-06-01T21:00:00Z",
      "totalSeats": 3,
      "availableSeats": 3
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalCount": 25,
  "totalPages": 3
}
```

### POST /events — запрос

```json
{
  "title": "Концерт",
  "description": "Рок-концерт",
  "startAt": "2026-06-01T18:00:00Z",
  "endAt": "2026-06-01T21:00:00Z",
  "totalSeats": 3
}
```

### POST /events — успешный ответ (201)

```json
{
  "id": "fc65fd3a-b6a5-4272-965a-1323b2ef0cf4",
  "title": "Концерт",
  "description": "Рок-концерт",
  "startAt": "2026-06-01T18:00:00Z",
  "endAt": "2026-06-01T21:00:00Z",
  "totalSeats": 3,
  "availableSeats": 3
}
```

### POST /events/\{id\}/book — успешный ответ (202)

Тело запроса не требуется. Заголовок `Location` содержит ссылку на созданную бронь.

```json
{
  "id": "6f1c2a9e-3b4d-4a7e-9c1f-2d3e4f5a6b7c",
  "eventId": "1a2b3c4d-5e6f-7a8b-9c0d-1e2f3a4b5c6d",
  "status": "Pending",
  "statusDescription": "Бронь создана, ожидает обработки",
  "createdAt": "2026-06-01T10:00:00Z",
  "processedAt": null
}
```

### GET /bookings/\{id\} — успешный ответ (200)

```json
{
  "id": "6f1c2a9e-3b4d-4a7e-9c1f-2d3e4f5a6b7c",
  "eventId": "1a2b3c4d-5e6f-7a8b-9c0d-1e2f3a4b5c6d",
  "status": "Confirmed",
  "statusDescription": "Бронь подтверждена",
  "createdAt": "2026-06-01T10:00:00Z",
  "processedAt": "2026-06-01T10:00:02Z"
}
```

### Сценарий: создание брони и её обработка

1. Создать мероприятие: `POST /events` → `201`.
2. Забронировать: `POST /events/{id}/book` → `202 Accepted`, `Location: /bookings/{id}`,
   в теле `"status": "Pending"`.
3. Сразу запросить `GET /bookings/{id}` → `200`, `"status": "Pending"`.
4. Подождать 2–3 секунды и повторить запрос → `"status": "Confirmed"`,
   `"processedAt"` заполнен.

### Сценарий: защита от овербукинга

1. Создать мероприятие через `POST /events` с `"totalSeats": 3`.
   В ответе: `"totalSeats": 3`, `"availableSeats": 3`.
2. Выполнить три запроса `POST /events/{id}/book`.
   Каждый возвращает `202 Accepted` и отдельную бронь.
3. Запросить `GET /events/{id}` — `availableSeats` равно `0`.
4. Выполнить четвёртый запрос бронирования — получить `409 Conflict`.
   Дополнительная бронь не создаётся.
5. Подождать несколько секунд и проверить созданные брони
   через `GET /bookings/{id}` — статус `Confirmed`, поле `processedAt` заполнено.

## Валидация

Валидация входных DTO выполняется в слое Application с помощью FluentValidation.

- `title` — обязателен, не более 100 символов;
- `startAt` — обязателен, передаётся в UTC, например `2026-06-01T18:00:00Z`;
- `endAt` — обязателен, передаётся в UTC и должен быть позже `startAt`;
- `description` — опционален, не более 100 символов;
- `totalSeats` — обязателен при создании и обновлении, должен быть больше нуля;
- при обновлении `totalSeats` не может быть меньше количества уже занятых мест.

## Формат ошибок

Все ошибки возвращаются в формате [Problem Details (RFC 9457)](https://datatracker.ietf.org/doc/html/rfc9457) с `Content-Type: application/problem+json`.

### 400 Bad Request

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Ошибка валидации",
  "status": 400,
  "detail": "Ошибка валидации входных данных",
  "instance": "/events",
  "errors": {
    "Title": ["Title обязателен"],
    "StartAt": ["StartAt обязателен"],
    "EndAt": ["EndAt обязателен"],
    "TotalSeats": ["TotalSeats обязателен"]
  },
  "traceId": "00-..."
}
```

### 404 Not Found

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Ресурс не найден",
  "status": 404,
  "detail": "Event с id 'fc65fd3a-b6a5-4272-965a-1323b2ef0cf4' не найден.",
  "instance": "/events/fc65fd3a-b6a5-4272-965a-1323b2ef0cf4",
  "traceId": "00-..."
}
```
### 409 Conflict

Возвращается при попытке забронировать мероприятие без свободных мест
(`NoAvailableSeatsException`).

```json
{
  "title": "No available seats for this event",
  "status": 409,
  "detail": "No available seats for this event",
  "instance": "/events/fc65fd3a-b6a5-4272-965a-1323b2ef0cf4/book"
}
```

### 500 Internal Server Error

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1",
  "title": "Внутренняя ошибка сервера",
  "status": 500,
  "detail": "Произошла непредвиденная ошибка. Пожалуйста, обратитесь в поддержку",
  "instance": "/events",
  "traceId": "00-..."
}
```

## Хранилище

Мероприятия и бронирования хранятся в PostgreSQL в таблицах `events` и `bookings`.

Для доступа к данным используются паттерны Repository и Unit of Work.

Интерфейсы портов определены в слое Application:

- `IEventRepository` — работа с мероприятиями;
- `IBookingRepository` — работа с бронированиями;
- `IUnitOfWork` — сохранение изменений.

Реализации портов находятся в слое Infrastructure:

- `EventRepository`;
- `BookingRepository`;
- `AppDbContext`, реализующий интерфейс `IUnitOfWork`.

Сервисы Application работают исключительно с абстракциями
и не зависят напрямую от Entity Framework Core и PostgreSQL.

Инфраструктурные реализации подключаются через DI
с помощью `AddInfrastructureServices()`.

Схема базы данных управляется миграциями EF Core,
которые автоматически применяются при запуске приложения.

## Тесты

В проекте реализованы модульные и интеграционные тесты.
Оба тестовых проекта используют xUnit v3 и FluentAssertions.

Для запуска тестов используется Microsoft Testing Platform (MTP),
заданный в корневом `global.json`.

### Модульные тесты

Проект: `EventsApi.UnitTests`.

Модульные тесты сгруппированы по тестируемым слоям:
Domain, Application и Presentation.

Для изоляции тестируемых компонентов используется NSubstitute.
Зависимости сервисов и фонового обработчика подменяются тестовыми реализациями.

Для запуска модульных тестов PostgreSQL и Docker не требуются.

Тесты покрывают:

- создание, чтение, обновление и удаление мероприятий;
- валидацию входных DTO;
- обработку ошибок бизнес-логики;
- обработку критериев фильтрации, сортировки и пагинации;
- парсер `sort`-параметров (граничные случаи);
- создание и получение бронирований;
- сущность `Booking` и переходы между статусами;
- сущность `Event` и управление количеством свободных мест;
- соблюдение лимита мест при конкурентном бронировании;
- фоновое подтверждение броней и возврат места при отклонении.

### Интеграционные тесты

Проект: `EventsApi.IntegrationTests`.

Интеграционные тесты проверяют работу репозиториев с реальной базой данных PostgreSQL.

PostgreSQL запускается автоматически в Docker-контейнере с помощью Testcontainers.

Для тестов используется общий контейнер PostgreSQL.
При его инициализации применяются миграции EF Core.
Перед каждым тестом данные в таблицах очищаются, что обеспечивает изоляцию тестовых сценариев.

После завершения тестирования контейнер удаляется.

Тесты покрывают:

- добавление, получение и удаление мероприятий;
- фильтрацию по названию и датам;
- комбинации фильтров;
- сортировку по одному и нескольким полям;
- пагинацию и подсчёт общего количества записей;
- отслеживание изменений сущностей (Change Tracking);
- каскадное удаление связанных бронирований;
- добавление и получение бронирований;
- загрузку бронирования вместе со связанным мероприятием;
- получение идентификаторов броней со статусом `Pending`;
- сохранение изменений сущностей в базе данных.

### Запуск тестов

Запуск всех тестов из корня репозитория:

```bash
dotnet test
```

Запуск только модульных тестов:

```bash
dotnet test --project EventsApi.UnitTests
```

Запуск только интеграционных тестов:

```bash
dotnet test --project EventsApi.IntegrationTests
```

Для запуска всех тестов или только интеграционных тестов необходимо предварительно запустить Docker.

Отдельно устанавливать и настраивать PostgreSQL для интеграционных тестов не требуется.

## Архитектура и структура проекта

Решение разделено на четыре проекта в соответствии с принципами Clean Architecture.

### EventsApi.Domain

Слой предметной области, содержащий доменные сущности и бизнес-правила.

- `Entities/` — доменные сущности `Event` и `Booking`, перечисления.
- `Exceptions/` — доменные исключения.

Не зависит от других проектов решения и внешних фреймворков.

### EventsApi.Application

Слой бизнес-логики и сценариев использования приложения.

- `Services/` — интерфейсы и реализации бизнес-сервисов.
- `BackgroundServices/` — фоновые сервисы.
- `Data/` — интерфейс Unit of Work.
- `Data/Repositories/` — интерфейсы репозиториев (порты).
- `Dtos/` — объекты передачи данных.
- `Filtering/` — критерии фильтрации и поля сортировки.
- `Common/` — пагинация и сортировка.
- `Mappers/` — маппинг DTO и доменных сущностей.
- `Validation/` — валидация DTO.
- `DependencyInjection.cs` — регистрация зависимостей слоя.

Зависит только от Domain.

### EventsApi.Infrastructure

Слой реализации инфраструктурных портов.

- `Data/AppDbContext.cs` — контекст EF Core и реализация Unit of Work.
- `Data/Repositories/` — реализации репозиториев.
- `Data/Configurations/` — конфигурации сущностей через Fluent API.
- `Data/Migrations/` — миграции EF Core.
- `Extensions/` — вспомогательные методы работы с запросами и миграциями.
- `DependencyInjection.cs` — регистрация зависимостей слоя.

Зависит от Application и использует сущности Domain.

### EventsApi.Presentation

Веб-проект ASP.NET Core и точка входа приложения.

- `Controllers/` — REST-эндпоинты.
- `Common/Sorting/` — парсинг параметров сортировки.
- `ExceptionHandlers/` — глобальный обработчик исключений.
- `Extensions/` — настройка Swagger UI.
- `Program.cs` — конфигурация приложения и Composition Root.

Зависит от Application и Infrastructure.
Не содержит бизнес-логики.

### Тестовые проекты

- `EventsApi.UnitTests` — модульные тесты.
- `EventsApi.IntegrationTests` — интеграционные тесты.

### Направление зависимостей

```mermaid
graph TD
    Presentation --> Application
    Presentation --> Infrastructure
    Infrastructure --> Application
    Application --> Domain
```

Стрелки показывают направление прямых зависимостей между проектами.

Application определяет интерфейсы портов,
реализации которых находятся в Infrastructure.
Таким образом, бизнес-логика не зависит от конкретных
технологий хранения данных.

Composition Root находится в `Program.cs` проекта Presentation.
Регистрация зависимостей выполняется через `AddApplicationServices()`
и `AddInfrastructureServices()`.
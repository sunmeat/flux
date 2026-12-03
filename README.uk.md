# Sunmeat.Flux

**Високопродуктивний Mediator, CQRS та Event Bus для .NET.**<br>
**Modern messaging. Zero friction.**

Sunmeat.Flux — бібліотека обміну повідомленнями для .NET під ліцензією MIT від Oleksandr Zahoruiko та sunmeat.dev. Ядро проєкту розробляється без обов'язкового контейнера впровадження залежностей, телеметрії, платних функцій чи залежностей часу виконання.

## Стан проєкту

Ядро mediator та CQRS реалізовано з типізованими обробниками запитів, незмінними знімками реєстру, скасуванням і локальною публікацією подій. Необов'язкова інтеграція з DI, віддалені або довговічні транспорти подій і production-бенчмарки ще не реалізовані.

Проєкт оголошує цільові платформи `net8.0`, `net9.0`, `net10.0` і `net11.0`. Стабільні SDK для всіх чотирьох цільових версій доступні; підтримка .NET 8 і .NET 9 завершилася 10 листопада 2026 року. Статус перевірки та джерела наведені в [документі архітектури](docs/uk/architecture.md).

## Структура репозиторію

- `src/` — проєкти бібліотеки.
- `tests/` — автоматизовані тести.
- `examples/` — приклади використання.
- `benchmarks/` — тести продуктивності.
- `docs/` — документація англійською.
- `docs/uk/` — документація українською.
- `scripts/` — допоміжні скрипти розробки та CI.

## Збірка та тести

Потрібен стабільний .NET SDK `11.0.100` або новіший SDK у каналі 11.0.

```sh
dotnet build Sunmeat.Flux.sln
dotnet test Sunmeat.Flux.sln
```

Публікація пакетів у NuGet не є частиною початкового налаштування проєкту.

## Короткий приклад

```csharp
using Sunmeat.Flux;

var flux = Flux.Create()
    .HandleSync<GetGreeting, string>(query => $"Hello, {query.Name}!")
    .HandleSync<ChangeName>(command => Console.WriteLine(command.Name))
    .Build();

var greeting = await flux.QueryAsync<string>(new GetGreeting("Flux"));
await flux.SendAsync(new ChangeName("Flux"));

public sealed record GetGreeting(string Name) : IQuery<string>;
public sealed record ChangeName(string Name) : ICommand;
```

Обробники можуть бути синхронними або повертати `ValueTask<TResult>`/`ValueTask`. Наявний обробник реєструється через `Register<TRequest, TResult>(handler)`, тип — через `Register<TRequest, TResult, THandler>()`, фабрика — через `Register<TRequest, TResult>(() => handler)`. Типи обробників і фабрики створюють обробник для кожного виклику; екземпляри повторно використовуються. Ядро не залежить від DI.

`IFlux` також реалізує `IEventBus`. Підписуйтеся через `Subscribe` або `SubscribeSync`; повернений `IDisposable` скасовує підписку. Маршрутизація використовує точний generic-тип події. За замовчуванням `PublishAsync` послідовно викликає обробники й зупиняється після першої помилки. Налаштуйте `SequentialContinueOnError` або `BoundedParallel` через `EventPublicationOptions`. Звіт публікації зберігає статус кожного обробника та винятки; `ThrowIfFailed()` передає зібрані помилки як `AggregateException`.

Відсутність підписників вважається успішною публікацією. Скасування відображається у звіті, а вже запущені паралельні обробники очікуються до завершення публікації. Публікація в пам'яті не гарантує збереження чи доставку exactly-once.

## Ліцензія

Sunmeat.Flux доступна за [ліцензією MIT](LICENSE).

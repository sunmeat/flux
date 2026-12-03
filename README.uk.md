# Sunmeat.Flux

**Високопродуктивний Mediator, CQRS та Event Bus для .NET.**<br>
**Modern messaging. Zero friction.**

Sunmeat.Flux — бібліотека обміну повідомленнями для .NET під ліцензією MIT від Oleksandr Zahoruiko та sunmeat.dev. Ядро проєкту не потребує обов'язкового DI-контейнера, telemetry SDK/exporter, платних функцій чи залежностей часу виконання.

## Стан проєкту

Ядро mediator, CQRS, конвеєр запитів і локальний Event Bus реалізовані з типізованими обробниками, кешованими middleware-делегатами, незмінними реєстрами/контекстами, скасуванням і обмеженою паралельною публікацією. Інтеграція з Microsoft DI доступна окремим пакетом `Sunmeat.Flux.DependencyInjection`. Віддалені або довговічні транспорти подій і production-бенчмарки ще не реалізовані.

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

## Діагностика та Architecture Map

Ядро надає opt-in інструменти `ActivitySource` і `Meter` з іменем `Sunmeat.Flux`. Activities: `flux.request`, `flux.stream`, `flux.event.publish`. Metrics: `flux.requests`, `flux.request.duration` (мілісекунди), `flux.request.errors`, `flux.request.cancellations`, `flux.event.publications` і `flux.event.subscriber.errors`. Flux не встановлює listener, exporter, collector або мережевий sender; застосунок сам підключає власну інфраструктуру діагностики. Теги містять лише вид повідомлення й режим диспетчеризації, ніколи не містять payload, ідентифікатори, повідомлення винятків чи персональні дані.

Установіть `Sunmeat.Flux.Diagnostics`, щоб експортувати знімок фактичного реєстру:

```csharp
using Sunmeat.Flux.Diagnostics;

var architecture = flux.Describe(); // Не викликає обробники.
var mermaid = architecture.ToMermaid();
var json = architecture.ToJson();
var markdown = architecture.ToMarkdown();
```

Architecture Map включає зареєстровані вузли повідомлень, обробників, підписників і pipeline behaviors, режими диспетчеризації, порядок і відомі lifetimes. Застосовність глобальної поведінки позначена як виведений статичний зв'язок; решта ребер відповідають фактичним реєстраціям. Експортуються лише структурні дані типів/реєстрацій, ніколи — екземпляри повідомлень чи payload. Mermaid і Markdown labels екрануються, а порядок результату детермінований. Приклад, що запускається: [Architecture Map](examples/ArchitectureMap/).

## Реєстрація обробників під час компіляції

Підключіть `Sunmeat.Flux.Generators` як analyzer, щоб згенерувати типобезпечні реєстрації для concrete handlers із public parameterless constructor:

```csharp
var flux = Flux.Create()
    .AddGeneratedHandlers()
    .Build();
```

Incremental generator підтримує handlers команд/запитів, подій і потоків, зокрема закриті generic message types та доступні вкладені handlers у nongeneric containers. Дублікати handlers запитів або потоків створюють compile-time діагностику. Відкриті generic handler definitions (включно з handlers у generic containers) і handlers без public parameterless constructor повідомляються та пропускаються. Згенерований код викликає типізований API реєстрації builder напряму; Roslyn потрібен лише під час збирання. Дивіться [приклад GeneratedDispatch](examples/GeneratedDispatch/).

## Діагностика під час компіляції

Підключіть `Sunmeat.Flux.Analyzers` як analyzer, щоб увімкнути `FLUX001`–`FLUX010`. Правила перевіряють доведені дублікати/відсутні реєстрації у явних закритих registry, непідтримувані форми handlers, конфліктні message contracts, передавання cancellation, повторну generated registration, проігноровані dispatch awaitables, доведені singleton/scoped конфлікти та пряму рекурсію з тим самим типом повідомлення. Безпечні code fixes передають `cancellationToken` і додають `await` у async methods.

Analyzer навмисно консервативний: відсутній handler перевіряється лише для явного ланцюжка `Flux.Create()...Build()` і конкретного dispatch у тому самому method; перевірка пропускається, якщо є generated registrations. Публікація event без підписників допустима. Перевірка DI lifetime потребує видимих у поточній compilation singleton-реєстрації та scoped-сервісу. Зовнішні реєстрації `IFlux` чи DI не вважаються повним registry. Roslyn і code-fix dependencies потрібні лише для build/IDE.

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

## Потокові запити

Реалізуйте `IStreamRequest<TItem>` і зареєструйте `IStreamRequestHandler<TRequest, TItem>` через `RegisterStream` або делегат через `HandleStream`. `ISender.StreamAsync` повертає lazy `IAsyncEnumerable<TItem>`: обробник не запускається, а результати не буферизуються до початку enumeration. Кожне повторне перерахування є новою диспетчеризацією й повторно викликає обробник. Токен із `StreamAsync` і токен enumeration (`GetAsyncEnumerator`/`WithCancellation`) передаються обробнику. Звільняйте enumerator (зокрема виходом із `await foreach` через `break`), щоб своєчасно звільнити ресурси.

Streaming middleware реалізує `IFluxStreamBehavior<TRequest, TItem>` і реєструється через `UseStream`; глобальні поведінки виконуються перед поведінками повідомлення у порядку реєстрації. Поведінка може трансформувати елементи, виконувати дії до/після enumeration або повернути альтернативний stream без виклику `next`. Пакет DI зберігає scope кожного перерахування до завершення, скасування, помилки або звільнення enumerator.

## Microsoft.Extensions.DependencyInjection

Установіть `Sunmeat.Flux.DependencyInjection`, щоб необов'язково підключити Microsoft DI; ядро залишається придатним до використання без нього.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux.DependencyInjection;

services.AddFlux(options => options
    .RegisterHandler<GetGreeting, string, GetGreetingHandler>(ServiceLifetime.Scoped)
    .RegisterBehavior<GetGreeting, string, TimingBehavior>(ServiceLifetime.Transient)
    .Scan(typeof(AnotherHandler).Assembly));

var sender = serviceProvider.GetRequiredService<ISender>();
var greeting = await sender.QueryAsync<string>(new GetGreeting("Flux"));
```

`AddFlux` реєструє singleton-диспетчер, який зберігає лише `IServiceScopeFactory`, а не root provider. Для кожної диспетчеризації запиту створюється async DI scope, спільний для поведінок і обробника; кожен виклик підписника події отримує окремий scope. Потокові запити зберігають async scope до завершення enumeration або звільнення enumerator. Тому scoped-сервіси обмежені однією диспетчеризацією запиту, потоковим перерахуванням чи обробником події, включно з конкурентними й вкладеними викликами. Transient і singleton дотримуються правил володіння та звільнення Microsoft DI. `RegisterHandler`, `RegisterStreamHandler`, `RegisterCommandHandler`, `RegisterEventHandler`, `RegisterBehavior` і `RegisterStreamBehavior` підтримують фабрики з provider: scoped/transient-фабрики отримують provider scope виклику, singleton-фабрики дотримуються root lifetime контейнера. Поведінки виконуються в порядку реєстрації. Сканування вимкнене за замовчуванням; для знайдених типів стандартний lifetime — scoped. Публікація подій за замовчуванням послідовна fail-fast; bounded parallel створює окремий scope для кожного виклику підписника.

## Application pipeline

Реалізуйте `IFluxBehavior<TMessage, TResult>` і зареєструйте його через `Use<TMessage, TResult, TBehavior>()` для конкретної пари повідомлення/результату або `Use<TBehavior>()` як глобальну типізовану поведінку. Відкриті generic-поведінки реєструються через `UseOpenGeneric(typeof(Behavior<,>))`. Порядок детермінований: спочатку глобальні, потім поведінки конкретного повідомлення; перша зареєстрована поведінка є зовнішньою. Поведінка може виконатися до/після `next` або завершити конвеєр раніше. Спільні глобальні екземпляри поведінок мають бути потокобезпечними.

`UseValidator<TMessage, TResult>()` додає необов'язкову точку розширення для валідації. Налаштуйте `WithMaxDispatchDepth` і `WithTimeout` для захисту вкладеної диспетчеризації та cooperative cancellation. Вкладені виклики автоматично успадковують кореляцію/причинність immutable `FluxContext` і скасування батьківського виклику; для явного створення дочірнього контексту передайте `context.CreateChild()`.

Повторні спроби вимкнені за замовчуванням. `WithRetry` потребує явного предиката й обмеженої кількості спроб; кожна спроба повторно запускає весь конвеєр поведінок, а скасування ніколи не повторюється. Увімкнення повторів може виконати команду кілька разів, тому використовуйте їх лише для безпечних до повторення операцій. Конвеєри компонуються один раз під час `Build()` і кешуються.

`IFlux` також реалізує `IEventBus`. Підписуйтеся через `Subscribe` або `SubscribeSync`; повернений `IDisposable` скасовує підписку. Маршрутизація використовує точний generic-тип події. За замовчуванням `PublishAsync` послідовно викликає обробники й зупиняється після першої помилки. Налаштуйте `SequentialContinueOnError` або `BoundedParallel` через `EventPublicationOptions`. Звіт публікації зберігає статус кожного обробника та винятки; `ThrowIfFailed()` передає зібрані помилки як `AggregateException`.

Відсутність підписників вважається успішною публікацією. Скасування відображається у звіті, а вже запущені паралельні обробники очікуються до завершення публікації. Публікація в пам'яті не гарантує збереження чи доставку exactly-once.

## Ліцензія

Sunmeat.Flux доступна за [ліцензією MIT](LICENSE).

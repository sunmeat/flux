![Логотип Sunmeat.Flux](https://raw.githubusercontent.com/sunmeat/flux/main/docs/flux.png)

# Sunmeat.Flux

**Сучасний обмін повідомленнями. Без зайвої складності.**

Надсилайте типізовані команди та запити, отримуйте потокові результати й публікуйте локальні події через єдиний API для .NET.

[![NuGet](https://img.shields.io/nuget/v/Sunmeat.Flux?label=NuGet)](https://www.nuget.org/packages/Sunmeat.Flux/)
[![CI](https://github.com/sunmeat/flux/actions/workflows/ci.yml/badge.svg)](https://github.com/sunmeat/flux/actions/workflows/ci.yml)
[![MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/sunmeat/flux/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%209%20%7C%2010%20%7C%2011-512BD4?logo=dotnet)](https://github.com/sunmeat/flux/blob/main/docs/compatibility.md)
[![Support development](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[English](https://github.com/sunmeat/flux/blob/main/README.md)

## Встановлення

Встановіть єдиний пакет **1.0.0** з NuGet. Він містить усі компоненти Flux.

```shell
dotnet add package Sunmeat.Flux --version 1.0.0
```

Альтернативно зберіть та встановіть пакет із локального джерела.

```shell
dotnet pack Sunmeat.Flux.sln -c Release -o artifacts/unified
dotnet nuget add source /absolute/path/to/flux/artifacts/unified --name FluxLocal
dotnet add package Sunmeat.Flux --version 1.0.0
```

Бібліотеки орієнтовані на .NET **8, 9, 10 та 11**. Для збирання репозиторію потрібен [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). [Сумісність](https://github.com/sunmeat/flux/blob/main/docs/uk/compatibility.md) · [Пакування й локальне встановлення](https://github.com/sunmeat/flux/blob/main/docs/uk/publishing.md)

## Швидкий старт

```csharp
using Sunmeat.Flux;

var flux = Flux.Create()
    .HandleSync<CreateOrder>(command => Console.WriteLine($"Created order {command.Id}"))
    .HandleSync<GetTotal, decimal>(query => query.Id == 42 ? 19.95m : 0m)
    .SubscribeSync<OrderCreated>(message => Console.WriteLine($"Published order {message.Id}"))
    .Build();

await flux.SendAsync(new CreateOrder(42));
Console.WriteLine(await flux.QueryAsync(new GetTotal(42)));
(await flux.PublishAsync(new OrderCreated(42))).ThrowIfFailed();

public sealed record CreateOrder(int Id) : ICommand;
public sealed record GetTotal(int Id) : IQuery<decimal>;
public sealed record OrderCreated(int Id) : IEvent;
```

[Робочий приклад](https://github.com/sunmeat/flux/tree/main/examples/QuickStart)

## Обробники, конвеєри та потоки

Зареєструйте делегат, екземпляр, тип або фабрику обробника. Кожен запит має один обробник. Глобальні етапи конвеєра обгортають типізовані в порядку реєстрації. Етап може перевірити запит, повернути результат достроково чи передати токен скасування далі. Вкладені виклики успадковують кореляцію та скасування. Тайм-аут потребує, щоб код реагував на скасування. Повторні спроби вимагають явної умови і можуть повторити побічні ефекти.

Потік починає роботу під час перебирання. Кожне перебирання запускає окремий виклик. Вихід із `await foreach` через `break` звільняє ресурси потоку. [Диспетчеризація, конвеєр і ресурси](https://github.com/sunmeat/flux/blob/main/docs/uk/architecture.md)

## Публікація подій

Події спрямовуються за точним типом. За замовчуванням обробники працюють послідовно, а перша помилка зупиняє публікацію. Можна увімкнути продовження після помилки або паралельне виконання з обмеженням. Звіт зберігає результати, помилки й пропуски по кожному підписнику. Викличте `ThrowIfFailed()`, щоб передати помилку далі. Динамічну підписку видаляють через `Dispose()`. Кожна публікація бере знімок підписників. Після перезапуску процесу підписки та незавершена робота втрачаються. [Публікація подій](https://github.com/sunmeat/flux/blob/main/docs/uk/architecture.md)

## Інтеграція з .NET та інструменти

| Компонент пакета | Можливості |
| --- | --- |
| `Sunmeat.Flux` | Типізовані виклики, конвеєри, потоки й локальні події |
| `Sunmeat.Flux.DependencyInjection` | Реєстрація в Microsoft DI та області на час виклику |
| `Sunmeat.Flux.Generators` | Інкрементальна типізована реєстрація через `AddGeneratedHandlers()` |
| `Sunmeat.Flux.Analyzers` | Діагностики Roslyn FLUX001–FLUX010 та два виправлення |
| `Sunmeat.Flux.Diagnostics` | Експорт реєстру в Mermaid, JSON і Markdown |
| `Sunmeat.Flux.Testing` | Обмежений запис викликів, заглушки та перевірки без фреймворку моків |

Адаптер DI створює окрему область для кожного виклику, перебирання потоку або запуску підписника. Щоб увімкнути згенеровану реєстрацію, додайте `<FluxGenerateHandlers>true</FluxGenerateHandlers>` у `PropertyGroup` проєкту. Генератор використовує типізований конструктор і диспетчер ядра. Аналізатор перевіряє зв’язки, які можна довести в межах компіляції. [API замовлень](https://github.com/sunmeat/flux/tree/main/examples/OrdersApi) · [Згенерована реєстрація](https://github.com/sunmeat/flux/tree/main/examples/GeneratedDispatch) · [Тестування](https://github.com/sunmeat/flux/blob/main/docs/uk/testing.md)

## Карта архітектури й спостережуваність

`flux.Describe()` експортує фактичні реєстрації та показує виведені зв’язки глобальних етапів. Експорт читає реєстр без запуску обробників. Ядро надає інструменти `ActivitySource` і `Meter` з назвою `Sunmeat.Flux`. Діагностичні дані залишаються локальними, доки застосунок не підключить власний експортер. [Робочий приклад карти](https://github.com/sunmeat/flux/tree/main/examples/ArchitectureMap) · [Архітектура](https://github.com/sunmeat/flux/blob/main/docs/uk/architecture.md)

## Швидкодія й обмеження

BenchmarkDotNet порівнює звичайні виклики з прямим запуском обробника, MediatR і Mediator з генератором. Розсилку подій вимірюють окремо. Для порівняння використовуйте описані навантаження та середовище. Надійна доставка, брокери та транзакційний outbox залишаються в планах. [Бенчмарки](https://github.com/sunmeat/flux/blob/main/benchmarks/README.md) · [Сумісність](https://github.com/sunmeat/flux/blob/main/docs/uk/compatibility.md) · [Дорожня карта](https://github.com/sunmeat/flux/blob/main/docs/uk/roadmap.md)

## Архітектура й внески

**Мінімум коду. Максимум ясності.** Ядро використовує незмінний реєстр і працює незалежно від зовнішніх бібліотек і сервісів. [Архітектура](https://github.com/sunmeat/flux/blob/main/docs/uk/architecture.md) · [Участь у розробці](https://github.com/sunmeat/flux/blob/main/CONTRIBUTING.md) · [Ліцензія MIT](https://github.com/sunmeat/flux/blob/main/LICENSE)

---

## Екосистема Sunmeat

Незалежні бібліотеки .NET зі спільною філософією: простий API, модульність і відкритий код.

| Бібліотека | Призначення | NuGet / Статус |
| --- | --- | --- |
| [Sunmeat.Prism](https://github.com/sunmeat/prism) | Серіалізація та перетворення форматів | [NuGet](https://www.nuget.org/packages/Sunmeat.Prism) |
| [Sunmeat.Pulse](https://github.com/sunmeat/pulse) | Структуроване логування | [NuGet](https://www.nuget.org/packages/Sunmeat.Pulse) |
| [Sunmeat.Nexus](https://github.com/sunmeat/nexus) | HTTP-запити та взаємодія з API | [NuGet](https://www.nuget.org/packages/Sunmeat.Nexus) |
| [Sunmeat.Lens](https://github.com/sunmeat/lens) | Аналіз коду та візуалізація архітектури | [NuGet](https://www.nuget.org/packages/Sunmeat.Lens) · [Roslyn](https://www.nuget.org/packages/Sunmeat.Lens.Roslyn) · [Raster](https://www.nuget.org/packages/Sunmeat.Lens.Raster) |
| [Sunmeat.Guard](https://github.com/sunmeat/guard) | Валідація та перевірка аргументів | [NuGet](https://www.nuget.org/packages/Sunmeat.Guard) |
| [Sunmeat.Diff](https://github.com/sunmeat/diff) | Порівняння даних і патчі | [NuGet](https://www.nuget.org/packages/Sunmeat.Diff) |
| [Sunmeat.Morph](https://github.com/sunmeat/morph) | Зіставлення та перетворення об’єктів | [NuGet](https://www.nuget.org/packages/Sunmeat.Morph) |
| [Sunmeat.Forge](https://github.com/sunmeat/forge) | Синтетичні та тестові дані | [NuGet](https://www.nuget.org/packages/Sunmeat.Forge) |
| [Sunmeat.Signal](https://github.com/sunmeat/signal) | Багатоканальні сповіщення | [NuGet](https://www.nuget.org/packages/Sunmeat.Signal) · [Extensions.DependencyInjection](https://www.nuget.org/packages/Sunmeat.Signal.Extensions.DependencyInjection) |
| [Sunmeat.Vault](https://github.com/sunmeat/vault) | Криптографія та зберігання секретів | [NuGet](https://www.nuget.org/packages/Sunmeat.Vault) |
| [Sunmeat.Portal](https://github.com/sunmeat/portal) | Файлові системи, сховища та резервні копії | [NuGet](https://www.nuget.org/packages/Sunmeat.Portal/) |
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Створення та обробка документів | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Scribe/1.0.0) |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) **(цей проєкт)** | Внутрішньопроцесний Mediator, CQRS та Event Bus | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Flux/) |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Єдиний API для хмарних і локальних ШІ-моделей, маршрутизація та контроль витрат | [NuGet 1.0.0](https://www.nuget.org/packages/Sunmeat.Synapse/) |

[Усі опубліковані пакети](https://www.nuget.org/profiles/sunmeat) · [Сайт екосистеми](https://sunmeat.dev/dotnet)

---

## ❤️ Підтримайте проєкт

Sunmeat.Flux — безкоштовне програмне забезпечення з відкритим вихідним кодом, яке створює та підтримує незалежний розробник.

Якщо Flux заощаджує ваш час, спрощує обмін повідомленнями або стає корисною частиною ваших проєктів, ви можете підтримати його подальший розвиток.

Ваша підтримка допомагає фінансувати таку роботу.

- Швидшу диспетчеризацію, генератори й діагностику під час компіляції.
- Нові можливості обміну повідомленнями й інтеграції з .NET.
- Продуктивність, безпеку й автоматизоване тестування.
- Карти архітектури, документацію, приклади й навчальні матеріали.
- Довгострокову підтримку, сумісність платформ та інфраструктуру тестування.
- Інструменти й підписки для розробки з допомогою ШІ, зокрема ChatGPT.
- Нові відкриті .NET-бібліотеки й інструменти для розробників.

Кожен внесок, незалежно від його розміру, має значення.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Зірка на GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/flux)
[![Сайт розробника](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

Фінансова підтримка добровільна. Flux залишається безкоштовним і відкритим. Ви також можете підтримати проєкт, поставивши зірочку на GitHub, повідомивши про помилки, долучившись до розробки або розповівши про Flux іншим розробникам.


---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)

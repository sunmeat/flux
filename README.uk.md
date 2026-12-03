# Sunmeat.Flux

**Сучасний обмін повідомленнями. Без зайвої складності.**

Запланований високопродуктивний внутрішньопроцесний Mediator, CQRS та Event Bus для .NET з простим типобезпечним API.

[![Статус](https://img.shields.io/badge/status-in%20development-lightgrey)](https://github.com/sunmeat/flux)
[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)

[English](https://github.com/sunmeat/flux/blob/main/README.md)

## Статус проєкту

Проєкт перебуває на етапі розробки. Перший запланований стабільний реліз — **1.0.0**, з ліцензією MIT. Пакет ще не опубліковано на NuGet. Публічний API, підтримувані платформи й можливості буде задокументовано після реалізації та перевірки.

## Заплановані можливості

- Типізовані команди, запити та події з обробниками на основі класів або делегатів.
- Внутрішньопроцесний publish/subscribe, pipeline behaviors, скасування та необов’язкова інтеграція DI.
- Генерація диспетчеризації коду, діагностика під час компіляції, візуалізація архітектури та відтворювані бенчмарки.
- Розподілений обмін повідомленнями, зовнішні брокери та transactional outbox заплановано на наступні етапи.

Це цілі розробки, а не перелік уже реалізованих функцій.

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
| [Sunmeat.Scribe](https://github.com/sunmeat/scribe) | Створення та обробка документів | У розробці |
| [Sunmeat.Flux](https://github.com/sunmeat/flux) **(цей проєкт)** | Внутрішньопроцесний Mediator, CQRS та Event Bus | У розробці |
| [Sunmeat.Synapse](https://github.com/sunmeat/synapse) | Єдиний API для ШІ та маршрутизація моделей | У розробці |

[Усі опубліковані пакети](https://www.nuget.org/profiles/sunmeat) · [Сайт екосистеми](https://sunmeat.dev/)

---

## ❤️ Підтримайте проєкт

Добровільна підтримка допомагає фінансувати розробку, тестування, документацію та нові відкриті бібліотеки .NET.

[![Підтримати розробку](https://img.shields.io/badge/Support_development-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://sunmeat.dev/support)
[![Patreon](https://img.shields.io/badge/Patreon-000000?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/sunmeat)
[![Monobank](https://img.shields.io/badge/Monobank-181717?style=for-the-badge&logoColor=white)](https://send.monobank.ua/2YRyvEGWAn)
[![Зірка на GitHub](https://img.shields.io/badge/Star_on_GitHub-181717?style=for-the-badge&logo=github&logoColor=white)](https://github.com/sunmeat/flux)
[![Сайт розробника](https://img.shields.io/badge/sunmeat.dev-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://sunmeat.dev/)

---

**Створено з допитливістю. Відкрито для спільноти.**

Copyright © 2026 Oleksandr Zahoruiko · [sunmeat.dev](https://sunmeat.dev/)

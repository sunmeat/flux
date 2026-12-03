# Examples · Приклади

| Project | What it shows · Що демонструє |
| --- | --- |
| [QuickStart](QuickStart/) | A command, query and event · Команда, запит і подія |
| [OrdersApi](OrdersApi/) | ASP.NET Core endpoints, scoped handlers and request cancellation · HTTP, області DI й скасування |
| [GeneratedDispatch](GeneratedDispatch/) | Typed generated registrations and native smoke checks · Генератор і Native AOT |
| [ArchitectureMap](ArchitectureMap/) | Structural topology export · Експорт карти архітектури |
| [Recorder tests](../tests/Sunmeat.Flux.Tests/RecorderTests.cs) | Stubs, recording and assertions · Заглушки, запис і перевірки |

```shell
dotnet run --project examples/QuickStart
dotnet run --project examples/GeneratedDispatch
dotnet run --project examples/ArchitectureMap
dotnet run --project examples/OrdersApi --urls http://localhost:5081
```

The API stores synthetic orders in memory. POST `/orders/42` with JSON `{"total":19.95}`, then GET the same path. The sample publishes after saving the change. An exception in a subscriber does not roll back the saved order. / API зберігає синтетичні замовлення в пам’яті. POST створює замовлення, а GET його повертає. Подія публікується після збереження. Помилка підписника не скасовує збережену зміну.

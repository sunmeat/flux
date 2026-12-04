# Пакування й локальне встановлення

Використайте SDK із [global.json](../../global.json). Версія пакета залишається 1.0.0, доки супровідник не дозволить зміну.

```shell
dotnet pack Sunmeat.Flux.sln -c Release -o artifacts/unified
bash scripts/check-package.sh artifacts/unified
```

Результат збірки — `Sunmeat.Flux.1.0.0.nupkg`. Він містить бібліотеки виконання, аналізатор, виправлення, генератор і вбудовані портативні символи. Скрипт установлює пакет у чисті проєкти з ізольованим кешем і прив’язкою до джерел.

Щоб установити пакет у застосунок, замініть шлях у прикладі на каталог зі своїми пакетами.

```shell
dotnet nuget add source /absolute/path/to/flux/artifacts/unified --name FluxLocal
dotnet add package Sunmeat.Flux --version 1.0.0
```

Залиште NuGet.org налаштованим для відновлення Microsoft DI. Для `AddGeneratedHandlers()` додайте `<FluxGenerateHandlers>true</FluxGenerateHandlers>` у `PropertyGroup` проєкту.

Публікація вимагає явного дозволу супровідника й доступу до ідентифікатора пакета NuGet. Після дозволу завантажте перевірений `.nupkg` через погоджений механізм. Перед завантаженням перевірте джерело та версії. CI збирає й перевіряє пакети локально.

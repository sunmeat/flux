# Verification scripts · Скрипти перевірки

- `check-readme.sh` / `check-readme.ps1` check both languages, link targets within this repository, example parity and funding.
- `check-package.sh artifacts/unified` / `check-package.ps1 artifacts/unified` validate the unified package, Source Link and clean local-feed consumers. The default consumer TFM is net10.0. Override it with `--framework net8.0`, `net9.0` or `net11.0`.

The shared verifier requires Python 3.10+ and the repository's .NET SDK. The chosen .NET runtime must be available for package consumers. NuGet.org is used only for third-party dependencies during package verification.

Обидві оболонки використовують спільну перевірку. Для перевірки пакетів установіть SDK і потрібний runtime. Пакети Flux беруться з локального джерела, а NuGet.org використовується для зовнішніх залежностей.

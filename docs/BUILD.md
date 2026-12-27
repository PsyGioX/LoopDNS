<!-- © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS -->
# Сборка и релизы

## Устройство проекта
| Папка | Что внутри |
|---|---|
| `app/` | Интерфейс и логика (C#, WinUI 3, .NET 10) |
| `core/` | Замеры пинга, DNS и DoH (Rust DLL) |
| `launcher/` | Маленький `LoopDNS.exe` в корне программы |
| `app/lang/` | Переводы, по файлу на язык ([инструкция](DEVELOPERS.md)) |
| `data/` | Список серверов `providers.csv` |
| `tools/` | `make_icon.py` рисует значок, `check_lang.py` проверяет переводы |
| `docs/` | Документация |

Основные файлы в `app/`: `MainWindow.xaml(.cs)` — окно, `Probe.cs` — расчёты и оценка, `Network.cs` — изменение DNS, `Provider.cs` — определение провайдера, `Server.cs` — строка таблицы, `Storage.cs` — избранное и свои серверы, `Loc.cs` — переводы, `WrapPanel.cs` — перенос элементов.

## Сборка на своём компьютере
Нужны Windows x64, .NET SDK 10, Rust и Visual Studio Build Tools с компонентом «Разработка классических приложений на C++» (линковщик нужен Rust и запускающему файлу).

Из корня репозитория в PowerShell:

    cargo build --release --manifest-path core/Cargo.toml
    dotnet publish app/LoopDNS.csproj -c Release -p:Platform=x64 -o out/app
    dotnet publish launcher/Launcher.csproj -c Release -o launcher-out
    Copy-Item launcher-out/LoopDNS.exe out/

Запустите `out\LoopDNS.exe`. Большого каталога серверов при локальной сборке нет: GitHub Actions скачивает его из public-dns.info в `data/catalog.csv`.

## Добавить сервер в список
Строка в `data/providers.csv`:

    name,country,ip,doh,tags,ip2,ip6,ip62

`country` — двухбуквенный код или `Global`. Пустые поля допускаются, запятые внутри значений — нет. `ip6` и `ip62` — основной и запасной IPv6. Метки через пробел: `gaming`, `privacy`, `adblock`, `family`, `security`.

## Выпуск версии
1. Поменяйте номер в `app/LoopDNS.csproj`, `app/app.manifest`, `core/Cargo.toml` и `launcher/Launcher.csproj`.
2. Добавьте в `CHANGELOG.md` раздел `## 1.3.0 — дата`: он станет описанием релиза.
3. Отправьте изменения и дождитесь успешной сборки в Actions.
4. Поставьте тег:

       git tag v1.3.0
       git push origin v1.3.0

Релиз остановится, если тег не совпадает с версией в `app/LoopDNS.csproj` или в `CHANGELOG.md` нет нужного раздела.

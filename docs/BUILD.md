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

Основные файлы в `app/`:

| Файл | Что делает |
|---|---|
| `MainWindow.xaml(.cs)` | Главное окно и ход проверки |
| `Probe.cs`, `CheckOptions.cs` | Расчёты, оценка, настройки проверки |
| `Standards.cs`, `Censor.cs`, `Diagnose.cs` | Стандарты, блокировки, диагностика |
| `InfoWindow.cs`, `CensorWindow.cs` | Окна сведений и блокировок |
| `Network.cs`, `Provider.cs` | Изменение DNS и запуск PowerShell, определение провайдера |
| `Catalog.cs` | Обновление каталога |
| `TuneWindow.cs`, `Tuner.cs`, `LoadTest.cs` | Оптимизация трафика и тест задержки |
| `SystemWindow.cs`, `SystemTuner.cs` | Службы и питание |
| `Server.cs`, `Storage.cs`, `Loc.cs`, `WrapPanel.cs` | Строка таблицы, файлы пользователя, переводы, перенос элементов |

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

## Добавить службу в «Оптимизацию системы»
1. Убедитесь по [документации Microsoft](https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services), что службу можно отключать. Защиту, обновления, сеть и звук не добавляйте.
2. Добавьте строку в `SystemTuner.Services`: имя службы, ключ перевода и наборы (1 — игры, 2 — работа, 4 — минимум; значения складываются).
3. Добавьте `Svc.Ключ` и `Svc.Ключ.Hint` во все языки; в подсказке напишите, что перестанет работать.
4. Обновите таблицу в [руководстве](USER_GUIDE.md).

## Выпуск версии
1. Поменяйте номер в `app/LoopDNS.csproj`, `app/app.manifest`, `core/Cargo.toml` и `launcher/Launcher.csproj`.
2. Добавьте в `CHANGELOG.md` раздел `## 1.11.0 — дата`: он станет описанием релиза.
3. Отправьте изменения и дождитесь успешной сборки в Actions.
4. Поставьте тег:

       git tag v1.11.0
       git push origin v1.11.0

Релиз остановится, если тег не совпадает с версией в `app/LoopDNS.csproj` или в `CHANGELOG.md` нет нужного раздела.

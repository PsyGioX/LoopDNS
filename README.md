<!--
  LoopDNS — README
  Copyright © PsyGioX
  https://github.com/PsyGioX/LoopDNS
-->

<div align="center">

<img src="https://raw.githubusercontent.com/PsyGioX/LoopDNS/main/app/app.ico" alt="LoopDNS icon" width="88" />

# LoopDNS

**Найдите DNS-сервер, который быстрее отвечает именно в вашей сети.**  
**Find the DNS server that responds fastest on your network.**

[Русский](#-русский) · [English](#-english)

[Скачать для Windows](https://github.com/PsyGioX/LoopDNS/releases) ·
[Сообщить о проблеме](https://github.com/PsyGioX/LoopDNS/issues) ·
[Исходный код](https://github.com/PsyGioX/LoopDNS)

</div>

---

# 🇷🇺 Русский

LoopDNS — небольшая программа для Windows, которая проверяет DNS-серверы, сравнивает скорость их ответов и помогает выбрать подходящий сервер для вашей сети.

Вместо того чтобы выбирать DNS наугад, вы можете запустить проверку, посмотреть реальные результаты и применить выбранный сервер в Windows. Если что-то пошло не так, можно вернуть прежние настройки. Если проблема связана не с DNS, а с DPI или блокировкой IP, посмотрите также наш отдельный проект [NetFreedom](https://github.com/PsyGioX/NetFreedom).

**DNS простыми словами:** это как телефонная книга интернета. Когда вы открываете сайт по имени, DNS помогает найти его сетевой адрес.

## Скриншоты

### Главное окно

Здесь можно выбрать режим проверки, цель, страну, найти сервер по имени или адресу, изменить сортировку и запустить тест. В таблице показаны результаты проверки, а сверху — выбранный или лучший сервер.

![Главное окно LoopDNS](assets/screenshots/main-window.png)

### Проверка блокировок

В отдельном окне можно проверить, как DNS отвечает для выбранного списка сайтов, и отдельно посмотреть, удаётся ли установить соединение с ними из вашей сети.

![Окно проверки блокировок](assets/screenshots/blocking-check.png)

### Информация о DNS-сервере

Карточка сервера показывает адреса, назначение, результаты замеров и поддержку сетевых стандартов.

![Информация о DNS-сервере](assets/screenshots/dns-server-info.png)

## Возможности

### Поиск подходящего DNS

- Проверка обычного DNS и DNS over HTTPS (DoH).
- Сравнение серверов по времени ответа, пингу, джиттеру и потерям DNS-запросов.
- Общая оценка сервера и сортировка по результатам.
- Фильтры по назначению и стране, поиск по названию или адресу.
- Сравнение с DNS, который используется сейчас, и DNS вашего провайдера.
- Быстрая проверка списка и отдельная точная проверка выбранного сервера.
- Полная проверка каталога, если нужно сравнить все доступные варианты.
- Обновление каталога серверов прямо из программы.
- Диагностика, если DNS перестают отвечать во время проверки.

### Разные задачи — разные проверки

В программе есть цели, которые помогают сузить список:

| Цель | Для чего нужна |
|---|---|
| Любая цель | Показать все серверы |
| Игры | Проверить DNS по игровым сервисам и лаунчерам |
| Приватность | Найти серверы, ориентированные на приватность |
| Без рекламы | Найти DNS с фильтрацией части рекламы и трекеров |
| Семья и дети | Найти DNS с семейной фильтрацией |
| Защита от угроз | Найти DNS с блокировкой опасных доменов |
| Избранное | Показать серверы, отмеченные звёздочкой |

Метки назначения помогают сориентироваться, но не являются гарантией. Перед использованием проверьте правила и политику выбранного DNS-провайдера.

### Показатели и подробности

- **Пинг** — время обмена пакетами с DNS-сервером.
- **Ответ** — время, за которое DNS отвечает на запрос о домене.
- **Джиттер** — насколько сильно меняется время между соседними замерами.
- **Потери** — доля DNS-запросов, на которые не пришёл ответ.
- **Оценка** — удобная общая категория для сравнения серверов.

В окне «Инфо» также доступны сведения о стране, источнике и назначении сервера, его адресах, результатах разных проверок и поддержке DNSSEC, EDNS0, IPv6 (AAAA), HTTPS (SVCB), TCP/53 и DoT/853.

### Проверка блокировок

LoopDNS позволяет проверить, блокирует ли сам DNS домены из встроенного списка. При этом программа отдельно показывает состояние соединения с сайтом из вашей сети.

Это важно: если DNS нормально возвращает адрес, но подключение к сайту не проходит, причина может быть не в DNS. Зелёный результат означает только то, что DNS не заблокировал проверенные домены из текущего списка, а не отсутствие любых возможных блокировок.

### Когда DNS недостаточно: NetFreedom

Не все ограничения в интернете связаны с DNS. Провайдер может блокировать доступ по IP-адресу, анализировать соединение с помощью DPI или применять другие способы фильтрации. В таких случаях смена DNS-сервера сама по себе может не помочь.

Для этой задачи есть отдельный проект PsyGioX — **[NetFreedom](https://github.com/PsyGioX/NetFreedom)**. Он создан для восстановления доступа к сайтам и сервисам, ограниченным провайдером, и предлагает два режима:

- **Через Cloudflare WARP** — маршрутизация трафика через WARP, когда нужно обойти более широкие ограничения.
- **Обход DPI без WARP** — режим для некоторых видов фильтрации, когда не требуется направлять весь трафик через туннель.

NetFreedom рассчитан на Windows и Linux. Какой режим сработает, зависит от типа блокировки и сети; универсального способа обхода для всех стран, провайдеров и сайтов нет. Подробности, ограничения и инструкции — в [репозитории NetFreedom](https://github.com/PsyGioX/NetFreedom).

**Как выбрать проект:** начните с LoopDNS, если хотите проверить DNS, найти более подходящий сервер или понять, связана ли проблема с DNS. Если DNS отвечает нормально, но сайт всё равно недоступен из-за фильтрации провайдера, посмотрите NetFreedom. Это два самостоятельных инструмента: LoopDNS не включает NetFreedom и сам по себе не является средством обхода DPI или IP-блокировок.

### Управление DNS в Windows

- Применение основного и дополнительного DNS-адресов, IPv4 и IPv6.
- Отдельный режим проверки DNS по IPv6.
- Подтверждение перед применением.
- Сохранение прежних настроек и возможность их восстановить.
- Возврат к автоматическому DNS от роутера или провайдера.
- Очистка системного DNS-кэша.

### Оптимизация трафика

«Ещё → Оптимизация трафика»: наборы для игр, стриминга и звонков или больших загрузок (автонастройка окна TCP, модерация прерываний адаптера, лимит фоновых загрузок Windows) и тест задержки под нагрузкой, чтобы сравнить «до» и «после».

### Оптимизация системы

«Ещё → Оптимизация системы»: отключение служб по вашему выбору (в том числе индексации поиска), максимальная производительность процессора и активные все ядра. Защитник, брандмауэр, обновления, сеть и звук отключить нельзя.

Прежние значения в обоих окнах сохраняются: кнопка **«Вернуть как было»** восстанавливает их. Заметного прироста FPS или меньшего пинга эти настройки не обещают.

### Остальные функции

- Избранные серверы.
- Добавление собственных DNS-серверов: IPv4, IPv6 или DoH-адрес.
- Экспорт результатов проверки в CSV.
- Настройка количества замеров и параллельных проверок.
- Отдельное сохранение результатов обычного DNS, DoH и игрового режима.
- Запоминание выбранного сервера, фильтров и сортировки.
- Светлая и тёмная тема в соответствии с настройками Windows.
- Интерфейс, который адаптируется к размеру окна.
- Русский, английский, польский и украинский языки интерфейса.

## Как начать пользоваться

1. Откройте страницу [Releases](https://github.com/PsyGioX/LoopDNS/releases).
2. Скачайте архив `LoopDNS-win-x64.zip` из последнего релиза.
3. Распакуйте **весь архив** в отдельную папку. Рекомендуемое место — `C:\Program Files\LoopDNS`.
4. Запустите `LoopDNS.exe` и подтвердите запрос прав администратора.
5. Выберите цель и страну или оставьте фильтры без изменений.
6. Нажмите **«Проверить»** или клавишу `F5`.
7. Выберите подходящий сервер и нажмите **«Применить в Windows»**.

Чтобы отменить изменение, откройте **«Ещё → Вернуть DNS как было»**.

> Для изменения настроек Windows нужны права администратора. Если хотите просто сравнить серверы, ничего менять не обязательно.
>
> Перед удалением программы нажмите «Вернуть как было» в окнах оптимизации и «Вернуть DNS как было», если что-то меняли.

## Что важно знать перед применением

- Игровой режим измеряет работу DNS с игровыми сервисами. **Он не уменьшает пинг внутри сетевого матча**.
- В режиме DoH программа проверяет зашифрованный DNS, но кнопка применения устанавливает обычные DNS-адреса Windows (IPv4 и IPv6). Для системного DoH настройте соответствующий сервер отдельно в параметрах Windows.
- При применении меняются DNS-настройки активных Ethernet- и Wi-Fi-адаптеров. Если у выбранного сервера нет адреса IPv6, настройки IPv6 DNS не меняются.
- Результаты зависят от вашего провайдера, маршрута, VPN, текущей сети и состояния серверов. После смены сети запустите проверку ещё раз.
- В рабочей, учебной или управляемой VPN-сети не меняйте DNS без разрешения администратора сети.

## Системные требования

| Требование | Значение |
|---|---|
| Операционная система | Windows 10 версии 2004 или новее, либо Windows 11 |
| Архитектура | 64-bit (x64) |
| Права администратора | Нужны для изменения DNS, сети, служб и питания |
| .NET Runtime | Отдельная установка для готовой версии не требуется |

## Безопасность и приватность

В LoopDNS нет встроенной телеметрии. Но сетевые проверки по своей природе отправляют запросы наружу:

- Проверяемые DNS-серверы получают ваш IP-адрес и тестовые домены.
- При нажатии «Мой провайдер» внешние сервисы получают запросы, необходимые для определения вашей сети и DNS.
- При проверке блокировок тестируемый DNS, а также DNS Cloudflare и Google получают запросы о доменах из списка проверки.
- Владелец выбранного DNS может видеть домены, которые вы через него запрашиваете.
- Тест задержки под нагрузкой обменивается данными с speed.cloudflare.com и расходует до 600 МБ трафика.
- «Обновить список DNS» скачивает каталог с public-dns.info.

Есть и ограничения, о которых стоит помнить: приложение не подписано сертификатом Windows; обычный DNS не шифруется; сервер без IPv6 не заменяет ваш IPv6 DNS. Подробное описание рисков, сетевых запросов и известных ограничений находится в [SECURITY.md](SECURITY.md).

Если Windows SmartScreen покажет предупреждение, это связано с отсутствием подписи приложения. Проверить происхождение архива можно через GitHub CLI:

```powershell
gh attestation verify LoopDNS-win-x64.zip --repo PsyGioX/LoopDNS
```

## Документация проекта

| Раздел | Что внутри |
|---|---|
| [Руководство пользователя](docs/USER_GUIDE.md) | Все функции, показатели, настройки и решение проблем |
| [Сборка и релизы](docs/BUILD.md) | Структура проекта, локальная сборка и выпуск версий |
| [Разработчикам: переводы](docs/DEVELOPERS.md) | Как менять строки и добавлять языки |
| [Developer guide (English)](docs/DEVELOPERS.en.md) | Английская версия инструкции по переводам |
| [Безопасность и данные](SECURITY.md) | Какие данные отправляются в сеть и известные ограничения |
| [История изменений](CHANGELOG.md) | Список изменений по версиям |

## Структура репозитория

| Папка | Назначение |
|---|---|
| `app/` | Интерфейс и основная логика приложения (C#, WinUI 3, .NET 10) |
| `core/` | Замеры пинга, DNS и DoH (библиотека Rust) |
| `launcher/` | Запускающий `LoopDNS.exe` |
| `data/` | Списки DNS-серверов и доменов для проверки |
| `docs/` | Документация |
| `tools/` | Вспомогательные скрипты, включая проверку переводов |
| `.github/` | Конфигурация GitHub и автоматизации проекта |

## Для разработчиков

Чтобы собрать проект самостоятельно, понадобятся Windows x64, .NET SDK 10, Rust и Visual Studio Build Tools с компонентом «Разработка классических приложений на C++».

Основные команды сборки из корня репозитория:

```powershell
cargo build --release --manifest-path core/Cargo.toml
dotnet publish app/LoopDNS.csproj -c Release -p:Platform=x64 -o out/app
dotnet publish launcher/Launcher.csproj -c Release -o launcher-out
Copy-Item launcher-out/LoopDNS.exe out/
```

Подробности и порядок выпуска версии описаны в [docs/BUILD.md](docs/BUILD.md). Если меняете переводы, запустите:

```powershell
python tools/check_lang.py
```

## Как помочь проекту

Нашли ошибку или хотите предложить улучшение?

- [Создайте Issue](https://github.com/PsyGioX/LoopDNS/issues) с описанием проблемы и шагами её повторения.
- [Посмотрите открытые задачи](https://github.com/PsyGioX/LoopDNS/issues).
- [Отправьте Pull Request](https://github.com/PsyGioX/LoopDNS/pulls), если хотите предложить изменение в коде или документации.
- [Посмотрите GitHub Actions](https://github.com/PsyGioX/LoopDNS/actions), чтобы проверить автоматические сборки.
- [Откройте Releases](https://github.com/PsyGioX/LoopDNS/releases), чтобы скачать готовую версию и посмотреть историю выпусков.
- [Изучите историю изменений](CHANGELOG.md).

## Автор

Создатель проекта — [PsyGioX](https://github.com/PsyGioX).

[GitHub: PsyGioX/LoopDNS](https://github.com/PsyGioX/LoopDNS)

---

# 🇬🇧 English

LoopDNS is a small Windows app that tests DNS servers, compares their response times, and helps you choose a server for your network.

Instead of picking a DNS server at random, run a test, compare the results, and apply the server you prefer in Windows. If you need to undo the change, you can restore your previous DNS settings. If the issue is caused by DPI filtering or IP blocking rather than DNS, see our separate project [NetFreedom](https://github.com/PsyGioX/NetFreedom).

**DNS in plain English:** think of it as the internet's phone book. When you enter a website name, DNS helps your device find the network address for that site.

## Screenshots

### Main window

Choose the DNS mode, purpose, country, search query, and sorting order. Run a test and compare the results in the server list. The top area shows the selected or best server.

![LoopDNS main window](assets/screenshots/main-window.png)

### Blocking check

This window checks how a DNS server responds to a built-in list of domains. It also shows whether your network can establish a connection to each site.

![DNS blocking check](assets/screenshots/blocking-check.png)

### DNS server information

Open a server's information window to see its addresses, purpose, test results, and supported network standards.

![DNS server information](assets/screenshots/dns-server-info.png)

## Features

### Find a DNS server that works well for your network

- Test regular DNS and DNS over HTTPS (DoH).
- Compare response time, ping, jitter, and DNS query loss.
- View an overall server rating and sort the results.
- Filter by purpose or country, and search by server name or address.
- Compare public servers with your current DNS and your ISP's DNS.
- Run a quick test or test one server in detail.
- Run a full catalog test when you want to compare all available servers.
- Update the server catalog from inside the app.
- Get diagnostics if DNS servers stop replying during a test.

### Pick a purpose

| Purpose | What it is for |
|---|---|
| Any purpose | Show all servers |
| Gaming | Test DNS against gaming services and launchers |
| Privacy | Find providers focused on privacy |
| Ad blocking | Find DNS providers that block some ads and trackers |
| Family | Find DNS providers with family filtering |
| Security | Find DNS providers that block malicious domains |
| Favorites | Show servers you marked with a star |

Purpose tags are a guide, not a guarantee. Check the DNS provider's own policy before using it.

### Understand the results

- **Ping** — round-trip time to the DNS server.
- **Reply** — how long the DNS server takes to answer a domain query.
- **Jitter** — how much the time varies between consecutive tests.
- **Loss** — the share of DNS queries that did not receive a reply.
- **Rating** — a simple overall category to make comparison easier.

The server information window also shows the server's country, source, purpose, addresses, test results, and support for DNSSEC, EDNS0, IPv6 (AAAA), HTTPS (SVCB), TCP/53, and DoT/853.

### Check blocking

LoopDNS can check whether the DNS server itself blocks domains from its built-in test list. It also reports whether your network can connect to those websites.

This distinction matters: if DNS returns an address but the connection still fails, DNS may not be the cause. A green result only means that the DNS server did not block the tested domains in the current list. It does not prove that no other blocking exists.

### When DNS is not enough: NetFreedom

Not every internet restriction is caused by DNS. An ISP may block an IP address, inspect connections with DPI, or use other filtering methods. In these cases, changing your DNS server alone may not restore access.

For that situation, PsyGioX maintains a separate project: **[NetFreedom](https://github.com/PsyGioX/NetFreedom)**. It is designed to help access websites and services restricted by an ISP, and offers two modes:

- **Through Cloudflare WARP** — routes traffic through WARP when broader access restrictions need to be addressed.
- **DPI bypass without WARP** — a mode for some types of traffic filtering when you do not want to route all traffic through a tunnel.

NetFreedom supports Windows and Linux. Which mode works depends on the type of blocking and the network; no method works for every country, ISP, and website. See the [NetFreedom repository](https://github.com/PsyGioX/NetFreedom) for details, limitations, and setup instructions.

**Which project should you use?** Start with LoopDNS if you want to test DNS, find a better resolver, or check whether DNS is causing the problem. If DNS responds normally but a website is still unreachable because of ISP filtering, take a look at NetFreedom. These are two separate tools: LoopDNS does not include NetFreedom and is not, by itself, a DPI or IP-blocking circumvention tool.

### Manage Windows DNS settings

- Apply primary and secondary DNS addresses, IPv4 and IPv6.
- A separate test mode for DNS over IPv6.
- Confirm before changing system settings.
- Save the previous DNS settings so you can restore them.
- Switch back to automatic DNS from your router or ISP.
- Clear the Windows DNS cache.

### Traffic optimization

**More → Traffic optimization** offers presets for gaming, streaming and calls, or large downloads (TCP receive window auto-tuning, adapter interrupt moderation, a limit on Windows background downloads), plus a latency-under-load test to compare before and after.

### System optimization

**More → System optimization** turns off the services you choose (including search indexing), sets maximum processor performance and keeps all cores active. Defender, the firewall, updates, networking and audio cannot be turned off.

Both windows save the previous values, and **Restore previous** brings them back. These settings do not promise a noticeably higher FPS or a lower ping.

### More useful tools

- Mark servers as favorites.
- Add custom DNS servers using an IPv4 address, an IPv6 address or a DoH URL.
- Export test results to CSV.
- Adjust the number of tests and concurrent checks.
- Keep regular DNS, DoH, and gaming test results separately.
- Remember the selected server, filters, and sorting order.
- Use light or dark mode based on Windows settings.
- Resize the window; the interface adapts to the available space.
- Use the interface in Russian, English, Polish, or Ukrainian.

## Getting started

1. Open the [Releases page](https://github.com/PsyGioX/LoopDNS/releases).
2. Download `LoopDNS-win-x64.zip` from the latest release.
3. Extract the **entire archive** to its own folder. `C:\Program Files\LoopDNS` is recommended.
4. Run `LoopDNS.exe` and approve the Windows administrator prompt.
5. Choose a purpose and country, or leave the filters as they are.
6. Click **Test** or press `F5`.
7. Select a server and click **Apply in Windows**.

To undo the change, use **More → Restore previous DNS**.

> Administrator rights are required to change Windows settings. You can test and compare servers without changing anything.
>
> Before removing the app, use **Restore previous** in the optimization windows and **Restore previous DNS** if you changed anything.

## Things worth knowing

- Gaming mode tests DNS against gaming services. **It does not reduce your ping inside an online match**.
- DoH mode tests encrypted DNS, but the apply action sets regular DNS addresses (IPv4 and IPv6) in Windows. To use system-wide DoH, configure it separately in Windows settings.
- Applying a server changes DNS settings on active Ethernet and Wi-Fi adapters. If the selected server has no IPv6 address, IPv6 DNS settings are left unchanged.
- Results depend on your ISP, network route, VPN, current connection, and server availability. Run the test again after changing networks.
- Do not change DNS on a work, school, or VPN-managed network unless your network administrator allows it.

## System requirements

| Requirement | Details |
|---|---|
| Operating system | Windows 10 version 2004 or later, or Windows 11 |
| Architecture | 64-bit (x64) |
| Administrator rights | Required to change DNS, network, services and power settings |
| .NET Runtime | No separate installation is required for the packaged app |

## Security and privacy

LoopDNS does not include built-in telemetry. Network tests still send requests to external services:

- DNS servers being tested receive your IP address and the test domains.
- When you click **My provider**, external services receive the requests needed to identify your network and DNS resolver.
- During blocking checks, the tested DNS server and Cloudflare and Google DNS receive queries for domains in the test list.
- The operator of the DNS server you choose may be able to see the domain names you look up through that server.
- The latency-under-load test exchanges data with speed.cloudflare.com and uses up to 600 MB.
- **Update DNS list** downloads the catalog from public-dns.info.

There are also limitations to keep in mind: the app is not signed with a Windows code-signing certificate; regular DNS is not encrypted; and a server without IPv6 does not replace your IPv6 DNS. See [SECURITY.md](SECURITY.md) for the full explanation of network requests, risks, and known limitations.

If Windows SmartScreen displays a warning, it is related to the app not having a code-signing certificate. You can verify where the release archive was built with GitHub CLI:

```powershell
gh attestation verify LoopDNS-win-x64.zip --repo PsyGioX/LoopDNS
```

## Project documentation

| Document | What it covers |
|---|---|
| [User guide (Russian)](docs/USER_GUIDE.md) | All features, metrics, settings, and troubleshooting |
| [Build and releases (Russian)](docs/BUILD.md) | Project structure, local builds, and releases |
| [Developer guide: translations (Russian)](docs/DEVELOPERS.md) | Editing strings and adding languages |
| [Developer guide: translations (English)](docs/DEVELOPERS.en.md) | English translation guide |
| [Security and data](SECURITY.md) | Network requests, privacy, and known limitations |
| [Changelog](CHANGELOG.md) | Changes by version |

## Repository structure

| Folder | Purpose |
|---|---|
| `app/` | User interface and main application logic (C#, WinUI 3, .NET 10) |
| `core/` | Ping, DNS, and DoH measurements (Rust library) |
| `launcher/` | The `LoopDNS.exe` launcher |
| `data/` | DNS server lists and domains used for checks |
| `docs/` | Project documentation |
| `tools/` | Helper scripts, including translation checks |
| `.github/` | GitHub configuration and automation |

## For developers

To build the project locally, you need Windows x64, .NET SDK 10, Rust, and Visual Studio Build Tools with the **Desktop development with C++** component.

Run these commands from the repository root:

```powershell
cargo build --release --manifest-path core/Cargo.toml
dotnet publish app/LoopDNS.csproj -c Release -p:Platform=x64 -o out/app
dotnet publish launcher/Launcher.csproj -c Release -o launcher-out
Copy-Item launcher-out/LoopDNS.exe out/
```

See [docs/BUILD.md](docs/BUILD.md) for the full build and release process. If you change translations, run:

```powershell
python tools/check_lang.py
```

## Contributing

Found a bug or have an idea for an improvement?

- [Open an Issue](https://github.com/PsyGioX/LoopDNS/issues) and include steps to reproduce the problem.
- [Browse open issues](https://github.com/PsyGioX/LoopDNS/issues).
- [Submit a Pull Request](https://github.com/PsyGioX/LoopDNS/pulls) with your code or documentation changes.
- [View GitHub Actions](https://github.com/PsyGioX/LoopDNS/actions) to check automated builds.
- [Visit Releases](https://github.com/PsyGioX/LoopDNS/releases) to download the app and browse published versions.
- [Read the changelog](CHANGELOG.md) to see what changed.

## Author

Created by [PsyGioX](https://github.com/PsyGioX).

[GitHub: PsyGioX/LoopDNS](https://github.com/PsyGioX/LoopDNS)

---

<div align="center">

**© PsyGioX · LoopDNS**

[GitHub repository](https://github.com/PsyGioX/LoopDNS) ·
[Releases](https://github.com/PsyGioX/LoopDNS/releases) ·
[Issues](https://github.com/PsyGioX/LoopDNS/issues)

</div>

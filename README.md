# Tunnel — VPN-клиент для Windows

![Tunnel, тема «Жидкое стекло»](site/assets/shot-glass.jpg)

Подключается по подписке из Telegram-бота или по ключам. Работает в режиме TUN (весь трафик компьютера) или как системный прокси.
Пять тем оформления: Жидкое стекло, Маршрут, OLED, Терминал и Плитки.

**Скачать:** https://vpn.maxsim.space/

| Маршрут | OLED | Терминал | Плитки |
|---|---|---|---|
| ![](site/assets/shot-route.jpg) | ![](site/assets/shot-oled.jpg) | ![](site/assets/shot-terminal.jpg) | ![](site/assets/shot-tiles.jpg) |

## Версии

- **Tunnel для Windows** — TUN (весь трафик) и системный прокси. TUN без прав администратора — через службу «Tunnel VPN — служба TUN», которая ставится один раз (как у Amnezia и Happ).
- **Tunnel Proxy для Windows** — только системный прокси, права администратора не нужны совсем, ничего не ставит в систему (`-p:Edition=Proxy`).
- **Tunnel для Android и Android TV** (`android/`) — VPN через `VpnService`, те же пять тем, управление пультом на ТВ. Ядро sing-box встроено (libbox), поэтому эта часть — GPL-3.0 (см. `android/LICENSE`).

## Возможности

- **Протоколы:** VLESS (Reality, TLS, WS, gRPC, HTTPUpgrade, XHTTP), VMess, Trojan, Shadowsocks (вкл. 2022), Hysteria, Hysteria2, TUIC, WireGuard (ссылка или файл `.conf`), SOCKS5, AnyTLS. AmneziaWG распознаётся, но его маскировку понимает только клиент Amnezia.
- **Несколько подписок:** у каждой свои серверы, трафик, срок и объявления провайдера; переключение в любой теме, выбранный сервер запоминается для каждой подписки.
- **Форматы подписок:** список ключей (base64 или текстом), JSON sing-box, JSON Xray. Читаются заголовки `subscription-userinfo`, `profile-title`, `profile-update-interval`, `support-url`, `profile-web-page-url`, `announce`. Анонимный ID устройства (`x-hwid`) для панелей с лимитом устройств — отключается в настройках. Автообновление подписок с интервалом от панели или своим.
- **Флаги и названия как у провайдера:** флаги стран рисуются SVG (Windows не умеет флаги-эмодзи), «Albania 🇦🇱 → [🍿 YouTube без рекламы]» показывается как флаг, название и пометка.
- **Надёжность:** само переподключается, если ядро упало или не отвечает (до 3 раз за 5 минут), проверяет туннель после сна и смены сети, возвращает системный прокси после аварийного выхода, ядра завершаются вместе с программой (Job Object). Журнал: `%AppData%\Tonnel\logs\tonnel.log`.
- **Автообновление программы:** `version.json` на сайте → скачивание → проверка SHA-256 → тихая установка поверх.
- **Ссылки:** `tunnel://add/<ссылка-на-подписку>` (старое `tonnel://` тоже работает) открывает программу с готовой ссылкой (добавление подтверждает пользователь).

## Как устроено

- **Окно** — WPF (.NET 9) со встроенным WebView2. Интерфейс в `Tonnel/wwwroot` (HTML/CSS/JS): `themes.js`/`themes.css` — темы, `flags.js` — флаги, `app.js` — состояние, окна и обновление без перерисовки.
- **Ядра** — `sing-box.exe` держит TUN, маршруты, DNS и большинство протоколов. `xray.exe` нужен для серверов, которые умеет только Xray (XHTTP, JSON-подписки Xray): sing-box отправляет их трафик в локальный SOCKS-вход Xray, а трафик самого Xray выпускает мимо туннеля.
- **`Tonnel/Core`** — разбор ссылок (`LinkParser`), подписки (`Subscriptions`), конфиги ядер (`ConfigBuilder`), запуск ядер (`CoreRunner`), управление работающим ядром (`ClashApi`), системный прокси и автозапуск (`Platform`), обновления (`Updater`).
- **`Tonnel.Check`** — проверки разбора ссылок, загрузки подписки по HTTP и конфигов самими ядрами.
- **`site`** — страница скачивания https://vpn.maxsim.space/.

## Служба TUN (Windows)

Окно программы работает от обычного пользователя и шлёт команды службе по каналу `\\.\pipe\Tunnel.Service` (только для пользователя за компьютером). Служба лежит в `Program Files\Tunnel Service`, работает в `ProgramData\TunnelService` (доступ только системе и администраторам) и проверяет присланные настройки ядер (`ConfigGuard`): убирает всё, что указывает на файлы, и разрешает входы и управление только на `127.0.0.1`.

## Сборка

Нужен .NET 9 SDK. Для установщика — Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

```powershell
# Ядра sing-box и Xray с их страниц релизов на GitHub (в %AppData%\Tonnel\core), с проверкой контрольных сумм
powershell -ExecutionPolicy Bypass -File scripts\get-cores.ps1

# Проверки
dotnet run --project Tonnel.Check

# Запуск для разработки
dotnet run --project Tonnel

# Готовая программа со средой .NET и ядрами + установщик
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1

# Выпуск для сайта: установщик в site\download и site\version.json
powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Version 0.2.0 -Notes "Что нового"
```

Android собирает GitHub Actions (`.github/workflows/android.yml`): libbox из исходников sing-box, Xray из официальных релизов с проверкой контрольных сумм.

Посмотреть интерфейс без программы: `scripts\serve-ui.ps1`, затем http://localhost:5178 (подставляются примерные данные).

Горячие клавиши: F5 — подключить/отключить, F2 — подписки, F3 — серверы, F4 — пинг, F6 — обновить подписки, F9 — настройки, Ctrl+V — вставить подписку.

## Лицензия

Код Tunnel — MIT, см. [LICENSE](LICENSE). Установщик включает сторонние программы под их собственными лицензиями, см. [THIRD_PARTY.md](THIRD_PARTY.md).

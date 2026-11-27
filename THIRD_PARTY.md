# Сторонние компоненты

В репозитории их нет: `scripts/get-cores.ps1` скачивает ядра с официальных страниц релизов, а NuGet — пакет WebView2.
Установщик «Тоннеля» включает их неизменёнными, как отдельные программы.

| Компонент | Лицензия | Исходный код |
|---|---|---|
| sing-box (`core/sing-box.exe`) | GPL-3.0-or-later | https://github.com/SagerNet/sing-box |
| Xray-core (`core/xray.exe`) | MPL-2.0 | https://github.com/XTLS/Xray-core |
| Списки правил sing-geosite / sing-geoip (скачивает sing-box) | GPL-3.0 / CC BY-SA 4.0 | https://github.com/SagerNet/sing-geosite, https://github.com/SagerNet/sing-geoip |
| Microsoft.Web.WebView2 | Лицензия Microsoft для WebView2 SDK | https://www.nuget.org/packages/Microsoft.Web.WebView2 |
| .NET Runtime (встраивается при сборке) | MIT | https://github.com/dotnet/runtime |

Код «Тоннеля» не содержит кода этих проектов и общается с ядрами только как с отдельными процессами
(командная строка и локальный HTTP API).

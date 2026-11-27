namespace Tonnel.Core;

/// <summary>Один сервер из подписки или добавленный ключом.</summary>
public sealed class Server
{
    /// <summary>Стабильный тег для sing-box и для выбора сервера.</summary>
    public string Tag { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Подпись протокола для интерфейса: «VLESS · Reality».</summary>
    public string Protocol { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; }
    /// <summary>Код страны ISO 3166 (NL, DE…) или пусто.</summary>
    public string Country { get; set; } = "";
    public string SubId { get; set; } = "";
    /// <summary>Причина, по которой ядро не сможет подключиться, или null.</summary>
    public string? Unsupported { get; set; }
    /// <summary>Готовый outbound sing-box без тега (пусто, если сервер идёт через Xray).</summary>
    public string OutboundJson { get; set; } = "";
    /// <summary>Outbound Xray для того, что sing-box не умеет (XHTTP, JSON-подписки Xray).</summary>
    public string? XrayJson { get; set; }
}

public sealed class Subscription
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Пусто для набора ключей, добавленных вручную.</summary>
    public string Url { get; set; } = "";
    public List<Server> Servers { get; set; } = new();
    public long Upload { get; set; }
    public long Download { get; set; }
    public long Total { get; set; }
    /// <summary>Unix-время окончания, 0 если бессрочно.</summary>
    public long Expire { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int UpdateHours { get; set; } = 12;
    public string? SupportUrl { get; set; }
    /// <summary>Объявление провайдера (заголовок announce), показывается у подписки.</summary>
    public string? Announce { get; set; }
    public string? WebPage { get; set; }
    public string? LastError { get; set; }
}

public sealed class Settings
{
    /// <summary>terminal | route | glass | oled | tiles</summary>
    public string Theme { get; set; } = "glass";
    /// <summary>tun | proxy</summary>
    public string Mode { get; set; } = "tun";
    public bool BypassRu { get; set; } = true;
    public bool AutoStart { get; set; }
    public bool AutoConnect { get; set; }
    public bool CloseToTray { get; set; } = true;
    /// <summary>Тег выбранного сервера или "auto" (в активной подписке).</summary>
    public string Selected { get; set; } = "auto";
    /// <summary>Подписка, которой сейчас пользуются: её серверы, трафик и срок показываются и подключаются.</summary>
    public string ActiveSub { get; set; } = "";
    /// <summary>Выбранный сервер отдельно для каждой подписки — при переключении он вспоминается.</summary>
    public Dictionary<string, string> SelectedBySub { get; set; } = new();
    public int MixedPort { get; set; } = 2080;
    public string RemoteDns { get; set; } = "1.1.1.1";
    public string DirectDns { get; set; } = "77.88.8.8";
    /// <summary>Отправлять панели анонимный ID устройства (нужно, если в подписке лимит устройств).</summary>
    public bool SendHwid { get; set; } = true;

    /// <summary>Автообновление подписок в фоне.</summary>
    public bool AutoUpdateSubs { get; set; } = true;
    /// <summary>Интервал в часах; 0 — как задала панель (заголовок profile-update-interval), иначе 12 ч.</summary>
    public int UpdateIntervalHours { get; set; }
    /// <summary>Обновлять подписки при каждом запуске программы.</summary>
    public bool UpdateOnStart { get; set; } = true;

    /// <summary>Проверять обновления программы на vpn.maxsim.space.</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>Цвет фона темы — окно сразу открывается в нём, без белой вспышки.</summary>
    public string ThemeBg { get; set; } = "#f4f1f6";
    /// <summary>Положение и размер окна между запусками.</summary>
    public double? WinLeft { get; set; }
    public double? WinTop { get; set; }
    public double? WinWidth { get; set; }
    public double? WinHeight { get; set; }
    public bool WinMaximized { get; set; }
}

public sealed class AppState
{
    public List<Subscription> Subs { get; set; } = new();
    public Settings Settings { get; set; } = new();

    // Что было в системном прокси до нас — чтобы вернуть как было.
    public bool ProxyWasSet { get; set; }
    public int PrevProxyEnable { get; set; }
    public string? PrevProxyServer { get; set; }
    public string? PrevProxyOverride { get; set; }
}

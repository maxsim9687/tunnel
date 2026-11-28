package space.maxsim.tunnel.core

import android.annotation.SuppressLint
import android.content.Context
import android.os.Build
import android.provider.Settings.Secure
import org.json.JSONArray
import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.util.zip.GZIPInputStream

/** Загрузка подписки и разбор её содержимого — как Subscriptions.cs в Windows-версии. */
object Subscriptions {
    const val USER_AGENT = "Tunnel/0.3 (Android)"
    private val singBoxTypes = setOf("vless", "vmess", "trojan", "shadowsocks", "hysteria", "hysteria2", "tuic", "anytls", "socks", "http", "ssh", "wireguard")
    private val xrayProxyProtocols = setOf("vless", "vmess", "trojan", "shadowsocks", "hysteria", "wireguard", "socks", "http")

    /** Анонимный ID устройства: хэш от ANDROID_ID, ничего личного не уходит. */
    @SuppressLint("HardwareIds")
    fun deviceId(ctx: Context): String {
        val seed = Secure.getString(ctx.contentResolver, Secure.ANDROID_ID) ?: Build.MODEL
        return LinkParser.hash("tunnel|$seed") + LinkParser.hash("$seed|tunnel").substring(0, 6)
    }

    class FetchError(message: String) : Exception(message)

    fun fetch(ctx: Context, url0: String, into: Subscription?, sendHwid: Boolean): Subscription {
        val url = url0.trim()
        if (!url.startsWith("https://", true) && !url.startsWith("http://", true))
            throw FetchError("Это не ссылка на подписку: она должна начинаться с https://")
        var (body, headers) = get(ctx, url, USER_AGENT, sendHwid)
        // Некоторые панели показывают неизвестным клиентам HTML-страницу. Спросим как ядро sing-box.
        if (looksLikeHtml(body)) get(ctx, url, "sing-box/1.14.5", sendHwid).let { body = it.first; headers = it.second }
        if (looksLikeHtml(body)) throw FetchError("По ссылке открылась веб-страница, а не подписка. Скопируйте ссылку подписки из бота ещё раз.")
        val servers = parseBody(body)
        if (servers.isEmpty()) throw FetchError("В подписке не нашлось ни одного сервера.")
        val sub = into ?: Subscription(id = LinkParser.hash(java.util.UUID.randomUUID().toString()).substring(0, 8))
        sub.url = url
        servers.forEach { it.subId = sub.id }
        sub.servers = servers.toMutableList()
        applyHeaders(sub, headers, URL(url).host)
        sub.updatedAt = System.currentTimeMillis()
        sub.lastError = null
        return sub
    }

    private fun get(ctx: Context, url: String, ua: String, sendHwid: Boolean): Pair<String, Map<String, String>> {
        val c = URL(url).openConnection() as HttpURLConnection
        c.connectTimeout = 15000; c.readTimeout = 25000; c.instanceFollowRedirects = true
        c.setRequestProperty("User-Agent", ua)
        c.setRequestProperty("Accept", "*/*")
        c.setRequestProperty("Accept-Encoding", "gzip")
        if (sendHwid) {
            c.setRequestProperty("x-hwid", deviceId(ctx))
            c.setRequestProperty("x-device-os", "Android")
            c.setRequestProperty("x-ver-os", Build.VERSION.RELEASE)
            c.setRequestProperty("x-device-model", Build.MODEL)
        }
        try {
            val code = c.responseCode
            if (code !in 200..299) throw FetchError(when (code) {
                404 -> "Подписка не найдена (404). Возможно, ссылка устарела."
                401, 403 -> "Сервер подписки отказал в доступе. Проверьте, что подписка оплачена."
                else -> "Сервер подписки ответил ошибкой $code."
            })
            var stream = c.inputStream
            if (c.contentEncoding.equals("gzip", true)) stream = GZIPInputStream(stream)
            val bytes = stream.use { it.readBytes() }
            if (bytes.size > 16 * 1024 * 1024) throw FetchError("Подписка слишком большая.")
            val headers = c.headerFields.filterKeys { it != null }.mapKeys { it.key.lowercase() }.mapValues { it.value.joinToString(",") }
            return String(bytes, Charsets.UTF_8) to headers
        } finally {
            c.disconnect()
        }
    }

    private fun looksLikeHtml(body: String): Boolean {
        val t = body.trimStart().lowercase()
        return t.startsWith("<!doctype") || t.startsWith("<html")
    }

    /** Список ссылок (base64 или текстом), JSON sing-box, JSON Xray, файл WireGuard. */
    fun parseBody(raw: String): List<Server> {
        var text = raw.trim().trimStart('﻿')
        val list = mutableListOf<Server>()
        if (text.contains("[Interface]", true) && text.contains("[Peer]", true)) {
            LinkParser.parseWireGuardConf(text, "WireGuard")?.let { list += it }
        } else if (text.startsWith("[")) {
            val arr = JSONArray(text)
            for (i in 0 until arr.length()) arr.optJSONObject(i)?.let { fromXrayConfig(it) }?.let { list += it }
        } else if (text.startsWith("{")) {
            val root = JSONObject(text)
            val outs = root.optJSONArray("outbounds")
            val isXray = outs != null && (0 until outs.length()).any { outs.optJSONObject(it)?.has("protocol") == true }
            if (isXray) fromXrayConfig(root)?.let { list += it } else list += parseSingBoxJson(root)
        } else {
            if (!text.contains("://")) LinkParser.b64(text)?.takeIf { it.contains("://") }?.let { text = it }
            text.lines().mapNotNullTo(list) { LinkParser.parse(it) }
        }
        return dedupe(list)
    }

    private fun parseSingBoxJson(root: JSONObject): List<Server> {
        val nodes = mutableListOf<JSONObject>()
        for (key in listOf("outbounds", "endpoints")) root.optJSONArray(key)?.let { a -> for (i in 0 until a.length()) a.optJSONObject(i)?.let { nodes += it } }
        return nodes.mapNotNull { o ->
            val type = o.optString("type")
            if (type !in singBoxTypes || o.has("detour")) return@mapNotNull null
            val peer = o.optJSONArray("peers")?.optJSONObject(0)
            val host = o.optString("server").ifEmpty { peer?.optString("address") ?: "" }
            val port = if (o.has("server_port")) o.optInt("server_port") else peer?.optInt("port") ?: 0
            if (host.isEmpty()) return@mapNotNull null
            val name = o.optString("tag").ifEmpty { "$host:$port" }
            val copy = JSONObject(o.toString()).also { it.remove("tag") }
            val label = when (type) {
                "vless" -> if (copy.optJSONObject("tls")?.has("reality") == true) "VLESS · Reality" else "VLESS"
                "vmess" -> "VMess"; "trojan" -> "Trojan"; "shadowsocks" -> "Shadowsocks"; "hysteria" -> "Hysteria"
                "hysteria2" -> "Hysteria2"; "tuic" -> "TUIC"; "anytls" -> "AnyTLS"; "wireguard" -> "WireGuard"
                "socks" -> "SOCKS5"; "http" -> "HTTP"; "ssh" -> "SSH"; else -> type
            }
            Server(tag = "s" + LinkParser.hash("$type|$host|$port|$name"), name = name, protocol = label, host = host, port = port,
                country = Countries.detect(name), outboundJson = copy.toString())
        }
    }

    /** Из конфига Xray — первый прокси-outbound; название из поля remarks. */
    private fun fromXrayConfig(cfg: JSONObject): Server? {
        val outs = cfg.optJSONArray("outbounds") ?: return null
        val ob = (0 until outs.length()).mapNotNull { outs.optJSONObject(it) }.firstOrNull { it.optString("protocol") in xrayProxyProtocols } ?: return null
        val proto = ob.getString("protocol")
        val st = ob.optJSONObject("settings")
        val first = st?.optJSONArray("vnext")?.optJSONObject(0) ?: st?.optJSONArray("servers")?.optJSONObject(0) ?: st?.optJSONArray("peers")?.optJSONObject(0) ?: st
        val host = first?.optString("address")?.ifEmpty { first.optString("endpoint") } ?: ""
        val port = first?.optInt("port") ?: 0
        if (host.isEmpty()) return null
        val ss = ob.optJSONObject("streamSettings")
        val net = ss?.optString("network")?.ifEmpty { null } ?: "tcp"
        val sec = ss?.optString("security")?.ifEmpty { null } ?: "none"
        val name = cfg.optString("remarks").ifEmpty { "$host:$port" }
        val copy = JSONObject(ob.toString()).also { it.remove("tag"); it.remove("proxySettings"); it.optJSONObject("streamSettings")?.optJSONObject("sockopt")?.remove("dialerProxy") }
        val label = mutableListOf(when (proto) { "vless" -> "VLESS"; "vmess" -> "VMess"; "trojan" -> "Trojan"; "shadowsocks" -> "Shadowsocks"; "hysteria" -> "Hysteria2"; "wireguard" -> "WireGuard"; else -> proto.uppercase() })
        if (sec == "reality") label += "Reality"
        if (net !in listOf("tcp", "raw")) label += if (net == "xhttp") "XHTTP" else net.uppercase()
        if (sec == "tls") label += "TLS"
        return Server(tag = "x" + LinkParser.hash("$proto|$host|$port|$name"), name = name, protocol = label.joinToString(" · "),
            host = host, port = port, country = Countries.detect(name), xrayJson = copy.toString())
    }

    fun dedupe(list: List<Server>): List<Server> {
        val seen = HashSet<String>()
        for (s in list) {
            var tag = s.tag; var n = 2
            while (!seen.add(tag)) tag = s.tag + "-" + n++
            s.tag = tag
        }
        return list
    }

    /** Заголовки, которые отдают панели (Marzban, 3x-ui, Remnawave и другие). */
    private fun applyHeaders(sub: Subscription, h: Map<String, String>, host: String) {
        h["subscription-userinfo"]?.split(';')?.forEach { part ->
            val kv = part.split('=', limit = 2)
            val v = kv.getOrNull(1)?.trim()?.toLongOrNull() ?: return@forEach
            when (kv[0].trim().lowercase()) { "upload" -> sub.upload = v; "download" -> sub.download = v; "total" -> sub.total = v; "expire" -> sub.expire = v }
        }
        val title = h["profile-title"]?.let { if (it.startsWith("base64:", true)) LinkParser.b64(it.substring(7)) else it }
        if (sub.name.isBlank() || title != null) sub.name = title?.trim()?.ifEmpty { null } ?: host
        h["profile-update-interval"]?.trim()?.toIntOrNull()?.takeIf { it > 0 }?.let { sub.updateHours = it.coerceIn(1, 168) }
        h["support-url"]?.let { sub.supportUrl = it.trim() }
        h["profile-web-page-url"]?.let { sub.webPage = it.trim() }
        h["announce"]?.let { a -> sub.announce = (if (a.startsWith("base64:", true)) LinkParser.b64(a.substring(7)) else a)?.trim()?.ifEmpty { null } }
    }
}

package space.maxsim.tunnel.core

import android.util.Base64
import org.json.JSONArray
import org.json.JSONObject
import java.net.URLDecoder
import java.security.MessageDigest

/**
 * Разбирает ссылки-ключи (vless, vmess, trojan, ss, hysteria, hysteria2, tuic, wireguard, socks, anytls)
 * в outbound для sing-box. Перенесено из Windows-версии (LinkParser.cs) — правила те же.
 */
object LinkParser {
    fun parse(raw: String): Server? {
        val line = raw.trim()
        if (line.isEmpty() || line.startsWith("#")) return null
        val i = line.indexOf("://")
        if (i <= 0) return null
        return try {
            when (line.substring(0, i).lowercase()) {
                "vless" -> vless(line)
                "vmess" -> vmess(line)
                "trojan" -> trojan(line)
                "ss" -> shadowsocks(line)
                "hysteria2", "hy2" -> hysteria2(line)
                "hysteria" -> hysteria1(line)
                "tuic" -> tuic(line)
                "wireguard", "wg" -> wireGuard(line)
                "socks", "socks5" -> socks(line)
                "anytls" -> anyTls(line)
                else -> null
            }
        } catch (e: Exception) {
            null
        }
    }

    private fun vless(line: String): Server {
        val u = Url.split(line)
        val ob = JSONObject().put("type", "vless").put("server", u.host).put("server_port", u.port).put("uuid", u.user)
        u.q("flow")?.let { if (it.startsWith("xtls-rprx-vision", true)) ob.put("flow", "xtls-rprx-vision") }
        ob.put("packet_encoding", "xudp")
        val sec = (u.q("security") ?: "none").lowercase()
        val net = (u.q("type") ?: "tcp").lowercase()
        if (net == "xhttp" || net == "splithttp") {
            // XHTTP умеет только Xray: такой сервер пойдёт через него.
            val s = finish(u.name, u.host, u.port, label("VLESS", sec, "xhttp"), ob, null)
            s.outboundJson = ""
            s.xrayJson = xrayVless(u, sec).toString()
            return s
        }
        tls(u, sec, u.host)?.let { ob.put("tls", it) }
        transport(net, u.q("host"), u.q("path"), u.q("serviceName"), u.q("headerType"))?.let { ob.put("transport", it) }
        return finish(u.name, u.host, u.port, label("VLESS", sec, net), ob, transportUnsupported(net))
    }

    private fun xrayVless(u: Url, sec: String): JSONObject {
        val user = JSONObject().put("id", u.user).put("encryption", u.q("encryption") ?: "none")
        u.q("flow")?.let { user.put("flow", it) }
        val xhttp = JSONObject().put("path", u.q("path") ?: "/").put("mode", u.q("mode") ?: "auto")
        u.q("host")?.let { xhttp.put("host", it) }
        u.q("extra")?.let { runCatching { xhttp.put("extra", JSONObject(it)) } }
        val stream = JSONObject().put("network", "xhttp").put("security", if (sec == "reality" || sec == "tls") sec else "none").put("xhttpSettings", xhttp)
        val sni = u.q("sni") ?: u.q("host") ?: u.host
        val fp = u.q("fp") ?: "chrome"
        if (sec == "reality") {
            val r = JSONObject().put("serverName", sni).put("publicKey", u.q("pbk") ?: "").put("shortId", u.q("sid") ?: "").put("fingerprint", fp)
            u.q("spx")?.let { r.put("spiderX", it) }
            stream.put("realitySettings", r)
        } else if (sec == "tls") {
            val t = JSONObject().put("serverName", sni).put("fingerprint", fp)
            u.q("alpn")?.let { t.put("alpn", arr(it.split(","))) }
            if (u.q("allowInsecure") in listOf("1", "true")) t.put("allowInsecure", true)
            stream.put("tlsSettings", t)
        }
        return JSONObject().put("protocol", "vless")
            .put("settings", JSONObject().put("vnext", JSONArray().put(JSONObject().put("address", u.host).put("port", u.port).put("users", JSONArray().put(user)))))
            .put("streamSettings", stream)
    }

    private fun trojan(line: String): Server {
        val u = Url.split(line)
        val ob = JSONObject().put("type", "trojan").put("server", u.host).put("server_port", u.port).put("password", u.user)
        val sec = (u.q("security") ?: "tls").lowercase()
        val net = (u.q("type") ?: "tcp").lowercase()
        tls(u, sec, u.host)?.let { ob.put("tls", it) }
        transport(net, u.q("host"), u.q("path"), u.q("serviceName"), u.q("headerType"))?.let { ob.put("transport", it) }
        return finish(u.name, u.host, u.port, label("Trojan", if (sec == "tls") "none" else sec, net), ob, transportUnsupported(net))
    }

    private fun vmess(line: String): Server {
        val payload = line.substring(line.indexOf("://") + 3)
        val json = b64(payload.split("#")[0])
        if (json == null || !json.trimStart().startsWith("{")) {
            val s = vless("vless" + line.substring(5))
            val o = JSONObject(s.outboundJson).put("type", "vmess").put("security", "auto")
            o.remove("flow"); o.remove("packet_encoding")
            s.outboundJson = o.toString()
            s.protocol = s.protocol.replace("VLESS", "VMess")
            return s
        }
        val j = JSONObject(json)
        fun s(k: String) = j.opt(k)?.toString() ?: ""
        val host = s("add")
        val port = s("port").toIntOrNull() ?: 0
        val ob = JSONObject().put("type", "vmess").put("server", host).put("server_port", port).put("uuid", s("id"))
            .put("security", s("scy").ifEmpty { "auto" }).put("alter_id", s("aid").toIntOrNull() ?: 0)
        val net = s("net").ifEmpty { "tcp" }.lowercase()
        val sec = if (s("tls").lowercase() == "tls") "tls" else "none"
        if (sec == "tls") {
            val q = Url()
            if (s("sni") != "") q.query["sni"] = s("sni")
            if (s("host") != "") q.query["host"] = s("host")
            if (s("alpn") != "") q.query["alpn"] = s("alpn")
            if (s("fp") != "") q.query["fp"] = s("fp")
            ob.put("tls", tls(q, "tls", host))
        }
        transport(net, s("host"), s("path"), s("path"), s("type"))?.let { ob.put("transport", it) }
        return finish(s("ps"), host, port, label("VMess", sec, net), ob, transportUnsupported(net))
    }

    private fun shadowsocks(line: String): Server {
        var rest = line.substring(5)
        var name = ""
        rest.indexOf('#').takeIf { it >= 0 }?.let { name = dec(rest.substring(it + 1)); rest = rest.substring(0, it) }
        var query = ""
        rest.indexOf('?').takeIf { it >= 0 }?.let { query = rest.substring(it + 1); rest = rest.substring(0, it) }
        rest = rest.trimEnd('/')
        if (!rest.contains('@')) rest = b64(rest) ?: error("ss")
        val at = rest.lastIndexOf('@')
        val userinfo = rest.substring(0, at)
        val hostport = rest.substring(at + 1)
        var plain = dec(userinfo)
        if (!plain.contains(':')) plain = b64(userinfo) ?: error("ss")
        val c = plain.indexOf(':')
        val u = Url.split("ss://x@" + hostport + if (query.isNotEmpty()) "?$query" else "")
        val ob = JSONObject().put("type", "shadowsocks").put("server", u.host).put("server_port", u.port)
            .put("method", plain.substring(0, c)).put("password", plain.substring(c + 1))
        u.q("plugin")?.let { p ->
            val sc = p.indexOf(';')
            ob.put("plugin", if (sc >= 0) p.substring(0, sc) else p)
            if (sc >= 0) ob.put("plugin_opts", p.substring(sc + 1))
        }
        return finish(name, u.host, u.port, "Shadowsocks", ob, null)
    }

    private fun hysteria2(line: String): Server {
        val u = Url.split(line)
        val port = if (u.port == 0) 443 else u.port
        val ob = JSONObject().put("type", "hysteria2").put("server", u.host).put("server_port", port).put("password", u.user)
        val ranges = ((if (u.portRaw.contains(',') || u.portRaw.contains('-')) u.portRaw else "") + "," + (u.q("mport") ?: ""))
            .split(',').filter { it.contains('-') }.map { it.replace('-', ':') }
        if (ranges.isNotEmpty()) ob.put("server_ports", arr(ranges))
        if (u.q("obfs") == "salamander") ob.put("obfs", JSONObject().put("type", "salamander").put("password", u.q("obfs-password") ?: ""))
        val tls = JSONObject().put("enabled", true).put("server_name", u.q("sni") ?: u.host).put("alpn", arr(listOf("h3")))
        if (u.q("insecure") in listOf("1", "true")) tls.put("insecure", true)
        ob.put("tls", tls)
        return finish(u.name, u.host, port, "Hysteria2", ob, null)
    }

    private fun hysteria1(line: String): Server {
        val u = Url.split(line)
        val port = if (u.port == 0) 443 else u.port
        val up = (u.q("upmbps") ?: u.q("up"))?.toIntOrNull() ?: 0
        val down = (u.q("downmbps") ?: u.q("down"))?.toIntOrNull() ?: 0
        val ob = JSONObject().put("type", "hysteria").put("server", u.host).put("server_port", port)
            .put("up_mbps", if (up > 0) up else 50).put("down_mbps", if (down > 0) down else 100)
        (u.q("auth") ?: u.user.ifEmpty { null })?.let { ob.put("auth_str", it) }
        (u.q("obfsParam") ?: u.q("obfs-password"))?.let { ob.put("obfs", it) }
        val tls = JSONObject().put("enabled", true).put("server_name", u.q("peer") ?: u.q("sni") ?: u.host)
            .put("alpn", arr((u.q("alpn") ?: "hysteria").split(",")))
        if (u.q("insecure") in listOf("1", "true")) tls.put("insecure", true)
        ob.put("tls", tls)
        val unsup = if ((u.q("protocol") ?: "udp") == "udp") null else "Hysteria с faketcp/wechat-video не поддерживается"
        return finish(u.name, u.host, port, "Hysteria", ob, unsup)
    }

    private fun tuic(line: String): Server {
        val u = Url.split(line)
        val c = u.user.indexOf(':')
        val ob = JSONObject().put("type", "tuic").put("server", u.host).put("server_port", u.port)
            .put("uuid", if (c >= 0) u.user.substring(0, c) else u.user)
            .put("password", if (c >= 0) u.user.substring(c + 1) else (u.q("password") ?: ""))
            .put("congestion_control", u.q("congestion_control") ?: "bbr").put("udp_relay_mode", u.q("udp_relay_mode") ?: "native")
        val tls = JSONObject().put("enabled", true).put("server_name", u.q("sni") ?: u.host).put("alpn", arr((u.q("alpn") ?: "h3").split(",")))
        if (u.q("allow_insecure") in listOf("1", "true") || u.q("insecure") in listOf("1", "true")) tls.put("insecure", true)
        ob.put("tls", tls)
        return finish(u.name, u.host, u.port, "TUIC", ob, null)
    }

    private fun wireGuard(line: String): Server {
        val u = Url.split(line)
        return wireGuardServer(u.name, u.host, u.port, u.user, u.q("publickey") ?: u.q("peer_public_key") ?: u.q("pbk") ?: "",
            u.q("presharedkey") ?: u.q("psk"), u.q("address") ?: u.q("ip") ?: "10.0.0.2/32", u.q("reserved"), u.q("mtu"), null)
    }

    fun wireGuardServer(name: String, host: String, port: Int, privateKey: String, publicKey: String, psk: String?,
                        addresses: String, reserved: String?, mtu: String?, unsupported: String?): Server {
        val addr = addresses.split(",").map { it.trim() }.filter { it.isNotEmpty() }.map { if (it.contains('/')) it else it + if (it.contains(':')) "/128" else "/32" }
        val peer = JSONObject().put("address", host).put("port", port).put("public_key", publicKey)
            .put("allowed_ips", arr(listOf("0.0.0.0/0", "::/0"))).put("persistent_keepalive_interval", 25)
        if (!psk.isNullOrEmpty()) peer.put("pre_shared_key", psk)
        reserved?.split(",")?.map { it.trim().toIntOrNull() ?: -1 }?.takeIf { it.size == 3 && it.all { b -> b in 0..255 } }?.let { peer.put("reserved", JSONArray(it)) }
        val ob = JSONObject().put("type", "wireguard").put("address", arr(addr)).put("private_key", privateKey)
            .put("peers", JSONArray().put(peer)).put("mtu", mtu?.toIntOrNull()?.takeIf { it > 0 } ?: 1408)
        return finish(name, host, port, "WireGuard", ob, unsupported)
    }

    private fun socks(line: String): Server {
        val u = Url.split(line)
        val ob = JSONObject().put("type", "socks").put("server", u.host).put("server_port", u.port).put("version", "5")
        var cred = u.user
        if (cred.isNotEmpty() && !cred.contains(':')) b64(cred)?.takeIf { it.contains(':') }?.let { cred = it }
        if (cred.contains(':')) { val c = cred.indexOf(':'); ob.put("username", cred.substring(0, c)).put("password", cred.substring(c + 1)) }
        return finish(u.name, u.host, u.port, "SOCKS5", ob, null)
    }

    private fun anyTls(line: String): Server {
        val u = Url.split(line)
        val tls = JSONObject().put("enabled", true).put("server_name", u.q("sni") ?: u.host)
        if (u.q("insecure") in listOf("1", "true")) tls.put("insecure", true)
        u.q("fp")?.let { tls.put("utls", JSONObject().put("enabled", true).put("fingerprint", it)) }
        val ob = JSONObject().put("type", "anytls").put("server", u.host).put("server_port", u.port).put("password", u.user).put("tls", tls)
        return finish(u.name, u.host, u.port, "AnyTLS", ob, null)
    }

    /** Файл WireGuard (.conf). Конфиги AmneziaWG (Jc, S1, H1…) распознаём и честно помечаем. */
    fun parseWireGuardConf(text: String, name: String): Server? {
        var sec = ""
        val iface = HashMap<String, String>()
        val peer = HashMap<String, String>()
        for (raw in text.lines()) {
            val l = raw.trim()
            if (l.startsWith("#") || l.isEmpty()) continue
            if (l.startsWith("[")) { sec = l.trim('[', ']').lowercase(); continue }
            val eq = l.indexOf('=').takeIf { it >= 0 } ?: continue
            val k = l.substring(0, eq).trim().lowercase(); val v = l.substring(eq + 1).trim()
            if (sec == "interface") iface[k] = v else if (sec == "peer" && !peer.containsKey(k)) peer[k] = v
        }
        val pk = iface["privatekey"] ?: return null
        val pub = peer["publickey"] ?: return null
        val ep = peer["endpoint"] ?: return null
        val c = ep.lastIndexOf(':')
        val amnezia = listOf("jc", "jmin", "jmax", "s1", "s2", "h1", "h2", "h3", "h4").any { iface.containsKey(it) }
        val s = wireGuardServer(name, ep.substring(0, c).trim('[', ']'), ep.substring(c + 1).toIntOrNull() ?: 0, pk, pub, peer["presharedkey"],
            iface["address"] ?: "10.0.0.2/32", null, iface["mtu"],
            if (amnezia) "AmneziaWG работает только в клиенте Amnezia: ядро sing-box не умеет его маскировку" else null)
        if (amnezia) s.protocol = "AmneziaWG"
        return s
    }

    // ---------- общие части ----------

    private fun tls(u: Url, sec: String, host: String): JSONObject? {
        if (sec !in listOf("tls", "reality", "xtls")) return null
        val t = JSONObject().put("enabled", true)
        t.put("server_name", (u.q("sni") ?: u.q("peer") ?: u.q("host") ?: host).split(",")[0])
        if (u.q("allowInsecure") in listOf("1", "true") || u.q("insecure") in listOf("1", "true")) t.put("insecure", true)
        u.q("alpn")?.let { a -> t.put("alpn", arr(a.split(",").map { it.trim() }.filter { it.isNotEmpty() })) }
        var fp = u.q("fp")
        if (sec == "reality" && fp == null) fp = "chrome"
        fp?.let { t.put("utls", JSONObject().put("enabled", true).put("fingerprint", it)) }
        if (sec == "reality") t.put("reality", JSONObject().put("enabled", true).put("public_key", u.q("pbk") ?: "").put("short_id", u.q("sid") ?: ""))
        return t
    }

    private fun transport(net: String, host0: String?, path0: String?, service: String?, headerType: String?): JSONObject? {
        val host = host0?.takeIf { it.isNotBlank() }
        val path = path0?.takeIf { it.isNotBlank() }
        return when (net) {
            "ws" -> {
                val o = JSONObject().put("type", "ws")
                var p = path ?: "/"
                Regex("[?&]ed=(\\d+)").find(p)?.let {
                    o.put("max_early_data", it.groupValues[1].toInt()).put("early_data_header_name", "Sec-WebSocket-Protocol")
                    p = p.replace(Regex("[?&]ed=\\d+"), "").ifEmpty { "/" }
                }
                o.put("path", p)
                host?.let { o.put("headers", JSONObject().put("Host", it)) }
                o
            }
            "grpc" -> JSONObject().put("type", "grpc").put("service_name", service?.takeIf { it.isNotBlank() } ?: path ?: "")
            "http", "h2" -> JSONObject().put("type", "http").also { o -> host?.let { o.put("host", arr(it.split(",").map { x -> x.trim() })) }; path?.let { o.put("path", it) } }
            "httpupgrade" -> JSONObject().put("type", "httpupgrade").put("path", path ?: "/").also { o -> host?.let { o.put("host", it) } }
            "tcp", "raw" -> if (headerType == "http") JSONObject().put("type", "http").also { o -> host?.let { o.put("host", arr(it.split(",").map { x -> x.trim() })) }; path?.let { o.put("path", it) } } else null
            else -> null
        }
    }

    private fun transportUnsupported(net: String): String? = when (net) {
        "tcp", "raw", "ws", "grpc", "http", "h2", "httpupgrade" -> null
        "xhttp", "splithttp" -> "XHTTP не поддерживается ядром sing-box"
        else -> "Транспорт $net не поддерживается"
    }

    private fun label(proto: String, sec: String, net: String): String {
        val parts = mutableListOf(proto)
        if (sec == "reality") parts += "Reality"
        if (net !in listOf("tcp", "raw")) parts += when (net) { "ws" -> "WS"; "grpc" -> "gRPC"; "httpupgrade" -> "HTTPUpgrade"; "xhttp" -> "XHTTP"; else -> net.uppercase() }
        if (sec == "tls") parts += "TLS"
        return parts.joinToString(" · ")
    }

    private fun finish(name0: String, host: String, port: Int, label: String, ob: JSONObject, unsupported: String?): Server {
        require(host.isNotBlank() && port in 1..65535) { "нет адреса или порта" }
        val name = if (name0.isBlank()) "$host:$port" else name0.trim()
        val type = ob.getString("type")
        return Server(tag = "s" + hash("$type|$host|$port|$name"), name = name, protocol = label, host = host, port = port,
            country = Countries.detect(name), unsupported = unsupported, outboundJson = ob.toString())
    }

    fun hash(s: String): String = MessageDigest.getInstance("SHA-1").digest(s.toByteArray()).joinToString("") { "%02x".format(it) }.substring(0, 10)

    fun arr(items: Iterable<String>): JSONArray = JSONArray().also { a -> items.forEach { a.put(it) } }

    private fun dec(s: String): String = runCatching { URLDecoder.decode(s.replace("+", "%2B"), "UTF-8") }.getOrDefault(s)

    /** Обычный и URL-safe base64, без паддинга тоже. null, если это не base64. */
    fun b64(s0: String): String? {
        var s = s0.trim().replace("\r", "").replace("\n", "").replace(" ", "").replace('-', '+').replace('_', '/')
        if (s.isEmpty()) return null
        s = s.padEnd(s.length + (4 - s.length % 4) % 4, '=')
        return try { String(Base64.decode(s, Base64.DEFAULT), Charsets.UTF_8) } catch (e: Exception) { null }
    }

    /** Разбор scheme://user@host:port?query#name без потерь (java.net.URI портит такие строки). */
    class Url {
        var user = ""; var host = ""; var portRaw = ""; var name = ""; var port = 0
        val query = HashMap<String, String>()

        fun q(key: String): String? = query.entries.firstOrNull { it.key.equals(key, true) }?.value?.takeIf { it.isNotEmpty() }

        companion object {
            fun split(s: String): Url {
                val u = Url()
                var rest = s.substring(s.indexOf("://") + 3)
                rest.indexOf('#').takeIf { it >= 0 }?.let { u.name = dec(rest.substring(it + 1)); rest = rest.substring(0, it) }
                rest.indexOf('?').takeIf { it >= 0 }?.let { qm ->
                    for (pair in rest.substring(qm + 1).split('&').filter { it.isNotEmpty() }) {
                        val eq = pair.indexOf('=')
                        val k = if (eq >= 0) pair.substring(0, eq) else pair
                        val v = if (eq >= 0) pair.substring(eq + 1) else ""
                        u.query[dec(k)] = dec(v)
                    }
                    rest = rest.substring(0, qm)
                }
                rest = rest.trimEnd('/')
                rest.lastIndexOf('@').takeIf { it >= 0 }?.let { u.user = dec(rest.substring(0, it)); rest = rest.substring(it + 1) }
                if (rest.startsWith("[")) {
                    val e = rest.indexOf(']')
                    u.host = rest.substring(1, e)
                    val after = rest.substring(e + 1)
                    if (after.startsWith(":")) u.portRaw = after.substring(1)
                } else {
                    val c = rest.lastIndexOf(':')
                    if (c >= 0) { u.host = rest.substring(0, c); u.portRaw = rest.substring(c + 1) } else u.host = rest
                }
                u.port = u.portRaw.takeWhile { it.isDigit() }.toIntOrNull() ?: 0
                return u
            }
        }
    }
}

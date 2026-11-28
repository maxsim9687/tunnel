package space.maxsim.tunnel.core

import org.json.JSONArray
import org.json.JSONObject
import java.net.InetAddress

/**
 * Конфиг sing-box (1.12+) для Android: TUN через VpnService, группа выбора, авто-выбор по пингу,
 * DNS через туннель и «РФ напрямую». Как ConfigBuilder.cs, но без process_name: трафик самого
 * приложения (и запущенного им Xray) исключается из VPN целиком — см. TunnelVpnService.
 */
object ConfigBuilder {
    const val TEST_URL = "https://www.gstatic.com/generate_204"
    private const val GEOSITE_RU = "https://raw.githubusercontent.com/SagerNet/sing-geosite/rule-set/geosite-category-ru.srs"
    private const val GEOIP_RU = "https://raw.githubusercontent.com/SagerNet/sing-geoip/rule-set/geoip-ru.srs"

    private fun arr(items: Iterable<String>) = LinkParser.arr(items)

    fun build(s: Settings, all: List<Server>, clashPort: Int, secret: String, xrayPorts: Map<String, Int>): String {
        val servers = all.filter { if (it.xrayJson != null) xrayPorts.containsKey(it.tag) else it.outboundJson.isNotEmpty() }
        val tags = servers.map { it.tag }
        val selected = if (s.selected in tags) s.selected else "auto"
        val outbounds = JSONArray()
            .put(JSONObject().put("type", "selector").put("tag", "proxy").put("outbounds", arr(listOf("auto") + tags)).put("default", selected).put("interrupt_exist_connections", true))
            .put(JSONObject().put("type", "urltest").put("tag", "auto").put("outbounds", arr(tags)).put("url", TEST_URL).put("interval", "5m").put("tolerance", 50))
        val endpoints = JSONArray()
        for (srv in servers) {
            val xp = xrayPorts[srv.tag]
            val o = if (srv.xrayJson != null && xp != null) JSONObject().put("type", "socks").put("server", "127.0.0.1").put("server_port", xp).put("version", "5")
            else JSONObject(srv.outboundJson)
            o.put("tag", srv.tag)
            if (o.optString("type") == "wireguard") endpoints.put(o) else outbounds.put(o)
        }
        outbounds.put(JSONObject().put("type", "direct").put("tag", "direct"))

        val inbound = JSONObject().put("type", "tun").put("tag", "tun-in").put("address", arr(listOf("172.19.0.1/30")))
            .put("mtu", 9000).put("auto_route", true).put("strict_route", true).put("stack", "mixed")

        val dnsRules = JSONArray()
        val serverDomains = servers.map { it.host }.filter { !isIp(it) }.distinct()
        if (serverDomains.isNotEmpty()) dnsRules.put(JSONObject().put("domain", arr(serverDomains)).put("server", "dns-direct"))
        val routeRules = JSONArray()
            .put(JSONObject().put("action", "sniff"))
            .put(JSONObject().put("protocol", "dns").put("action", "hijack-dns"))
            .put(JSONObject().put("ip_is_private", true).put("outbound", "direct"))
        val ruleSets = JSONArray()
        if (s.bypassRu) {
            val ru = listOf("ru", "su", "xn--p1ai", "xn--d1acj3b")
            dnsRules.put(JSONObject().put("domain_suffix", arr(ru)).put("server", "dns-direct"))
            dnsRules.put(JSONObject().put("rule_set", arr(listOf("geosite-ru"))).put("server", "dns-direct"))
            routeRules.put(JSONObject().put("domain_suffix", arr(ru)).put("outbound", "direct"))
            routeRules.put(JSONObject().put("rule_set", arr(listOf("geosite-ru", "geoip-ru"))).put("outbound", "direct"))
            ruleSets.put(ruleSet("geosite-ru", GEOSITE_RU)).put(ruleSet("geoip-ru", GEOIP_RU))
        }
        val route = JSONObject().put("rules", routeRules).put("final", "proxy").put("auto_detect_interface", true).put("default_domain_resolver", "dns-direct")
        if (ruleSets.length() > 0) route.put("rule_set", ruleSets)

        return JSONObject()
            .put("log", JSONObject().put("level", "info").put("timestamp", false))
            .put("dns", JSONObject()
                .put("servers", JSONArray()
                    .put(JSONObject().put("type", "https").put("tag", "dns-remote").put("server", s.remoteDns).put("detour", "proxy"))
                    .put(JSONObject().put("type", "udp").put("tag", "dns-direct").put("server", s.directDns)))
                .put("rules", dnsRules).put("final", "dns-remote").put("strategy", "ipv4_only"))
            .put("inbounds", JSONArray().put(inbound))
            .put("outbounds", outbounds)
            .put("endpoints", endpoints)
            .put("route", route)
            .put("experimental", JSONObject()
                .put("clash_api", JSONObject().put("external_controller", "127.0.0.1:$clashPort").put("secret", secret))
                .put("cache_file", JSONObject().put("enabled", true).put("path", "cache.db")))
            .toString()
    }

    /** Конфиг Xray: на каждый сервер свой SOCKS-вход. На Android у Xray нет системного DNS — даём свой. */
    fun buildXray(servers: List<Server>, ports: Map<String, Int>, dns: String): String {
        val inbounds = JSONArray(); val outbounds = JSONArray(); val rules = JSONArray()
        var i = 0
        for (srv in servers) {
            val port = ports[srv.tag] ?: continue
            val x = srv.xrayJson ?: continue
            i++
            inbounds.put(JSONObject().put("tag", "in-$i").put("listen", "127.0.0.1").put("port", port).put("protocol", "socks")
                .put("settings", JSONObject().put("auth", "noauth").put("udp", true)))
            val ob = JSONObject(x).put("tag", "out-$i")
            val ss = ob.optJSONObject("streamSettings") ?: JSONObject().also { ob.put("streamSettings", it) }
            val so = ss.optJSONObject("sockopt") ?: JSONObject().also { ss.put("sockopt", it) }
            so.put("domainStrategy", "UseIPv4")
            outbounds.put(ob)
            rules.put(JSONObject().put("type", "field").put("inboundTag", arr(listOf("in-$i"))).put("outboundTag", "out-$i"))
        }
        outbounds.put(JSONObject().put("tag", "direct").put("protocol", "freedom"))
        return JSONObject()
            .put("log", JSONObject().put("loglevel", "warning"))
            .put("dns", JSONObject().put("servers", arr(listOf(dns, "1.1.1.1", "8.8.8.8"))))
            .put("inbounds", inbounds).put("outbounds", outbounds)
            .put("routing", JSONObject().put("rules", rules))
            .toString()
    }

    private fun ruleSet(tag: String, url: String) = JSONObject().put("type", "remote").put("tag", tag).put("format", "binary")
        .put("url", url).put("download_detour", "direct").put("update_interval", "7d")

    private fun isIp(h: String) = h.matches(Regex("^[0-9.]+$")) || h.contains(':')
}

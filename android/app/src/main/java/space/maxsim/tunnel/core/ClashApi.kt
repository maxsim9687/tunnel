package space.maxsim.tunnel.core

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.Proxy
import java.net.URL
import java.net.URLEncoder

/** Управление работающим ядром через его локальный API — как ClashApi.cs. */
class ClashApi(private val port: Int, private val secret: String) {

    private fun open(path: String, method: String = "GET", timeout: Int = 3000): HttpURLConnection {
        val c = URL("http://127.0.0.1:$port/$path").openConnection(Proxy.NO_PROXY) as HttpURLConnection
        c.requestMethod = method
        c.connectTimeout = timeout; c.readTimeout = timeout
        c.setRequestProperty("Authorization", "Bearer $secret")
        return c
    }

    private fun getJson(path: String, timeout: Int = 3000): JSONObject? = try {
        val c = open(path, timeout = timeout)
        try { if (c.responseCode in 200..299) JSONObject(c.inputStream.bufferedReader().readText()) else null } finally { c.disconnect() }
    } catch (e: Exception) { null }

    fun alive(): Boolean = getJson("version", 1000) != null

    fun select(tag: String): Boolean = try {
        val c = open("proxies/proxy", "PUT")
        c.doOutput = true
        c.setRequestProperty("Content-Type", "application/json")
        c.outputStream.use { it.write(JSONObject().put("name", tag).toString().toByteArray()) }
        val ok = c.responseCode in 200..299
        c.disconnect(); ok
    } catch (e: Exception) { false }

    fun delay(tag: String): Int {
        val url = "proxies/${enc(tag)}/delay?timeout=5000&url=${enc(ConfigBuilder.TEST_URL)}"
        return getJson(url, 7000)?.optInt("delay", -1) ?: -1
    }

    fun now(group: String): String? = getJson("proxies/${enc(group)}", 2000)?.optString("now")?.ifEmpty { null }

    fun totals(): Pair<Long, Long>? = getJson("connections", 2000)?.let { it.optLong("uploadTotal") to it.optLong("downloadTotal") }

    /** Поток строк JSON (скорость или журнал), пока не отменят. */
    fun stream(path: String, isActive: () -> Boolean, onLine: (String) -> Unit) {
        while (isActive()) {
            try {
                val c = open(path, timeout = 0)
                c.readTimeout = 0
                c.inputStream.bufferedReader().use { r ->
                    while (isActive()) {
                        val line = r.readLine() ?: break
                        if (line.isNotEmpty()) onLine(line)
                    }
                }
                c.disconnect()
            } catch (e: Exception) { }
            if (isActive()) Thread.sleep(1000)
        }
    }

    private fun enc(s: String) = URLEncoder.encode(s, "UTF-8").replace("+", "%20")
}

package space.maxsim.tunnel

import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import androidx.core.content.FileProvider
import io.nekohasekai.libbox.Libbox
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitAll
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.encodeToString
import org.json.JSONArray
import org.json.JSONObject
import space.maxsim.tunnel.core.AppState
import space.maxsim.tunnel.core.ClashApi
import space.maxsim.tunnel.core.ConfigBuilder
import space.maxsim.tunnel.core.Countries
import space.maxsim.tunnel.core.LinkParser
import space.maxsim.tunnel.core.Server
import space.maxsim.tunnel.core.Store
import space.maxsim.tunnel.core.Subscription
import space.maxsim.tunnel.core.Subscriptions
import java.io.File
import java.net.HttpURLConnection
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.URL
import java.security.MessageDigest
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/**
 * Мозг Android-версии — как Controller.cs: команды интерфейса, подключение через VpnService,
 * подписки, пинг, статистика, журнал, обновления. Состояние уходит интерфейсу в том же виде,
 * что и в Windows-версии, поэтому все пять тем работают без изменений.
 */
class Controller(private val ctx: Context, @Volatile var post: (String) -> Unit) {
    companion object {
        @Volatile var instance: Controller? = null
        val THEMES = setOf("terminal", "route", "glass", "oled", "tiles")
        const val FEED = "https://vpn.maxsim.space/version.json"
    }

    val state: AppState = Store.load(ctx)
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val gate = Mutex()
    private val pings = ConcurrentHashMap<String, Int>()
    private val logs = ArrayList<String>()
    private val pendingLogs = ArrayList<String>()

    var requestVpnPermission: ((Intent, (Boolean) -> Unit) -> Unit)? = null
    var onThemeBg: ((String) -> Unit)? = null
    var isTv = false

    private var status = "off"
    private var error: JSONObject? = null
    private var since = 0L
    private var api: ClashApi? = null
    private var statsJob: Job? = null
    private var autoNow: String? = null
    private var busy = false
    private var pinging = false
    private var uiReady = false
    private var pendingImport: String? = null
    private var up = 0L; private var down = 0L; private var totUp = 0L; private var totDown = 0L
    private var serviceResult: CompletableDeferredString? = null

    private val tunnelActive get() = status == "on" || status == "connecting"

    init {
        instance = this
        TunnelVpnService.listener = { st, msg -> onServiceState(st, msg) }
        scope.launch { while (isActive) { flushLogs(); delay(500) } }
        scope.launch { delay(8000); autoUpdate(true); while (isActive) { delay(10 * 60_000L); autoUpdate(false) } }
        scope.launch { delay(15000); while (isActive) { if (state.settings.autoCheckUpdates) checkUpdate(false); delay(6 * 3600_000L) } }
        if (TunnelVpnService.running) { status = "on"; since = System.currentTimeMillis() }
    }

    // ---------- команды интерфейса ----------

    fun handle(json: String) {
        val m = runCatching { JSONObject(json) }.getOrNull() ?: return
        val s = { k: String -> m.optString(k).takeIf { m.has(k) && !m.isNull(k) } }
        when (m.optString("type")) {
            "init" -> {
                uiReady = true; pushState()
                synchronized(logs) { post(JSONObject().put("type", "log").put("lines", JSONArray(logs)).put("reset", true).toString()) }
                pendingImport?.let { post(JSONObject().put("type", "importAsk").put("text", it).toString()); pendingImport = null }
                if (state.settings.autoConnect && !tunnelActive) scope.launch { connect() }
            }
            "connect" -> scope.launch { connect() }
            "disconnect" -> scope.launch { disconnect() }
            "toggle" -> scope.launch { if (tunnelActive) disconnect() else connect() }
            "select" -> scope.launch { select(s("tag") ?: "auto") }
            "mode" -> pushState() // на Android только режим VPN (весь трафик)
            "addSub" -> scope.launch { addFromText(s("text") ?: "") }
            "updateSub" -> scope.launch { updateSub(s("id")) }
            "updateAll" -> scope.launch { updateAll(false) }
            "removeSub" -> scope.launch { removeSub(s("id")) }
            "useSub" -> scope.launch { useSub(s("id")) }
            "ping" -> scope.launch { pingAll() }
            "setting" -> scope.launch { setSetting(s("key"), m.opt("value")) }
            "themeBg" -> { s("bg")?.let { onThemeBg?.invoke(it) } }
            "paste" -> {
                val cm = ctx.getSystemService(ClipboardManager::class.java)
                val text = cm?.primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(ctx)?.toString() ?: ""
                post(JSONObject().put("type", "clipboard").put("text", text).toString())
            }
            "openUrl" -> s("url")?.let { openUrl(it) }
            "clearError" -> { error = null; if (status == "error") status = "off"; pushState() }
            "checkUpdate" -> scope.launch { checkUpdate(true) }
            "installUpdate" -> scope.launch { installUpdate() }
        }
    }

    fun import(text: String) {
        if (uiReady) post(JSONObject().put("type", "importAsk").put("text", text).toString()) else pendingImport = text
    }

    fun toast(text: String, kind: String = "info") = post(JSONObject().put("type", "toast").put("text", text).put("kind", kind).toString())

    fun log(line: String) {
        val l = SimpleDateFormat("HH:mm:ss", Locale.US).format(Date()) + " " + line
        synchronized(logs) {
            logs += l; if (logs.size > 500) logs.subList(0, logs.size - 500).clear()
            pendingLogs += l
        }
    }

    private fun flushLogs() {
        val lines = synchronized(logs) { if (pendingLogs.isEmpty()) return; ArrayList(pendingLogs).also { pendingLogs.clear() } }
        post(JSONObject().put("type", "log").put("lines", JSONArray(lines)).toString())
    }

    private fun openUrl(url: String) {
        val u = Uri.parse(url)
        if (u.scheme in listOf("https", "http", "tg")) runCatching { ctx.startActivity(Intent(Intent.ACTION_VIEW, u).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }

    private fun save() = Store.save(ctx, state)

    // ---------- подписки ----------

    private fun activeSub(): Subscription? {
        val s = state.subs.firstOrNull { it.id == state.settings.activeSub } ?: state.subs.firstOrNull()
        if (s != null && state.settings.activeSub != s.id) state.settings.activeSub = s.id
        return s
    }

    private fun activeServers(): List<Server> = activeSub()?.servers ?: emptyList()

    private fun selectedFor(sub: Subscription?, tag: String?) =
        if (tag != null && tag != "auto" && sub != null && sub.servers.any { it.tag == tag }) tag else "auto"

    private fun xrayFound() = File(ctx.applicationInfo.nativeLibraryDir, "libxray.so").exists()

    private fun unusable(s: Server): String? = s.unsupported
        ?: (if (s.xrayJson != null && !xrayFound()) "Для этого сервера нужен Xray, его нет для этого устройства" else null)
        ?: (if (s.xrayJson == null && s.outboundJson.isEmpty()) "Неизвестный формат сервера" else null)

    private suspend fun useSub(id: String?) {
        val next = state.subs.firstOrNull { it.id == id }
        val cur = activeSub()
        if (next == null || next == cur) { pushState(); return }
        val st = state.settings
        if (cur != null) st.selectedBySub[cur.id] = st.selected
        st.activeSub = next.id
        st.selected = selectedFor(next, st.selectedBySub[next.id])
        autoNow = null
        save()
        log("подписка: ${next.name}")
        if (tunnelActive) { toast("Переключаюсь на «${next.name}»…"); disconnect(); connect() }
        else { toast("Подписка «${next.name}»: серверов ${next.servers.size}.", "ok"); pushState() }
        pingAll()
    }

    private suspend fun addFromText(text0: String) {
        val text = text0.trim()
        if (text.isEmpty()) { toast("Вставьте ссылку на подписку или ключ.", "error"); return }
        busy = true; pushState()
        try {
            if (text.startsWith("http", true) && !text.contains('\n')) {
                val existing = state.subs.firstOrNull { it.url.equals(text, true) }
                val sub = Subscriptions.fetch(ctx, text, existing, state.settings.sendHwid)
                if (existing == null) {
                    state.subs += sub
                    if (!tunnelActive || state.subs.size == 1) { state.settings.activeSub = sub.id; state.settings.selected = "auto" }
                    else toast("«${sub.name}» добавлена. Переключиться на неё можно в списке подписок.")
                }
                toast("Подписка «${sub.name}» ${if (existing == null) "добавлена" else "обновлена"}: серверов ${sub.servers.size}.", "ok")
            } else {
                val servers = Subscriptions.parseBody(text)
                if (servers.isEmpty()) throw Subscriptions.FetchError("Не получилось разобрать ни одной ссылки. Подходят https://-подписки, ключи vless://, vmess://, trojan://, ss://, hysteria://, hysteria2://, tuic://, wireguard://, socks://, anytls:// и файл WireGuard .conf.")
                var manual = state.subs.firstOrNull { it.url == "" }
                if (manual == null) {
                    manual = Subscription(id = "manual", name = "Мои ключи", updatedAt = System.currentTimeMillis())
                    state.subs += manual
                    if (!tunnelActive || state.subs.size == 1) { state.settings.activeSub = manual.id; state.settings.selected = "auto" }
                }
                servers.forEach { it.subId = manual.id }
                manual.servers.addAll(servers.filter { n -> manual.servers.none { it.tag == n.tag } })
                Subscriptions.dedupe(manual.servers)
                toast("Добавлено ключей: ${servers.size}.", "ok")
            }
            save()
            if (status == "on") toast("Новые серверы появятся после переподключения.")
        } catch (e: Exception) {
            toast(friendly(e), "error")
        } finally { busy = false; pushState() }
        pingAll()
    }

    private fun friendly(e: Exception): String = when (e) {
        is Subscriptions.FetchError -> e.message ?: "Ошибка подписки"
        is java.net.SocketTimeoutException -> "Сервер подписки не ответил вовремя. Проверьте интернет и попробуйте ещё раз."
        is java.net.UnknownHostException, is java.net.ConnectException -> "Не удалось загрузить подписку: нет связи с сервером."
        is org.json.JSONException -> "Подписка пришла в непонятном формате."
        else -> e.message ?: e.toString()
    }

    private suspend fun updateSub(id: String?) {
        val sub = state.subs.firstOrNull { it.id == id && it.url != "" } ?: return
        busy = true; pushState()
        try { Subscriptions.fetch(ctx, sub.url, sub, state.settings.sendHwid); toast("«${sub.name}» обновлена: серверов ${sub.servers.size}.", "ok") }
        catch (e: Exception) { sub.lastError = friendly(e); toast(sub.lastError!!, "error") }
        finally { busy = false; save(); pushState() }
    }

    private suspend fun updateAll(quiet: Boolean) {
        val subs = state.subs.filter { it.url != "" }
        if (subs.isEmpty()) { if (!quiet) toast("Нет подписок для обновления."); return }
        busy = true; pushState()
        var ok = 0
        for (sub in subs) try { Subscriptions.fetch(ctx, sub.url, sub, state.settings.sendHwid); ok++ } catch (e: Exception) { sub.lastError = friendly(e) }
        busy = false; save(); pushState()
        if (!quiet) toast(if (ok == subs.size) "Подписки обновлены." else "Обновлено $ok из ${subs.size}. Ошибка указана у подписки.", if (ok == subs.size) "ok" else "error")
    }

    private fun intervalFor(s: Subscription) = if (state.settings.updateIntervalHours > 0) state.settings.updateIntervalHours else maxOf(1, s.updateHours)

    private suspend fun autoUpdate(onStart: Boolean) {
        if (busy) return
        val st = state.settings
        if (onStart) { if (st.updateOnStart) updateAll(true); return }
        if (!st.autoUpdateSubs) return
        val due = state.subs.any { it.url != "" && (it.updatedAt == 0L || System.currentTimeMillis() - it.updatedAt > intervalFor(it) * 3600_000L) }
        if (due) updateAll(true)
    }

    private fun removeSub(id: String?) {
        val sub = state.subs.firstOrNull { it.id == id } ?: return
        val wasActive = activeSub() == sub
        state.subs.remove(sub)
        state.settings.selectedBySub.remove(sub.id)
        if (wasActive) {
            val next = state.subs.firstOrNull()
            state.settings.activeSub = next?.id ?: ""
            state.settings.selected = selectedFor(next, next?.let { state.settings.selectedBySub[it.id] })
        }
        save()
        toast("«${sub.name}» удалена.")
        if (wasActive && tunnelActive) scope.launch { disconnect(); if (state.subs.isNotEmpty()) connect() } else pushState()
    }

    private suspend fun select(tag0: String) {
        val sub = activeSub()
        val tag = selectedFor(sub, tag0)
        state.settings.selected = tag
        sub?.let { state.settings.selectedBySub[it.id] = tag }
        save()
        if (status == "on") api?.let { if (it.select(tag)) log("выбран сервер: ${activeServers().firstOrNull { s -> s.tag == tag }?.name ?: "Авто"}") }
        pushState()
    }

    private fun setSetting(key: String?, v: Any?) {
        val s = state.settings
        var reconnect = false
        when (key) {
            "theme" -> (v as? String)?.takeIf { it in THEMES }?.let { s.theme = it } ?: return
            "bypassRu" -> { s.bypassRu = v as? Boolean ?: return; reconnect = true }
            "autoConnect" -> s.autoConnect = v as? Boolean ?: return
            "sendHwid" -> s.sendHwid = v as? Boolean ?: return
            "autoUpdateSubs" -> s.autoUpdateSubs = v as? Boolean ?: return
            "updateOnStart" -> s.updateOnStart = v as? Boolean ?: return
            "autoCheckUpdates" -> s.autoCheckUpdates = v as? Boolean ?: return
            "updateIntervalHours" -> s.updateIntervalHours = (v as? Number)?.toInt()?.takeIf { it in listOf(0, 1, 3, 6, 12, 24) } ?: return
            else -> return
        }
        save()
        if (reconnect && status == "on") scope.launch { disconnect(); connect() } else pushState()
    }

    // ---------- подключение ----------

    private class CompletableDeferredString : kotlinx.coroutines.CompletableDeferred<Pair<String, String?>> by kotlinx.coroutines.CompletableDeferred()

    private fun onServiceState(st: String, msg: String?) {
        serviceResult?.complete(st to msg)
        if (st != "started" && status == "on") scope.launch { recover(msg ?: "VPN остановлен") }
    }

    private fun freePort() = ServerSocket(0).use { it.localPort }

    suspend fun connect() {
        gate.withLock {
            if (tunnelActive) return
            val active = activeSub()
            val servers = activeServers().filter { unusable(it) == null }
            if (servers.isEmpty()) {
                fail("noServers", when {
                    activeServers().isNotEmpty() -> "Ни один сервер этой подписки не подходит для этого устройства."
                    active != null -> "В подписке «${active.name}» нет серверов. Обновите её или выберите другую."
                    else -> "Сначала добавьте подписку: ссылку выдаёт Telegram-бот."
                })
                return
            }
            // Разрешение на VPN Android спрашивает один раз.
            val prep = android.net.VpnService.prepare(ctx)
            if (prep != null) {
                val req = requestVpnPermission
                val granted = if (req == null) false else kotlinx.coroutines.suspendCancellableCoroutine<Boolean> { c -> req(prep) { ok -> c.resumeWith(Result.success(ok)) } }
                if (!granted) { fail("needVpn", "Без разрешения на VPN Android не даст подключиться. Нажмите «Подключить» и разрешите."); return }
            }
            status = "connecting"; error = null; pushState()
            try {
                val st = state.settings
                val work = File(ctx.filesDir, "work").apply { mkdirs() }
                val xrayPorts = servers.filter { it.xrayJson != null }.associate { it.tag to freePort() }
                val clashPort = freePort()
                val secret = UUID.randomUUID().toString().replace("-", "")
                File(work, "config.json").writeText(ConfigBuilder.build(st, servers, clashPort, secret, xrayPorts))
                val xf = File(work, "xray.json")
                if (xrayPorts.isNotEmpty()) xf.writeText(ConfigBuilder.buildXray(servers, xrayPorts, st.directDns)) else xf.delete()
                log("запуск: серверов ${servers.size}" + if (xrayPorts.isNotEmpty()) ", через Xray ${xrayPorts.size}" else "")
                val result = CompletableDeferredString()
                serviceResult = result
                ctx.startTunnelService(activeServers().firstOrNull { it.tag == st.selected }?.name ?: "Авто")
                val r = withTimeoutOrNull(30_000) { result.await() }
                serviceResult = null
                if (r == null || r.first != "started") { fail("coreExit", "Не удалось подключиться: ${r?.second ?: "ядро не ответило за 30 секунд"}"); ctx.stopTunnelService(); return }
                val a = ClashApi(clashPort, secret)
                api = a
                var ok = false
                repeat(60) { if (!ok) { if (a.alive()) ok = true else delay(300) } }
                if (!ok) { ctx.stopTunnelService(); fail("coreExit", "Не удалось подключиться: ядро не отвечает"); return }
                since = System.currentTimeMillis(); status = "on"
                up = 0; down = 0; totUp = 0; totDown = 0
                startStats(a)
                pushState()
                scope.launch { pingAll() }
            } catch (e: Exception) {
                ctx.stopTunnelService()
                fail("coreExit", "Не удалось подключиться: ${e.message}")
            }
        }
    }

    suspend fun disconnect() {
        gate.withLock {
            statsJob?.cancel(); statsJob = null
            api = null
            if (TunnelVpnService.running) {
                val result = CompletableDeferredString(); serviceResult = result
                ctx.stopTunnelService()
                withTimeoutOrNull(5000) { result.await() }
                serviceResult = null
            }
            status = "off"; error = null; since = 0; up = 0; down = 0; autoNow = null
            pushState()
        }
    }

    private var recoveries = 0
    private var recoveryWindow = 0L

    /** Связь пропала — тихо переподключаемся до трёх раз за 5 минут, как в Windows-версии. */
    private suspend fun recover(reason: String) {
        if (status != "on") return
        val now = System.currentTimeMillis()
        if (now - recoveryWindow > 5 * 60_000) { recoveries = 0; recoveryWindow = now }
        statsJob?.cancel()
        if (recoveries >= 3) { status = "off"; fail("coreExit", "Связь несколько раз обрывалась, переподключение не помогло: $reason"); return }
        recoveries++
        log("восстановление $recoveries/3: $reason")
        status = "connecting"; pushState()
        delay(1000L * recoveries)
        status = "off"
        connect()
        if (status == "on") toast("Связь восстановлена.", "ok")
    }

    private fun fail(code: String, text: String) {
        status = "error"
        error = JSONObject().put("code", code).put("text", text)
        log("ошибка: $text")
        pushState()
    }

    private fun startStats(a: ClashApi) {
        statsJob?.cancel()
        val job = scope.launch {
            launch { a.stream("traffic", { isActive }) { line -> runCatching { JSONObject(line).let { up = it.optLong("up"); down = it.optLong("down") } } } }
            launch { a.stream("logs?level=info", { isActive }) { line -> runCatching { JSONObject(line).let { log(it.optString("payload")) } } } }
            var n = 0; var dead = 0
            while (isActive) {
                delay(1000)
                val t = a.totals()
                if (t != null) { totUp = t.first; totDown = t.second; dead = 0 }
                else if (++dead >= 6) { launch { recover("ядро перестало отвечать") }; break }
                if (n++ % 5 == 0 && state.settings.selected == "auto") a.now("auto").let { if (it != autoNow) { autoNow = it; pushState() } }
                post(JSONObject().put("type", "stats").put("up", up).put("down", down).put("totalUp", totUp).put("totalDown", totDown).toString())
            }
        }
        statsJob = job
    }

    private suspend fun pingAll() {
        if (pinging) return
        val servers = activeServers().toList()
        if (servers.isEmpty()) return
        pinging = true; pushState()
        val a = if (status == "on") api else null
        val limit = Semaphore(6)
        servers.map { s ->
            scope.async {
                limit.withPermit {
                    pings[s.tag] = if (a != null) a.delay(s.tag) else tcpPing(s.host, s.port)
                    pushState()
                }
            }
        }.awaitAll()
        pinging = false; pushState()
    }

    /** Без подключения — время TCP-соединения с сервером (ICMP на Android обычным приложениям недоступен). */
    private fun tcpPing(host: String, port: Int): Int = try {
        val t = System.nanoTime()
        Socket().use { it.connect(InetSocketAddress(host, port), 2000) }
        ((System.nanoTime() - t) / 1_000_000).toInt()
    } catch (e: Exception) { -1 }

    // ---------- обновление программы ----------

    private var update: JSONObject? = null
    private var updProgress: Double? = null
    private var updChecking = false
    private var updError: String? = null
    private var updCheckedAt = ""

    private fun versionOf(s: String) = s.trimStart('v', 'V').split(".").map { it.toIntOrNull() ?: 0 }.let { (it + listOf(0, 0, 0)).take(3) }
    private fun newer(a: String, b: String): Boolean { val x = versionOf(a); val y = versionOf(b); for (i in 0..2) if (x[i] != y[i]) return x[i] > y[i]; return false }

    private suspend fun checkUpdate(manual: Boolean) {
        if (updChecking || updProgress != null) return
        updChecking = true; updError = null; if (manual) pushState()
        try {
            val c = URL("$FEED?t=${System.currentTimeMillis()}").openConnection() as HttpURLConnection
            c.connectTimeout = 15000; c.readTimeout = 15000
            c.setRequestProperty("User-Agent", "Tunnel-Android/${BuildConfig.VERSION_NAME}")
            val root = JSONObject(c.inputStream.bufferedReader().readText())
            c.disconnect()
            val ver = root.getString("version")
            val apk = root.optJSONObject("android")?.optJSONObject("apk")
            update = if (apk != null && newer(ver, BuildConfig.VERSION_NAME) && Uri.parse(apk.getString("url")).host == "vpn.maxsim.space")
                JSONObject().put("version", ver).put("notes", root.optString("notes")).put("size", apk.optLong("size")).put("url", apk.getString("url")).put("sha256", apk.optString("sha256"))
            else null
            updCheckedAt = SimpleDateFormat("HH:mm", Locale.US).format(Date())
            if (manual) toast(if (update == null) "Установлена последняя версия ${BuildConfig.VERSION_NAME}." else "Доступна версия $ver.", "ok")
        } catch (e: Exception) {
            updError = e.message
            if (manual) toast("Не удалось проверить обновления: ${e.message}", "error")
        } finally { updChecking = false; pushState() }
    }

    /** Скачанный и проверенный APK, который ждёт разрешения на установку (на ТВ его дают в настройках). */
    private var readyApk: File? = null

    private fun sha256(f: File): String {
        val md = MessageDigest.getInstance("SHA-256")
        f.inputStream().use { i -> val b = ByteArray(1 shl 17); while (true) { val n = i.read(b); if (n < 0) break; md.update(b, 0, n) } }
        return md.digest().joinToString("") { "%02x".format(it) }
    }

    /** Экран вернулся (например, из настроек разрешений) — если APK ждёт и разрешение уже есть, ставим сразу. */
    fun onResume() {
        val f = readyApk ?: return
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O || ctx.packageManager.canRequestPackageInstalls()) { readyApk = null; launchInstaller(f) }
    }

    private fun launchInstaller(file: File) {
        val uri = FileProvider.getUriForFile(ctx, "${ctx.packageName}.files", file)
        ctx.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(uri, "application/vnd.android.package-archive")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    private suspend fun installUpdate() {
        val u = update ?: return
        if (updProgress != null) return
        val dir = File(ctx.cacheDir, "updates").apply { mkdirs() }
        val file = File(dir, "Tunnel-${u.getString("version")}.apk")
        val want = u.optString("sha256")
        // Уже скачан и цел — не качаем 130 МБ заново (например, после выдачи разрешения на ТВ).
        if (file.exists() && want.isNotEmpty() && sha256(file) == want) { askInstall(file); return }
        dir.listFiles()?.forEach { if (it != file) it.delete() }
        updProgress = 0.0; pushState()
        try {
            val c = URL(u.getString("url")).openConnection() as HttpURLConnection
            val total = c.contentLengthLong.takeIf { it > 0 } ?: u.optLong("size")
            val md = MessageDigest.getInstance("SHA-256")
            var done = 0L; var last = 0.0
            c.inputStream.use { input -> file.outputStream().use { out ->
                val buf = ByteArray(1 shl 17)
                while (true) {
                    val n = input.read(buf); if (n < 0) break
                    out.write(buf, 0, n); md.update(buf, 0, n); done += n
                    val p = if (total > 0) done.toDouble() / total else 0.0
                    if (p - last >= 0.02) { last = p; updProgress = p; post(JSONObject().put("type", "updProgress").put("p", p).toString()) }
                }
            } }
            val hash = md.digest().joinToString("") { "%02x".format(it) }
            if (want.isNotEmpty() && hash != want) { file.delete(); throw IllegalStateException("Контрольная сумма обновления не совпала — установка отменена.") }
            updProgress = null; pushState()
            askInstall(file)
        } catch (e: Exception) {
            updProgress = null; updError = e.message
            toast("Обновление не удалось: ${e.message}", "error"); pushState()
        }
    }

    /**
     * Установку APK подтверждает пользователь — так устроен Android. Если Tunnel ещё не разрешено
     * ставить приложения, открываем это разрешение; на многих ТВ такого экрана нет — тогда общий
     * экран настроек безопасности или сразу установщик (старые ТВ спросят сами).
     */
    private fun askInstall(file: File) {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && !ctx.packageManager.canRequestPackageInstalls()) {
                readyApk = file
                val pkg = Uri.parse("package:${ctx.packageName}")
                val tries = listOf(
                    Intent(android.provider.Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, pkg),
                    Intent(android.provider.Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES),
                    Intent(android.provider.Settings.ACTION_SECURITY_SETTINGS),
                )
                val opened = tries.any { i -> runCatching { ctx.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess }
                toast(if (opened) "Разрешите Tunnel устанавливать приложения и вернитесь «Назад» — обновление поставится само."
                      else "Разрешите Tunnel устанавливать приложения: Настройки → Приложения → Специальный доступ → Неизвестные приложения. Потом нажмите «Обновить».")
                if (!opened) runCatching { launchInstaller(file) }
                return
            }
            readyApk = null
            launchInstaller(file)
        } catch (e: Exception) {
            toast("Не удалось открыть установку: ${e.message}", "error")
        }
    }

    // ---------- состояние для интерфейса ----------

    fun pushState() {
        val st = state.settings
        val home = Countries.get(Locale.getDefault().country)
        val settingsJson = JSONObject(Store.json.encodeToString(st))
        val servers = JSONArray()
        for (s in activeServers()) {
            val c = Countries.get(s.country)
            servers.put(JSONObject().put("tag", s.tag).put("name", s.name).put("cc", s.country).put("country", c?.name ?: "")
                .put("lon", c?.lon ?: JSONObject.NULL).put("lat", c?.lat ?: JSONObject.NULL).put("proto", s.protocol).put("host", s.host)
                .put("port", s.port).put("subId", s.subId).put("ping", pings[s.tag] ?: JSONObject.NULL)
                .put("unsupported", unusable(s) ?: JSONObject.NULL).put("xray", s.xrayJson != null))
        }
        val subs = JSONArray()
        for (s in state.subs) {
            val next = if (s.url == "" || !st.autoUpdateSubs || s.updatedAt == 0L) 0L else s.updatedAt + intervalFor(s) * 3600_000L
            subs.put(JSONObject().put("id", s.id).put("name", s.name).put("url", s.url).put("manual", s.url == "")
                .put("used", s.upload + s.download).put("total", s.total).put("expire", s.expire).put("updatedAt", s.updatedAt)
                .put("panelHours", s.updateHours).put("nextAt", next).put("count", s.servers.size).put("error", s.lastError ?: JSONObject.NULL)
                .put("support", s.supportUrl ?: JSONObject.NULL).put("web", s.webPage ?: JSONObject.NULL).put("announce", s.announce ?: JSONObject.NULL))
        }
        val o = JSONObject()
            .put("type", "state").put("status", status).put("error", error ?: JSONObject.NULL).put("since", since)
            .put("isAdmin", true).put("runMode", "tun").put("mixedPort", 0).put("busy", busy).put("pinging", pinging)
            .put("autoNow", autoNow ?: JSONObject.NULL)
            .put("cores", JSONObject().put("singBox", runCatching { Libbox.version() }.getOrDefault("")).put("xray", if (xrayFound()) "есть" else JSONObject.NULL)
                .put("singFound", true).put("xrayFound", xrayFound()))
            .put("coreDir", "").put("proxyOnly", false).put("service", JSONObject.NULL)
            .put("platform", "android").put("tv", isTv)
            .put("app", JSONObject().put("version", BuildConfig.VERSION_NAME).put("installed", true).put("checking", updChecking)
                .put("progress", updProgress ?: JSONObject.NULL).put("error", updError ?: JSONObject.NULL).put("checkedAt", updCheckedAt)
                .put("update", update?.let { JSONObject().put("version", it.getString("version")).put("notes", it.optString("notes")).put("size", it.optLong("size")) } ?: JSONObject.NULL))
            .put("settings", settingsJson)
            .put("home", home?.let { JSONObject().put("cc", it.code).put("name", it.name).put("lon", it.lon).put("lat", it.lat) } ?: JSONObject.NULL)
            .put("activeSub", activeSub()?.id ?: "")
            .put("servers", servers).put("subs", subs)
        post(o.toString())
    }
}

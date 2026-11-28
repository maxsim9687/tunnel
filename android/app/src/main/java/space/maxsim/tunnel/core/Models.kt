package space.maxsim.tunnel.core

import android.content.Context
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File

/** Один сервер из подписки или добавленный ключом (как Server в Windows-версии). */
@Serializable
data class Server(
    var tag: String = "",
    var name: String = "",
    var protocol: String = "",
    var host: String = "",
    var port: Int = 0,
    var country: String = "",
    var subId: String = "",
    var unsupported: String? = null,
    var outboundJson: String = "",
    var xrayJson: String? = null,
)

@Serializable
data class Subscription(
    var id: String = "",
    var name: String = "",
    var url: String = "",
    var servers: MutableList<Server> = mutableListOf(),
    var upload: Long = 0,
    var download: Long = 0,
    var total: Long = 0,
    var expire: Long = 0,
    var updatedAt: Long = 0,
    var updateHours: Int = 12,
    var supportUrl: String? = null,
    var webPage: String? = null,
    var announce: String? = null,
    var lastError: String? = null,
)

@Serializable
data class Settings(
    var theme: String = "glass",
    var mode: String = "tun",
    var bypassRu: Boolean = true,
    var autoConnect: Boolean = false,
    var selected: String = "auto",
    var activeSub: String = "",
    var selectedBySub: MutableMap<String, String> = mutableMapOf(),
    var remoteDns: String = "1.1.1.1",
    var directDns: String = "77.88.8.8",
    var sendHwid: Boolean = true,
    var autoUpdateSubs: Boolean = true,
    var updateIntervalHours: Int = 0,
    var updateOnStart: Boolean = true,
    var autoCheckUpdates: Boolean = true,
)

@Serializable
data class AppState(
    var subs: MutableList<Subscription> = mutableListOf(),
    var settings: Settings = Settings(),
)

object Store {
    val json = Json { ignoreUnknownKeys = true; encodeDefaults = true; explicitNulls = false }
    private val lock = Any()

    private fun file(ctx: Context) = File(ctx.filesDir, "state.json")

    fun load(ctx: Context): AppState = try {
        val f = file(ctx)
        if (f.exists()) json.decodeFromString<AppState>(f.readText()) else AppState()
    } catch (e: Exception) {
        // Повреждённый файл не должен ломать запуск: сохраним копию и начнём заново.
        runCatching { file(ctx).copyTo(File(ctx.filesDir, "state.bad.json"), true) }
        AppState()
    }

    fun save(ctx: Context, state: AppState) = synchronized(lock) {
        val tmp = File(ctx.filesDir, "state.json.tmp")
        tmp.writeText(json.encodeToString(state))
        tmp.renameTo(file(ctx))
    }
}

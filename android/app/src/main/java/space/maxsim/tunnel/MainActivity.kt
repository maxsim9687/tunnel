package space.maxsim.tunnel

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.app.Application
import android.app.UiModeManager
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.graphics.Color
import android.os.Build
import android.os.Bundle
import android.view.View
import android.view.WindowManager
import android.webkit.JavascriptInterface
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.webkit.WebViewAssetLoader
import org.json.JSONObject

class TunnelApp : Application()

/**
 * Один экран: тот же интерфейс, что и в Windows-версии (все пять тем), в WebView.
 * Команды интерфейса уходят в Controller, состояние приходит обратно сообщениями.
 * На Android TV включается управление с пульта (стрелки и OK) — см. android.js.
 */
class MainActivity : Activity() {
    private lateinit var web: WebView
    private var rootView: View? = null
    private lateinit var controller: Controller
    private var vpnCallback: ((Boolean) -> Unit)? = null

    private val isTv get() = getSystemService(UiModeManager::class.java)?.currentModeType == Configuration.UI_MODE_TYPE_TELEVISION ||
        packageManager.hasSystemFeature(PackageManager.FEATURE_LEANBACK)

    @SuppressLint("SetJavaScriptEnabled")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS)
        web = WebView(this)
        web.setBackgroundColor(Color.parseColor("#101217"))
        // Android 15 рисует приложение под системными панелями — отступаем на их высоту.
        val root = android.widget.FrameLayout(this)
        root.setBackgroundColor(Color.parseColor("#101217"))
        root.addView(web)
        root.setOnApplyWindowInsetsListener { v, insets ->
            if (Build.VERSION.SDK_INT >= 30) {
                val b = insets.getInsets(android.view.WindowInsets.Type.systemBars() or android.view.WindowInsets.Type.displayCutout())
                v.setPadding(b.left, b.top, b.right, b.bottom)
            } else @Suppress("DEPRECATION") v.setPadding(insets.systemWindowInsetLeft, insets.systemWindowInsetTop, insets.systemWindowInsetRight, insets.systemWindowInsetBottom)
            insets
        }
        setContentView(root)
        rootView = root

        val loader = WebViewAssetLoader.Builder().addPathHandler("/", WebViewAssetLoader.AssetsPathHandler(this)).build()
        web.webViewClient = object : WebViewClient() {
            override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? = loader.shouldInterceptRequest(request.url)
            override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
                // Внешние ссылки — в браузере, а не внутри приложения.
                if (request.url.host != "appassets.androidplatform.net") { startActivity(Intent(Intent.ACTION_VIEW, request.url)); return true }
                return false
            }
        }
        web.settings.apply {
            javaScriptEnabled = true
            domStorageEnabled = true
            allowFileAccess = false
            allowContentAccess = false
            textZoom = 100
        }
        web.isFocusable = true
        web.isFocusableInTouchMode = true

        controller = Controller.instance ?: Controller(applicationContext) { json -> }
        controller.isTv = isTv
        attachController()
        web.addJavascriptInterface(Bridge(), "TunnelHost")
        web.loadUrl("https://appassets.androidplatform.net/www/android.html")

        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 2)
        handleIntent(intent)
    }

    private fun attachController() {
        val c = Controller.instance ?: return
        // Controller живёт дольше экрана (VPN работает в фоне) — каждый раз привязываем к текущему WebView.
        c.post = { json -> runOnUiThread { web.evaluateJavascript("window.__hostMessage($json)", null) } }
        c.requestVpnPermission = { intent, cb -> runOnUiThread { vpnCallback = cb; startActivityForResult(intent, 1) } }
        c.onThemeBg = { hex -> runOnUiThread { runCatching { Color.parseColor(hex) }.getOrNull()?.let { col -> web.setBackgroundColor(col); rootView?.setBackgroundColor(col); window.statusBarColor = col; window.navigationBarColor = col } } }
    }

    override fun onResume() {
        super.onResume()
        // Пульт сразу управляет страницей, а не «рамкой» WebView.
        web.requestFocus()
        // Вернулись из настроек с разрешением на установку — обновление продолжается само.
        controller.onResume()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        handleIntent(intent)
    }

    /** tunnel://add/<ссылка> — открыть с готовой ссылкой на подписку (добавление подтверждает пользователь). */
    private fun handleIntent(intent: Intent?) {
        val data = intent?.data ?: return
        if (data.scheme !in listOf("tunnel", "tonnel")) return
        val s = data.toString()
        val rest = s.substringAfter("://").let { if (it.contains("url=")) it.substringAfter("url=") else it.substringAfter('/', "") }
        val link = runCatching { java.net.URLDecoder.decode(rest, "UTF-8") }.getOrDefault(rest)
        if (link.isNotBlank()) controller.import(link)
    }

    @Deprecated("Deprecated in Java")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode == 1) { vpnCallback?.invoke(resultCode == RESULT_OK); vpnCallback = null }
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        // «Назад» сначала закрывает окно в интерфейсе, потом сворачивает приложение (VPN продолжает работать).
        web.evaluateJavascript("window.__androidBack && window.__androidBack()") { r ->
            if (r != "true") moveTaskToBack(true)
        }
    }

    inner class Bridge {
        @JavascriptInterface
        fun post(json: String) {
            val type = runCatching { JSONObject(json).optString("type") }.getOrDefault("")
            if (type == "win") return // кнопок окна на Android нет
            controller.handle(json)
        }
    }
}

package space.maxsim.tunnel

// Подключение к ядру sing-box (libbox) повторяет официальный клиент sing-box-for-android
// (GPL-3.0, github.com/SagerNet/sing-box-for-android) — поэтому Android-версия Tunnel тоже GPL-3.0.

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.ConnectivityManager
import android.net.IpPrefix
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import android.net.VpnService
import android.os.Build
import android.os.ParcelFileDescriptor
import android.os.Process
import android.system.OsConstants
import io.nekohasekai.libbox.BridgeOptions
import io.nekohasekai.libbox.BridgeSession
import io.nekohasekai.libbox.CommandServer
import io.nekohasekai.libbox.CommandServerHandler
import io.nekohasekai.libbox.ConnectionOwner
import io.nekohasekai.libbox.InterfaceUpdateListener
import io.nekohasekai.libbox.Libbox
import io.nekohasekai.libbox.LocalDNSTransport
import io.nekohasekai.libbox.NeighborUpdateListener
import io.nekohasekai.libbox.NetworkInterfaceIterator
import io.nekohasekai.libbox.OverrideOptions
import io.nekohasekai.libbox.PlatformInterface
import io.nekohasekai.libbox.PlatformUser
import io.nekohasekai.libbox.SetupOptions
import io.nekohasekai.libbox.ShellSession
import io.nekohasekai.libbox.StringIterator
import io.nekohasekai.libbox.SystemProxyStatus
import io.nekohasekai.libbox.TunOptions
import io.nekohasekai.libbox.WIFIState
import java.io.File
import java.net.InetAddress
import java.net.NetworkInterface
import io.nekohasekai.libbox.NetworkInterface as BoxInterface
import io.nekohasekai.libbox.Notification as BoxNotification

class TunnelVpnService : VpnService(), PlatformInterface, CommandServerHandler {

    companion object {
        const val ACTION_START = "space.maxsim.tunnel.START"
        const val ACTION_STOP = "space.maxsim.tunnel.STOP"
        private const val CHANNEL = "vpn"
        private var libboxReady = false

        /** Состояние для Controller: started / stopped / error. */
        @Volatile var listener: ((state: String, message: String?) -> Unit)? = null
        @Volatile var running = false
    }

    private var commandServer: CommandServer? = null
    private var tunFd: ParcelFileDescriptor? = null
    private var xray: java.lang.Process? = null
    private var networkCallback: ConnectivityManager.NetworkCallback? = null
    private val connectivity by lazy { getSystemService(ConnectivityManager::class.java) }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP -> stopTunnel(null)
            else -> {
                startForegroundCompat(intent?.getStringExtra("title") ?: "Подключение…")
                Thread { startTunnel(intent?.getStringExtra("server") ?: "") }.start()
            }
        }
        return START_NOT_STICKY
    }

    private fun setupLibbox() {
        if (libboxReady) return
        val work = File(filesDir, "work").apply { mkdirs() }
        Libbox.setup(SetupOptions().also {
            it.basePath = filesDir.absolutePath
            it.workingPath = work.absolutePath
            it.tempPath = cacheDir.absolutePath
            it.fixAndroidStack = Build.VERSION.SDK_INT in Build.VERSION_CODES.N..Build.VERSION_CODES.N_MR1 || Build.VERSION.SDK_INT >= Build.VERSION_CODES.P
            it.commandServerListenPort = 0
            it.logMaxLines = 3000
            it.crashReportSource = "Tunnel"
            it.appVersion = BuildConfig.VERSION_NAME
            it.appMarketingVersion = BuildConfig.VERSION_NAME
        })
        Libbox.setLocale("ru-RU")
        libboxReady = true
    }

    private fun startTunnel(serverName: String) {
        try {
            val work = File(filesDir, "work")
            val config = File(work, "config.json").readText()
            val xrayCfg = File(work, "xray.json").takeIf { it.exists() }
            setupLibbox()
            // Xray — для XHTTP-серверов: отдельный процесс, слушает только 127.0.0.1.
            if (xrayCfg != null) startXray(xrayCfg)
            val server = CommandServer(this, this)
            server.start()
            commandServer = server
            startNetworkMonitor()
            // Трафик самого приложения (и Xray) идёт мимо туннеля, иначе VPN завернул бы сам себя.
            server.startOrReloadService(config, OverrideOptions().also {
                it.autoRedirect = false
                it.excludePackage = StringArray(listOf(packageName).iterator())
            })
            running = true
            notify(if (serverName.isNotEmpty()) "Подключено · $serverName" else "Подключено")
            listener?.invoke("started", null)
        } catch (e: Exception) {
            stopTunnel(e.message ?: e.toString())
        }
    }

    private fun startXray(cfg: File) {
        val bin = File(applicationInfo.nativeLibraryDir, "libxray.so")
        if (!bin.exists()) throw IllegalStateException("в приложении нет Xray для этого устройства")
        val pb = ProcessBuilder(bin.absolutePath, "run", "-c", cfg.absolutePath)
            .directory(cfg.parentFile).redirectErrorStream(true)
        pb.environment()["XRAY_LOCATION_ASSET"] = filesDir.absolutePath
        val p = pb.start()
        xray = p
        Thread {
            runCatching { p.inputStream.bufferedReader().forEachLine { Controller.instance?.log("xray: $it") } }
        }.start()
    }

    private fun stopTunnel(error: String?) {
        running = false
        runCatching { commandServer?.closeService() }
        runCatching { commandServer?.close() }
        commandServer = null
        stopNetworkMonitor()
        runCatching { tunFd?.close() }
        tunFd = null
        runCatching { xray?.destroy() }
        xray = null
        listener?.invoke(if (error == null) "stopped" else "error", error)
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    override fun onRevoke() = stopTunnel("Android отключил VPN: другое VPN-приложение или настройки системы.")

    override fun onDestroy() {
        if (running) stopTunnel(null)
        super.onDestroy()
    }

    // ---------- уведомление ----------

    private fun buildNotification(text: String): Notification {
        val nm = getSystemService(NotificationManager::class.java)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O)
            nm.createNotificationChannel(NotificationChannel(CHANNEL, "VPN", NotificationManager.IMPORTANCE_LOW))
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val stop = PendingIntent.getService(this, 1, Intent(this, TunnelVpnService::class.java).setAction(ACTION_STOP), PendingIntent.FLAG_IMMUTABLE)
        val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) Notification.Builder(this, CHANNEL) else @Suppress("DEPRECATION") Notification.Builder(this)
        return b.setSmallIcon(R.drawable.ic_stat).setContentTitle("Tunnel").setContentText(text)
            .setContentIntent(open).setOngoing(true)
            .addAction(Notification.Action.Builder(null, "Отключить", stop).build())
            .build()
    }

    private fun startForegroundCompat(text: String) {
        val n = buildNotification(text)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        else startForeground(1, n)
    }

    private fun notify(text: String) = getSystemService(NotificationManager::class.java).notify(1, buildNotification(text))

    // ---------- сеть: какой интерфейс сейчас основной ----------

    @Volatile private var interfaceListener: InterfaceUpdateListener? = null

    private fun startNetworkMonitor() {
        val cb = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) = report(network)
            override fun onLinkPropertiesChanged(network: Network, lp: LinkProperties) = report(network)
            override fun onCapabilitiesChanged(network: Network, nc: NetworkCapabilities) = report(network)
        }
        networkCallback = cb
        val request = NetworkRequest.Builder()
            .addCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
            .addCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN).build()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) connectivity.requestNetwork(request, cb)
        else connectivity.registerNetworkCallback(request, cb)
    }

    private fun stopNetworkMonitor() {
        networkCallback?.let { runCatching { connectivity.unregisterNetworkCallback(it) } }
        networkCallback = null
    }

    private fun report(network: Network) {
        val l = interfaceListener ?: return
        val name = connectivity.getLinkProperties(network)?.interfaceName ?: return
        val index = runCatching { NetworkInterface.getByName(name)?.index ?: -1 }.getOrDefault(-1)
        val caps = connectivity.getNetworkCapabilities(network)
        val metered = caps?.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED) == false
        runCatching { l.updateDefaultInterface(name, index, metered, false) }
    }

    // ---------- PlatformInterface (sing-box 1.14) ----------

    override fun localDNSTransport(): LocalDNSTransport? = null
    override fun usePlatformAutoDetectInterfaceControl(): Boolean = true
    override fun autoDetectInterfaceControl(fd: Int) { protect(fd) }

    override fun openTun(options: TunOptions): Int {
        if (prepare(this) != null) error("нет разрешения на VPN")
        val b = Builder().setSession("Tunnel").setMtu(options.mtu)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) b.setMetered(false)
        options.inet4Address.let { while (it.hasNext()) { val a = it.next(); b.addAddress(a.address(), a.prefix()) } }
        options.inet6Address.let { while (it.hasNext()) { val a = it.next(); b.addAddress(a.address(), a.prefix()) } }
        if (options.dnsMode.value != Libbox.DNSModeDisabled) {
            val dns = options.dnsServerAddress
            while (dns.hasNext()) b.addDnsServer(dns.next())
        }
        if (options.autoRoute) {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                val r4 = options.inet4RouteAddress
                if (r4.hasNext()) while (r4.hasNext()) { val a = r4.next(); b.addRoute(IpPrefix(InetAddress.getByName(a.address()), a.prefix())) }
                else if (options.inet4Address.hasNext()) b.addRoute("0.0.0.0", 0)
                val r6 = options.inet6RouteAddress
                if (r6.hasNext()) while (r6.hasNext()) { val a = r6.next(); b.addRoute(IpPrefix(InetAddress.getByName(a.address()), a.prefix())) }
                else if (options.inet6Address.hasNext()) b.addRoute("::", 0)
                options.inet4RouteExcludeAddress.let { while (it.hasNext()) { val a = it.next(); b.excludeRoute(IpPrefix(InetAddress.getByName(a.address()), a.prefix())) } }
                options.inet6RouteExcludeAddress.let { while (it.hasNext()) { val a = it.next(); b.excludeRoute(IpPrefix(InetAddress.getByName(a.address()), a.prefix())) } }
            } else {
                options.inet4RouteRange.let { while (it.hasNext()) { val a = it.next(); b.addRoute(a.address(), a.prefix()) } }
                options.inet6RouteRange.let { while (it.hasNext()) { val a = it.next(); b.addRoute(a.address(), a.prefix()) } }
            }
            options.includePackage.let { while (it.hasNext()) runCatching { b.addAllowedApplication(it.next()) } }
            options.excludePackage.let { while (it.hasNext()) runCatching { b.addDisallowedApplication(it.next()) } }
        }
        val pfd = b.establish() ?: error("Android не дал открыть VPN: приложение не подготовлено или разрешение отозвано")
        tunFd = pfd
        return pfd.fd
    }

    override fun findConnectionOwner(ipProtocol: Int, sourceAddress: String, sourcePort: Int, destinationAddress: String, destinationPort: Int): ConnectionOwner {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) error("android: connection owner not supported")
        val uid = connectivity.getConnectionOwnerUid(ipProtocol, java.net.InetSocketAddress(sourceAddress, sourcePort), java.net.InetSocketAddress(destinationAddress, destinationPort))
        if (uid == Process.INVALID_UID) error("android: connection owner not found")
        val owner = ConnectionOwner()
        owner.userId = uid
        val pkgs = packageManager.getPackagesForUid(uid)?.toList().orEmpty()
        owner.userName = pkgs.firstOrNull() ?: ""
        owner.setAndroidPackageNames(StringArray(pkgs.iterator()))
        return owner
    }

    override fun startDefaultInterfaceMonitor(listener: InterfaceUpdateListener) {
        interfaceListener = listener
        connectivity.activeNetwork?.let { report(it) }
    }

    override fun closeDefaultInterfaceMonitor(listener: InterfaceUpdateListener) { interfaceListener = null }

    override fun getInterfaces(): NetworkInterfaceIterator {
        val system = NetworkInterface.getNetworkInterfaces()?.toList().orEmpty()
        val list = mutableListOf<BoxInterface>()
        for (network in connectivity.allNetworks) {
            val lp = connectivity.getLinkProperties(network) ?: continue
            val nc = connectivity.getNetworkCapabilities(network) ?: continue
            val ni = system.find { it.name == lp.interfaceName } ?: continue
            val bi = BoxInterface()
            bi.name = lp.interfaceName
            bi.index = ni.index
            runCatching { bi.mtu = ni.mtu }
            bi.dnsServer = StringArray(lp.dnsServers.mapNotNull { it.hostAddress }.iterator())
            bi.gateway = StringArray(lp.routes.filter { it.destination.prefixLength == 0 }.mapNotNull { it.gateway?.hostAddress }.iterator())
            bi.addresses = StringArray(ni.interfaceAddresses.map { "${it.address.hostAddress?.substringBefore('%')}/${it.networkPrefixLength}" }.iterator())
            bi.type = when {
                nc.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> Libbox.InterfaceTypeWIFI
                nc.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> Libbox.InterfaceTypeCellular
                nc.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> Libbox.InterfaceTypeEthernet
                else -> Libbox.InterfaceTypeOther
            }
            var f = 0
            if (nc.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)) f = OsConstants.IFF_UP or OsConstants.IFF_RUNNING
            if (ni.isLoopback) f = f or OsConstants.IFF_LOOPBACK
            if (ni.isPointToPoint) f = f or OsConstants.IFF_POINTOPOINT
            if (ni.supportsMulticast()) f = f or OsConstants.IFF_MULTICAST
            bi.flags = f
            bi.metered = !nc.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED)
            list += bi
        }
        val it = list.iterator()
        return object : NetworkInterfaceIterator {
            override fun hasNext() = it.hasNext()
            override fun next(): BoxInterface = it.next()
        }
    }

    override fun underNetworkExtension(): Boolean = false
    override fun includeAllNetworks(): Boolean = false
    override fun readWIFIState(): WIFIState? = null
    override fun clearDNSCache() {}
    override fun sendNotification(notification: BoxNotification) {}
    override fun cancelNotification(identifier: String, typeID: Int) {}
    override fun startNeighborMonitor(listener: NeighborUpdateListener?) {}
    override fun closeNeighborMonitor(listener: NeighborUpdateListener?) {}
    override fun registerMyInterface(name: String?) {}
    override fun usePlatformShell(): Boolean = false
    override fun checkPlatformShell() { error("not supported") }
    override fun openShellSession(user: PlatformUser?, command: String?, environ: StringIterator?, term: String?, rows: Int, cols: Int): ShellSession = error("not supported")
    override fun lookupUser(username: String?): PlatformUser = error("not supported")
    override fun lookupSFTPServer(): String = error("not supported")
    override fun readSystemSSHHostKey(): String = error("not supported")
    override fun tailscaleHostname(): String = Build.MODEL
    override fun usePlatformBridge(): Boolean = false
    override fun createBridge(options: BridgeOptions?): BridgeSession = error("not supported")

    // ---------- CommandServerHandler ----------

    override fun serviceStop() = stopTunnel(null)
    override fun serviceReload() {}
    override fun getSystemProxyStatus(): SystemProxyStatus = SystemProxyStatus()
    override fun setSystemProxyEnabled(isEnabled: Boolean) {}
    override fun triggerNativeCrash() {}
    override fun writeDebugMessage(message: String?) { message?.let { Controller.instance?.log(it) } }
    override fun connectSSHAgent(): Int = -1

    class StringArray(private val it: Iterator<String>) : StringIterator {
        override fun len(): Int = 0
        override fun hasNext(): Boolean = it.hasNext()
        override fun next(): String = it.next()
    }
}

fun Context.startTunnelService(serverName: String) {
    val i = Intent(this, TunnelVpnService::class.java).setAction(TunnelVpnService.ACTION_START).putExtra("server", serverName)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(i) else startService(i)
}

fun Context.stopTunnelService() {
    startService(Intent(this, TunnelVpnService::class.java).setAction(TunnelVpnService.ACTION_STOP))
}

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.serialization")
}

// Версия приходит из выпуска (TUNNEL_VERSION=0.3.1), номер сборки — из CI.
val appVersion = System.getenv("TUNNEL_VERSION") ?: "0.3.1"
val parts = appVersion.split(".").map { it.toIntOrNull() ?: 0 } + listOf(0, 0, 0)
val appVersionCode = parts[0] * 10000 + parts[1] * 100 + parts[2]

android {
    namespace = "space.maxsim.tunnel"
    compileSdk = 35

    defaultConfig {
        applicationId = "space.maxsim.tunnel"
        minSdk = 24
        targetSdk = 35
        versionCode = appVersionCode
        versionName = appVersion
    }

    signingConfigs {
        create("release") {
            val path = System.getenv("ANDROID_KEYSTORE_PATH")
            if (path != null) {
                storeFile = file(path)
                storePassword = System.getenv("ANDROID_KEYSTORE_PASSWORD")
                keyAlias = System.getenv("ANDROID_KEY_ALIAS") ?: "tunnel"
                keyPassword = System.getenv("ANDROID_KEY_PASSWORD") ?: System.getenv("ANDROID_KEYSTORE_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = if (System.getenv("ANDROID_KEYSTORE_PATH") != null) signingConfigs.getByName("release") else signingConfigs.getByName("debug")
        }
    }

    // Одна сборка для всех устройств: телефоны, планшеты и Android TV (в том числе 32-битные приставки).
    splits { abi { isEnable = false } }

    packaging {
        // xray запускается отдельным процессом: файл должен лежать на диске, а не внутри APK.
        jniLibs { useLegacyPackaging = true }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17" }

    buildFeatures { buildConfig = true }

    sourceSets["main"].assets.srcDir(layout.buildDirectory.dir("generated/web"))
}

// Интерфейс — те же HTML/CSS/JS, что и в Windows-версии: все пять тем без переписывания.
val copyWeb by tasks.registering(Copy::class) {
    from("../../Tonnel/wwwroot")
    into(layout.buildDirectory.dir("generated/web/www"))
}
tasks.named("preBuild") { dependsOn(copyWeb) }

dependencies {
    // libbox.aar (ядро sing-box) собирает CI из исходников sing-box, см. .github/workflows/android.yml
    implementation(fileTree(mapOf("dir" to "libs", "include" to listOf("*.aar"))))
    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.webkit:webkit:1.12.1")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.7.3")
}

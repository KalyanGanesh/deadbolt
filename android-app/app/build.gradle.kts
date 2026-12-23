import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
    id("org.jetbrains.kotlin.plugin.serialization")
}

val localDevProps = Properties().apply {
    val envFile = rootProject.file("../.local-keys/dev-secrets.env")
    if (envFile.exists()) {
        envFile.forEachLine { line ->
            val trimmed = line.trim()
            if (trimmed.isNotEmpty() && !trimmed.startsWith("#") && trimmed.contains("=")) {
                val (k, v) = trimmed.split("=", limit = 2)
                setProperty(k.trim(), v.trim())
            }
        }
    }
}

android {
    namespace = "app.deadbolt.android"
    compileSdk = 36

    defaultConfig {
        applicationId = "app.deadbolt.android"
        minSdk = 26
        targetSdk = 35
        versionCode = 10
        versionName = "0.4.6"

        buildConfigField(
            "String",
            "SUPABASE_URL",
            "\"${System.getenv("SUPABASE_URL") ?: ""}\"",
        )
        buildConfigField(
            "String",
            "SUPABASE_PUBLISHABLE_KEY",
            "\"${System.getenv("SUPABASE_PUBLISHABLE_KEY") ?: ""}\"",
        )
    }

    signingConfigs {
        val ciStorePath = System.getenv("ANDROID_KEYSTORE_PATH")
        val devStoreFile = rootProject.file("../.local-keys/deadbolt-dev.jks")
        val storeFileToUse = if (!ciStorePath.isNullOrBlank()) file(ciStorePath) else devStoreFile

        if (storeFileToUse.exists()) {
            create("release") {
                storeFile = storeFileToUse
                storePassword = System.getenv("ANDROID_STORE_PASS")
                    ?: localDevProps.getProperty("ANDROID_STORE_PASS", "")
                keyAlias = System.getenv("ANDROID_KEY_ALIAS")
                    ?: localDevProps.getProperty("ANDROID_KEY_ALIAS", "deadbolt-dev")
                keyPassword = System.getenv("ANDROID_KEY_PASS")
                    ?: localDevProps.getProperty("ANDROID_KEY_PASS", "")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro",
            )
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }
    buildFeatures {
        compose = true
        buildConfig = true
    }
}

dependencies {
    val composeBom = platform("androidx.compose:compose-bom:2024.12.01")
    implementation(composeBom)

    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.8.7")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.8.7")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.fragment:fragment-ktx:1.8.5")

    // Compose Material 3 & Icons
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-graphics")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    debugImplementation("androidx.compose.ui:ui-tooling")

    // Biometrics (strict BIOMETRIC_STRONG fingerprint-signed Keystore challenge — NO face)
    implementation("androidx.biometric:biometric:1.1.0")

    // CameraX + pure ZXing QR decoder (zero Play Services lock-in)
    val cameraxVersion = "1.4.1"
    implementation("androidx.camera:camera-core:$cameraxVersion")
    implementation("androidx.camera:camera-camera2:$cameraxVersion")
    implementation("androidx.camera:camera-lifecycle:$cameraxVersion")
    implementation("androidx.camera:camera-view:$cameraxVersion")
    implementation("com.google.zxing:core:3.5.3")

    // Serialization & Coroutines
    implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.7.3")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.11.0")

    // Pure-Java Ed25519 for cross-API (API 26+) command signing & OTA manifest verification
    implementation("net.i2p.crypto:eddsa:0.3.0")
}

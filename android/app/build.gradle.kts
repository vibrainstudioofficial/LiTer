plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.termul.app"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.liter.app"
        minSdk = 26
        targetSdk = 34
        versionCode = 1
        versionName = "1.0.0"

        ndk {
            abiFilters += listOf("arm64-v8a")
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    kotlinOptions {
        jvmTarget = "17"
    }

    packaging {
        jniLibs {
            // Required so Android extracts libproot.so and libproot-loader.so
            // into nativeLibraryDir with executable permissions (W^X compliant).
            useLegacyPackaging = true
        }
    }

    androidResources {
        // Keep the bundled .tar.xz rootfs uncompressed inside the APK for fast streaming extraction
        noCompress += listOf("xz")
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.appcompat:appcompat:1.7.0")
    implementation("com.google.android.material:material:1.12.0")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.8.1")

    // Battle-tested VT100/xterm-256color/truecolor terminal emulator & view
    implementation("com.github.Termux.termux-app:terminal-view:v0.119.0-beta.3")

    // Pure Java/Kotlin .tar.xz extraction for Debian ARM64 rootfs bootstrap
    implementation("org.apache.commons:commons-compress:1.27.1")
    implementation("org.tukaani:xz:1.10")
}

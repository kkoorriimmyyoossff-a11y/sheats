plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "eg.kontrol.attendance"
    compileSdk = 35

    defaultConfig {
        applicationId = "eg.kontrol.attendance"
        minSdk = 26
        targetSdk = 35
        versionCode = 3
        versionName = "3.0"
        resourceConfigurations += listOf("ar", "en")
    }

    // مفتاح توقيع ثابت داخل المشروع: كل بناء يوقَّع بنفس المفتاح،
    // فيُثبَّت التحديث فوق النسخة القديمة بلا رسالة تعارض الحزم.
    signingConfigs {
        create("update") {
            storeFile = file("kontrol-release.p12")
            storePassword = "kontrol2027"
            keyAlias = "kontrol"
            keyPassword = "kontrol2027"
            storeType = "PKCS12"
        }
    }

    buildTypes {
        debug { signingConfig = signingConfigs.getByName("update") }
        release {
            isMinifyEnabled = false
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.getByName("update")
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
    }

    packaging {
        resources.excludes += setOf("/META-INF/{AL2.0,LGPL2.1}")
    }

    testOptions {
        unitTests.isReturnDefaultValues = true
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation(platform("androidx.compose:compose-bom:2024.12.01"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-core")

    debugImplementation("androidx.compose.ui:ui-tooling")

    testImplementation("junit:junit:4.13.2")
}

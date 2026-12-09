plugins { id("com.android.application"); id("org.jetbrains.kotlin.android") }
val useOpenTune = providers.gradleProperty("auralithEngine").map { it == "true" }.getOrElse(false)
val brandPath = providers.gradleProperty("auralithBrand").orElse(rootProject.projectDir.resolve("../../Auralith/ui/auralith.png").absolutePath)
android {
 namespace = "com.auralith.mobile.preview"
 compileSdk = if (useOpenTune) 37 else 35
 defaultConfig { applicationId = "com.auralith.mobile.preview"; minSdk = 26; targetSdk = 35; versionCode = 14; versionName = "0.2.0-alpha.14"; testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"; testInstrumentationRunnerArguments["class"] = "com.auralith.mobile.preview.PlaybackSmokeTest" }
 compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
 sourceSets["main"].java.srcDir(if (useOpenTune) "src/openTune/java" else "src/localOnly/java")
 sourceSets["main"].res.srcDir(layout.buildDirectory.dir("generated/signatureBrand"))
}
val syncSignatureBrand by tasks.registering(Copy::class) {
 from(brandPath)
 into(layout.buildDirectory.dir("generated/signatureBrand/drawable-nodpi"))
 rename { "auralith_brand.png" }
}
tasks.named("preBuild").configure { dependsOn(syncSignatureBrand) }
kotlin { compilerOptions { jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17) } }
dependencies {
 if (useOpenTune) implementation(project(":core"))
 androidTestImplementation("androidx.test:runner:1.6.2")
 androidTestImplementation("androidx.test:core:1.6.1")
 androidTestImplementation("androidx.test.ext:junit:1.2.1")
 if (!useOpenTune) implementation("androidx.media3:media3-exoplayer:1.5.1")
 if (!useOpenTune) implementation("androidx.media3:media3-session:1.5.1")
 if (!useOpenTune) implementation("androidx.media3:media3-exoplayer-hls:1.5.1")
}

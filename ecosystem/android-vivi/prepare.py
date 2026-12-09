#!/usr/bin/env python3
"""Build a distinct Auralith derivative from the actual GPL ViVi source."""
import json, pathlib, re, shutil, subprocess, sys
root=pathlib.Path(__file__).resolve().parents[2]
vivi=pathlib.Path(sys.argv[1]).resolve()
pin=json.loads((root/'ecosystem/android-vivi/upstream.json').read_text(encoding='utf-8'))
assert subprocess.check_output(['git','-C',str(vivi),'rev-parse','HEAD'],text=True).strip()==pin['commit']
assert not subprocess.check_output(['git','-C',str(vivi),'status','--porcelain'],text=True).strip()
assert 'GNU GENERAL PUBLIC LICENSE' in (vivi/'LICENSE').read_text(encoding='utf-8')
app=vivi/'app'
source=app/'src/main/kotlin/com/music/vivi'
def replace(file,old,new):
 s=file.read_text(encoding='utf-8')
 if s.count(old)!=1: raise RuntimeError(f'Unexpected upstream anchor: {file.name}: {old[:80]}')
 file.write_text(s.replace(old,new),encoding='utf-8')
build=app/'build.gradle.kts'
replace(build,'applicationId = "com.vivi.vivimusic"','applicationId = "com.auralith.vivi"')
replace(build,'versionCode = 83','versionCode = 101')
replace(build,'versionName = betaVersionName ?: "7.0.4"','versionName = betaVersionName ?: "0.3.0-vivi.2"')
s=build.read_text(encoding='utf-8')
for name in ['lastFmKey','lastFmSecret']:
 s,n=re.subn(r'(?m)^(\s*val '+name+r'\s*=\s*)"[^"]*"',r'\1""',s)
 assert n==1, name
build.write_text(s, encoding='utf-8')
res=app/'src/main/res'
replace(res/'values/app_name.xml','<string name="app_name">VIVI</string>','<string name="app_name">Auralith</string>')
brand=res/'drawable-nodpi/auralith_windows_brand.png'
brand.parent.mkdir(parents=True,exist_ok=True)
shutil.copyfile(root/'Auralith/ui/auralith.png',brand)
manifest=app/'src/main/AndroidManifest.xml'
s=manifest.read_text(encoding='utf-8')
s=re.sub(r'android:(?:roundIcon|icon)="@mipmap/ic_launcher[^"]*"',lambda m:m.group(0).split('=')[0]+'="@drawable/auralith_windows_brand"',s)
s=s.replace('android:allowBackup="true"','android:allowBackup="false"')
s=s.replace('android:scheme="vivimusic"','android:scheme="auralithvivi"')
s=s.replace('android:host="vivimusic-listen-together.onrender.com"','android:host="auralith.invalid"')
s=re.sub(r'\s*<uses-permission\s+android:name="android.permission.REQUEST_INSTALL_PACKAGES"\s*/>','',s)
anchor='        <uses-library'
assert s.count(anchor)==1
s=s.replace(anchor,'        <activity android:name="com.auralith.mobile.preview.ConnectActivity" android:exported="false" />\n'+anchor)
s=s.replace('<uses-permission android:name="android.permission.INTERNET" />','<uses-permission android:name="android.permission.INTERNET" />\n    <uses-permission android:name="android.permission.SYSTEM_ALERT_WINDOW" />')
manifest.write_text(s, encoding='utf-8')
overlay=source/'auralith'
overlay.mkdir(parents=True,exist_ok=True)
shutil.copyfile(root/'ecosystem/android-vivi/overlay/AuralithIsland.kt',overlay/'AuralithIsland.kt')
replace(source/'App.kt','        // Install crash handler first','        registerActivityLifecycleCallbacks(com.music.vivi.auralith.IslandVisibility)\n\n        // Install crash handler first')
service=source/'playback/MusicService.kt'
replace(service,'    private lateinit var mediaSession: MediaLibrarySession','    private lateinit var mediaSession: MediaLibrarySession\n    private var auralithIsland: com.music.vivi.auralith.AuralithIsland? = null\n    @Volatile private var islandPrivate = true')
replace(service,'        player.repeatMode = dataStore.get(RepeatModeKey, REPEAT_MODE_OFF)','''        scope.launch {
            try { dataStore.data.collect { prefs -> islandPrivate = prefs[PauseListenHistoryKey] ?: false } }
            catch (_: Exception) { islandPrivate = true }
        }
        auralithIsland = com.music.vivi.auralith.AuralithIsland(this, { mediaSession.player }, { islandPrivate }).also { it.start() }
        player.repeatMode = dataStore.get(RepeatModeKey, REPEAT_MODE_OFF)''')
replace(service,'    override fun onDestroy() {\n        isRunning = false','    override fun onDestroy() {\n        auralithIsland?.stop(); auralithIsland = null; islandPrivate = true\n        isRunning = false')
updater=source/'vivimusic/updater/vivimusicupdater.kt'
replace(updater,'return sharedPrefs.getBoolean(KEY_AUTO_UPDATE_CHECK, true)','return false // Auralith uses its own separately verified update channel.')
replace(updater,'    withContext(Dispatchers.IO) {\n        try {\n            val url = URL("https://api.github.com/repos/vivizzz007/vivi-music/releases")','    if (BuildConfig.APPLICATION_ID.startsWith("com.auralith.")) { onError(); return }\n    withContext(Dispatchers.IO) {\n        try {\n            val url = URL("https://api.github.com/repos/vivizzz007/vivi-music/releases")')
settings=source/'ui/screens/settings/SettingsScreen.kt'
replace(settings,'                add(\n                    Material3SettingsItem(\n                        icon = painterResource(if (isUpdateAvailable) R.drawable.update_alert else R.drawable.system_update_uptodate),', '                add(\n                    Material3SettingsItem(\n                        icon = painterResource(R.drawable.palette),\n                        title = { Text("Auralith Connect") },\n                        description = { Text("Collega e controlla i tuoi dispositivi") },\n                        onClick = { context.startActivity(android.content.Intent(context, com.auralith.mobile.preview.ConnectActivity::class.java)) }\n                    )\n                )\n                add(\n                    Material3SettingsItem(\n                        icon = painterResource(R.drawable.music_note),\n                        title = { Text("Dynamic Island") },\n                        description = { Text("Player fluttuante e controlli di sistema") },\n                        onClick = { com.music.vivi.auralith.IslandSettings.show(context) }\n                    )\n                )\n                add(\n                    Material3SettingsItem(\n                        icon = painterResource(R.drawable.palette),')
replace(settings,'title = { Text(stringResource(R.string.system_update)) },','title = { Text("Auralith · versione e sorgenti") },')
start='                        description = {\n                            if (isUpdateAvailable) {'
end='                        onClick = { navController.navigate("settings/update") }'
s=settings.read_text(encoding='utf-8');i=s.index(start);j=s.index(end,i)+len(end)
s=s[:i]+'''                        description = { Text("Basato su ViVi Music · GPL-3.0") },
                        onClick = {
                            android.app.AlertDialog.Builder(context)
                                .setTitle("Auralith / ViVi Music")
                                .setMessage("Versione modificata di ViVi Music, GPL-3.0. Nessuna garanzia. Aggiornamenti solo dal canale Auralith verificato. Il sorgente corrispondente accompagna la build.")
                                .setPositiveButton("OK", null)
                                .setNeutralButton("Sorgente ViVi") { _, _ ->
                                    context.startActivity(android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse("https://github.com/vivizzz007/vivi-music/tree/f2637c362391a732e11db148bbd1e0f34cd157f4")))
                                }.show()
                        }'''+s[j:];settings.write_text(s, encoding='utf-8')
connect=(root/'ecosystem/android/app/src/main/java/com/auralith/mobile/preview/ConnectActivity.kt').read_text(encoding='utf-8')
assert 'PlaybackService::class.java' in connect
connect=connect.replace('PlaybackService::class.java','com.music.vivi.playback.MusicService::class.java')
connect=connect.replace('MobilePrivacy.active','privacyActive')
connect=connect.replace(' private var allowRemote=false',' @Volatile private var privacyActive=true\n private var privacyJob:kotlinx.coroutines.Job?=null\n private val privacyScope=kotlinx.coroutines.CoroutineScope(kotlinx.coroutines.Dispatchers.Main.immediate + kotlinx.coroutines.SupervisorJob())\n private var allowRemote=false')
connect=connect.replace('import android.app.Activity','import android.app.Activity\nimport com.music.vivi.utils.dataStore\nimport com.music.vivi.constants.PauseListenHistoryKey\nimport kotlinx.coroutines.launch\nimport kotlinx.coroutines.flow.collect\nimport kotlinx.coroutines.cancel')
connect=connect.replace('override fun onStart(){super.onStart();active=true;render();','override fun onStart(){super.onStart();active=true;privacyActive=true;render();privacyJob=privacyScope.launch{try{dataStore.data.collect{prefs->val next=prefs[PauseListenHistoryKey]?:false;if(privacyActive!=next){privacyActive=next;allowRemote=false;if(active)render()}}}catch(_:Exception){privacyActive=true;allowRemote=false;if(active)render()}};')
connect=connect.replace('},mainExecutor);handler.post(tick)','},androidx.core.content.ContextCompat.getMainExecutor(this));handler.post(tick)')
connect=connect.replace('override fun onStop(){active=false;allowRemote=false;','override fun onStop(){active=false;allowRemote=false;privacyActive=true;privacyJob?.cancel();privacyJob=null;')
connect=connect.replace('override fun onDestroy(){worker.shutdownNow();','override fun onDestroy(){privacyScope.cancel();worker.shutdownNow();')
target=app/'src/main/kotlin/com/auralith/mobile/preview/ConnectActivity.kt'
target.parent.mkdir(parents=True,exist_ok=True);target.write_text(connect, encoding='utf-8')
(vivi/'AURALITH-MODIFICATIONS.md').write_text('''# Auralith / ViVi Music derivative
Modified 2026-12-09 from ViVi Music commit f2637c362391a732e11db148bbd1e0f34cd157f4.
Original copyright holders and GPL-3.0 license remain applicable. No warranty.
Auralith-specific changes: separate application identity, original Auralith Windows launcher art,
explicit Connect activity targeting ViVi's existing MediaSession, privacy gate, disable upstream APK updater,
remove bundled Last.fm credentials. Upstream UI, themes and player are retained.
This is a private validation build, not a production release. The original source and full modified source
are made available to the recipient. Existing Auralith Alpha 14 and Windows stable are not overwritten.
Use music and downloads only with authorization; no new provider bypass is added.
''', encoding='utf-8')
print('Prepared pinned ViVi Compose application with Auralith overlay.')

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path 'third_party/opentune').Path
$mainPath = Join-Path $root 'desktop/src/main/kotlin/com/opentune/desktop/Main.kt'
$playerPath = Join-Path $root 'desktop/src/main/kotlin/com/opentune/desktop/Player.kt'
$bridgePath = Join-Path $root 'desktop/src/main/kotlin/com/opentune/desktop/AuralithBridge.kt'
$bridgeSource = Get-Content -Raw -Encoding UTF8 'Auralith/engine/AuralithBridge.kt'
Set-Content -Path $bridgePath -Value $bridgeSource -Encoding UTF8 -NoNewline
$main = Get-Content -Raw -Encoding UTF8 $mainPath
$anchor = 'fun main(args: Array<String>) {'
$entry = @'
fun main(args: Array<String>) {
    if ("--auralith-bridge" in args) return AuralithBridge.run(args)
    if ("--auralith-self-check" in args) return AuralithBridge.selfCheck()
'@
if (!$main.Contains($entry)) {
    if (!$main.Contains($anchor)) { throw 'OpenTune main entry changed; refusing to patch.' }
    $main = $main.Replace($anchor, $entry)
}
Set-Content -Path $mainPath -Value $main -Encoding UTF8 -NoNewline
$player = Get-Content -Raw -Encoding UTF8 $playerPath
$playerMethods = @'
    fun addToQueue(song: Song, next: Boolean = false) {
        val old = _queue.value
        val at = if (next && _index.value >= 0) (_index.value + 1).coerceIn(0, old.size) else old.size
        _queue.value = old.toMutableList().apply { add(at, song) }
        if (_index.value >= at && _index.value >= 0) _index.value += 1
    }
    fun moveQueueItem(from: Int, to: Int) {
        val old = _queue.value
        if (from !in old.indices || to !in old.indices || from == to) return
        val currentId = current?.videoId
        val changed = old.toMutableList().apply { add(to, removeAt(from)) }
        _queue.value = changed
        _index.value = currentId?.let { id -> changed.indexOfFirst { it.videoId == id } }?.takeIf { it >= 0 } ?: -1
    }
    fun removeQueueItem(at: Int) {
        val old = _queue.value
        if (at !in old.indices) return
        val wasCurrent = at == _index.value
        val currentId = current?.videoId
        val changed = old.toMutableList().apply { removeAt(at) }
        _queue.value = changed
        if (changed.isEmpty()) { stop(); return }
        if (wasCurrent) open(at.coerceAtMost(changed.lastIndex))
        else _index.value = currentId?.let { id -> changed.indexOfFirst { it.videoId == id } }?.takeIf { it >= 0 } ?: -1
    }
    fun clearQueue() {
        val now = current
        if (now == null) stop() else { _queue.value = listOf(now); _index.value = 0 }
    }
    fun stop() {
        wanted = false
        upgradeJob?.cancel()
        aheadJob?.cancel()
        sleepJob?.cancel()
        _sleep.value = null
        setFade(1.0)
        synchronized(gate) {
            incoming?.dispose()
            incoming = null
            engine?.dispose()
            engine = null
            generation++
        }
        _playing.value = false
        _loading.value = false
        _quality.value = null
        _queue.value = emptyList()
        _index.value = -1
        _durationOf.value = "" to 0L
        _error.value = null
    }

'@
if (!$player.Contains($playerMethods)) {
    $playerAnchor = '    private fun open(i: Int) {'
    if (!$player.Contains($playerAnchor)) { throw 'OpenTune Player queue anchor changed; refusing to patch.' }
    $player = $player.Replace($playerAnchor, $playerMethods + $playerAnchor)
}
$player = $player.Replace('val ready = upgrades[song.videoId]?.takeIf', 'Streams.playbackQuality = AppSettings.effectiveAudioQuality' + "`n        " + 'val ready = upgrades[song.videoId]?.takeIf { Streams.playbackQuality == com.opentune.data.settings.AudioQuality.MAX }?.takeIf')
$player = $player.Replace('if (!isYouTubeId(song.videoId) || (!Addons.lossless.value && !Addons.jioSaavn.value)) return','if (Streams.playbackQuality != com.opentune.data.settings.AudioQuality.MAX || !isYouTubeId(song.videoId) || (!Addons.lossless.value && !Addons.jioSaavn.value)) return')
$player = $player.Replace('if (!isYouTubeId(song.videoId) || upgrades[song.videoId]?.let','if (Streams.playbackQuality != com.opentune.data.settings.AudioQuality.MAX || !isYouTubeId(song.videoId) || upgrades[song.videoId]?.let')
if (!$player.Contains('Streams.playbackQuality != com.opentune.data.settings.AudioQuality.MAX')) { throw 'Quality policy patch did not apply' }
Set-Content -Path $playerPath -Value $player -Encoding UTF8 -NoNewline
$streamsPath = Join-Path $root 'desktop/src/main/kotlin/com/opentune/desktop/Streams.kt'
$streams = Get-Content -Raw -Encoding UTF8 $streamsPath
$streams = $streams.Replace('private fun key(videoId: String, kind: Kind) = "$videoId/$kind"','@Volatile var playbackQuality = com.opentune.data.settings.AudioQuality.MAX' + "`n    " + 'private fun key(videoId: String, kind: Kind) = "$videoId/$kind/${playbackQuality.name}"')
$pickOld = @'
    internal fun pick(streams: List<AudioStream>, kind: Kind = Kind.AAC): AudioStream? = streams
        .filter { !it.content.isNullOrBlank() && it.deliveryMethod == DeliveryMethod.PROGRESSIVE_HTTP }
        .filter { if (kind == Kind.AAC) it.format?.mimeType == "audio/mp4" else it.format?.mimeType == "audio/webm" }
        .maxByOrNull { it.averageBitrate }
'@
$pickNew = @'
    internal fun pick(streams: List<AudioStream>, kind: Kind = Kind.AAC): AudioStream? {
        val cap = playbackQuality.maxKbps
        val candidates = streams.filter { !it.content.isNullOrBlank() && it.deliveryMethod == DeliveryMethod.PROGRESSIVE_HTTP }
            .filter { if (kind == Kind.AAC) it.format?.mimeType == "audio/mp4" else it.format?.mimeType == "audio/webm" }
        return candidates.filter { it.averageBitrate in 1..cap }.maxByOrNull { it.averageBitrate }
            ?: candidates.minByOrNull { if (it.averageBitrate > 0) it.averageBitrate else Int.MAX_VALUE }
    }
'@
# Normalize line endings for deterministic matching on Windows.
$streams = $streams.Replace("`r`n", "`n")
$pickOld = $pickOld.Replace("`r`n", "`n")
if (!$streams.Contains($pickOld)) { throw 'OpenTune stream quality selection anchor changed' }
$streams = $streams.Replace($pickOld,$pickNew.Replace("`r`n","`n"))
$streams = $streams.Replace('Kind.entries.forEach { found.remove(key(videoId, it)) }','found.keys.removeIf { it.startsWith("$videoId/") }')
Set-Content -Path $streamsPath -Value $streams -Encoding UTF8 -NoNewline
Write-Host 'OpenTune headless bridge patch applied.'

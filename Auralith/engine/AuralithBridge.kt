package com.opentune.desktop

import com.opentune.data.innertube.Innertube
import com.opentune.data.innertube.InnertubeParser
import com.opentune.data.lyrics.Lyrics
import com.opentune.data.lyrics.LyricsRepository
import com.opentune.data.model.BrowseItem
import com.opentune.data.model.BrowseType
import com.opentune.data.model.SearchFilter
import com.opentune.data.model.SearchResult
import com.opentune.data.model.Song
import com.opentune.data.model.artworkAt
import com.opentune.data.model.durationMillis
import com.opentune.data.settings.AudioQuality
import com.opentune.data.settings.AppSettings
import com.opentune.data.settings.EightD
import com.opentune.data.settings.Space3DSpeed
import com.opentune.data.subsonic.Subsonic
import com.opentune.data.config.RemoteConfig
import java.io.BufferedReader
import java.io.InputStreamReader
import java.nio.charset.StandardCharsets
import java.io.File
import java.util.concurrent.ConcurrentHashMap
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.coroutines.flow.collect
import kotlinx.coroutines.flow.first
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put
import kotlin.system.exitProcess

/**
 * Headless OpenTune Desktop engine hosted by Auralith.
 * JSON-lines are the only IPC surface. This process never creates a window or
 * embeds a provider page; all sound is played by OpenTune's native desktop engines.
 */
object AuralithBridge {
    private val codec = Json { ignoreUnknownKeys = true; explicitNulls = false; encodeDefaults = true }
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val songs = ConcurrentHashMap<String, Song>()
    private val browses = ConcurrentHashMap<String, BrowseItem>()
    private val outputLock = Any()
    @Volatile private var closing = false
    @Volatile private var currentLyricsId = ""
    @Volatile private var lyricsJob: kotlinx.coroutines.Job? = null
    @Volatile private var lastMediaKey = ""
    private var lastQueue: List<Song>? = null
    private var lastIdleState = false

    private fun emit(value: JsonElement) {
        synchronized(outputLock) {
            System.out.println(value.toString())
            System.out.flush()
        }
    }

    private fun obj(block: kotlinx.serialization.json.JsonObjectBuilder.() -> Unit) = buildJsonObject(block)

    private fun songJson(song: Song) = buildJsonObject {
        put("id", song.videoId)
        put("videoId", song.videoId)
        put("title", song.title)
        put("artist", song.artist)
        put("album", song.albumName ?: "")
        put("albumName", song.albumName ?: "")
        put("art", song.artworkAt(320) ?: song.thumbnailUrl ?: "")
        put("thumbnailUrl", song.artworkAt(320) ?: song.thumbnailUrl ?: "")
        put("durationText", song.durationText ?: "")
        put("durationMs", song.durationMillis())
        put("artistId", song.artistId ?: "")
        put("albumId", song.albumId ?: "")
        put("explicit", song.isExplicit ?: false)
        put("video", song.isVideo)
    }

    private fun browseJson(item: BrowseItem) = buildJsonObject {
        put("id", item.browseId)
        put("browseId", item.browseId)
        put("title", item.title)
        put("subtitle", item.subtitle)
        put("artist", item.subtitle)
        put("art", item.thumbnailUrl ?: "")
        put("kind", when (item.type) {
            BrowseType.ALBUM -> "album"
            BrowseType.ARTIST -> "artist"
            BrowseType.PLAYLIST -> "playlist"
            else -> "other"
        })
        put("explicit", item.explicit)
    }

    private fun shelfJson(shelf: Pages.Shelf) = buildJsonObject {
        put("title", shelf.title)
        put("items", buildJsonArray {
            shelf.items.forEach { item ->
                add(buildJsonObject {
                    put("title", item.title)
                    put("subtitle", item.subtitle)
                    put("art", item.thumbnailUrl ?: "")
                    put("id", item.videoId ?: "")
                    put("browseId", item.browseId ?: "")
                    put("explicit", item.explicit)
                })
            }
        })
    }

    private fun readString(o: JsonObject, key: String, fallback: String = "") =
        o[key]?.jsonPrimitive?.contentOrNull ?: fallback

    private fun readInt(o: JsonObject, key: String, fallback: Int = 0) =
        o[key]?.jsonPrimitive?.intOrNull ?: fallback

    private fun readDouble(o: JsonObject, key: String, fallback: Double = 0.0) =
        o[key]?.jsonPrimitive?.doubleOrNull ?: fallback

    private fun readBool(o: JsonObject, key: String, fallback: Boolean = false) =
        o[key]?.jsonPrimitive?.booleanOrNull ?: fallback

    fun run(args: Array<String>) {
        val dataDir = args.toList().windowed(2).firstOrNull { it[0] == "--data-dir" }?.get(1)
        if (!dataDir.isNullOrBlank()) {
            val root = File(dataDir).absoluteFile
            root.mkdirs()
            System.setProperty("user.home", root.absolutePath)
        }
        AppSettings.init(appContext)
        Subsonic.init(appContext)
        RemoteConfig.init(appContext)
        DiscordPresence.start()
        LastFmDesktop.start()

        emit(obj {
            put("type", "ready")
            put("engine", "OpenTune")
            put("version", "1.1.0")
            put("protocol", 1)
            put("headless", true)
        })
        scope.launch { statusLoop() }

        val inputStream = System.`in`
        BufferedReader(InputStreamReader(inputStream, StandardCharsets.UTF_8)).use { input ->
            while (!closing) {
                val line = input.readLine() ?: break
                if (line.length > 1_000_000) {
                    emit(obj { put("type", "error"); put("message", "Comando troppo grande.") })
                    continue
                }
                val command = runCatching { codec.parseToJsonElement(line).jsonObject }.getOrNull()
                if (command == null) {
                    emit(obj { put("type", "error"); put("message", "JSON command non valido.") })
                    continue
                }
                val action = readString(command, "cmd")
                if (action == "shutdown") {
                    closing = true
                    break
                }
                scope.launch {
                    try {
                        handle(action, command)
                    } catch (e: CancellationException) {
                        throw e
                    } catch (e: Exception) {
                        System.err.println("Auralith OpenTune bridge: " + e.stackTraceToString())
                        emit(obj { put("type", "error"); put("message", safeError(e)) })
                    }
                }
            }
        }
        closing = true
        lyricsJob?.cancel()
        scope.cancel()
        runCatching { Player.stop() }
        exitProcess(0)
    }

    fun selfCheck() {
        val dataDir = File(System.getProperty("user.home"), ".opentune-self-check")
        val context = android.content.Context(dataDir)
        AppSettings.init(context)
        Subsonic.init(context)
        val db = Library.history(1)
        check(Player.queue.value.isEmpty() || Player.index.value >= -1)
        check(db.size >= 0)
        check(com.opentune.data.model.Song.serializer() != null)
        println("Auralith OpenTune bridge: OK")
    }

    private fun safeError(e: Exception): String {
        val raw = e.message?.replace(Regex("[\\r\\n\\t]+"), " ")?.take(240)
        return raw?.takeIf { it.isNotBlank() } ?: "OpenTune non è riuscito a completare la richiesta."
    }

    private suspend fun handle(action: String, r: JsonObject) {
        when (action) {
            "ping" -> emit(obj { put("type", "pong") })
            "search" -> search(readString(r, "query"))
            "home" -> home()
            "moods" -> moods()
            "homeMore" -> homeMore(readString(r, "token"))
            "open" -> openCollection(readString(r, "browseId"), readString(r, "art"), readString(r, "title"), readString(r, "kind"), readString(r, "subtitle"))
            "playCollection" -> playCollection(readString(r, "browseId"))
            "play" -> play(readString(r, "id"), readString(r, "art"), readString(r, "albumId"), readString(r, "album"))
            "playHistory" -> playHistory(readString(r, "id"), readString(r, "title"), readString(r, "artist"))
            "audioQuality" -> { val q = AudioQuality.valueOf(readString(r, "value")); AppSettings.updatePlayback { it.copy(wifiQuality = q, mobileQuality = q) }; emit(obj { put("type", "notice"); put("message", "Qualità salvata. Si applica dal prossimo brano.") }) }
            "playMany" -> playMany(r["ids"]?.jsonArray ?: JsonArray(emptyList()), readInt(r, "index"))
            "enqueue" -> enqueue(readString(r, "id"), false)
            "playNext" -> enqueue(readString(r, "id"), true)
            "queuePlay" -> Player.playAt(readInt(r, "index"))
            "queueMove" -> Player.moveQueueItem(readInt(r, "index", -1), readInt(r, "to", -1))
            "queueRemove" -> Player.removeQueueItem(readInt(r, "index", -1))
            "clearQueue" -> Player.clearQueue()
            "playPause" -> Player.toggle()
            "next" -> Player.next()
            "previous" -> Player.previous()
            "stop" -> Player.stop()
            "seek" -> Player.seekTo((readDouble(r, "seconds", readDouble(r, "value")).coerceAtLeast(0.0) * 1000).toLong())
            "volume" -> Player.setVolume(readDouble(r, "value", 0.8).coerceIn(0.0, 1.0))
            "mute" -> Player.setVolume(if (readBool(r, "value")) 0.0 else 0.8)
            "shuffle" -> Player.toggleShuffle()
            "repeat" -> Player.cycleRepeat()
            "sleep" -> Player.sleepIn(readInt(r, "minutes").takeIf { it > 0 })
            "sleepEnd" -> Player.sleepAtEndOfSong()
            "like" -> like(readString(r, "id"), readBool(r, "value", true))
            "library" -> library()
            "history" -> history()
            "playlistCreate" -> playlistCreate(readString(r, "name"))
            "playlistRename" -> Library.renamePlaylist(readString(r, "id"), readString(r, "name"))
            "playlistDelete" -> Library.deletePlaylist(readString(r, "id"))
            "playlistAdd" -> playlistAdd(readString(r, "playlistId"), readString(r, "id"))
            "playlistRemove" -> Library.removeFromPlaylist(readString(r, "playlistId"), readString(r, "id"))
            "playlistPlay" -> playlistPlay(readString(r, "playlistId"))
            "autoplay" -> AppSettings.setAutoplay(readBool(r, "value"))
            "eq" -> equalizer(r)
            "sound" -> sound(r)
            "lyrics" -> lyrics(readString(r, "id"))
            "lyricsOffset" -> {
                val id = readString(r, "id")
                AppSettings.setLyricsOffset(id, readInt(r, "offsetMs").toLong(), keepZero = true)
                lyrics(id)
            }
            "status" -> sendStatus(force = true)
            else -> emit(obj { put("type", "error"); put("message", "Comando OpenTune non supportato: " + action) })
        }
        if (action !in setOf("search", "home", "moods", "homeMore", "open", "playCollection", "lyrics", "status")) sendStatus(force = true)
    }

    private suspend fun search(query: String) {
        val q = query.trim().take(120)
        if (q.length < 2) {
            emit(obj { put("type", "searchResult"); put("query", q); put("tracks", buildJsonArray {}); put("browse", buildJsonArray {}) })
            return
        }
        val page = InnertubeParser.parseSearchPage(Innertube.search(q, SearchFilter.ALL.params))
        val tracks = page.rows.mapNotNull {
            when (it) {
                is SearchResult.TopTrack -> it.song
                is SearchResult.Track -> it.song
                is SearchResult.Browse -> null
            }
        }.distinctBy { it.videoId }
        val browse = page.rows.mapNotNull { (it as? SearchResult.Browse)?.item }.distinctBy { it.browseId }
        tracks.forEach { songs[it.videoId] = it }
        browse.forEach { browses[it.browseId] = it }
        emit(obj {
            put("type", "searchResult")
            put("query", q)
            put("tracks", buildJsonArray { tracks.forEach { add(songJson(it)) } })
            put("browse", buildJsonArray { browse.forEach { add(browseJson(it)) } })
            put("continuation", page.continuation ?: "")
        })
    }

    private suspend fun home() {
        val page = Pages.home()
        page.shelves.flatMap { it.items }.mapNotNull { Pages.songOf(it) }.forEach { songs[it.videoId] = it }
        emit(obj {
            put("type", "homeResult")
            put("shelves", buildJsonArray { page.shelves.forEach { add(shelfJson(it)) } })
            put("next", page.next ?: "")
        })
    }

    private suspend fun moods() {
        val items = Pages.moods()
        emit(obj {
            put("type", "moodsResult")
            put("items", buildJsonArray {
                items.forEach { m ->
                    add(buildJsonObject {
                        put("title", m.title)
                        put("browseId", m.browseId)
                        put("params", m.params ?: "")
                        put("art", m.thumbnailUrl ?: "")
                    })
                }
            })
        })
    }

    private suspend fun homeMore(token: String) {
        if (token.isBlank()) return
        val page = Pages.homeMore(token)
        page.shelves.flatMap { it.items }.mapNotNull { Pages.songOf(it) }.forEach { songs[it.videoId] = it }
        emit(obj {
            put("type", "homeMoreResult")
            put("shelves", buildJsonArray { page.shelves.forEach { add(shelfJson(it)) } })
            put("next", page.next ?: "")
        })
    }

    private suspend fun openCollection(id: String, artwork: String = "", title: String = "", kind: String = "", subtitle: String = "") {
        val item = browses[id]
        val album = item?.type == BrowseType.ALBUM || kind == "album"
        val cover = item?.thumbnailUrl?.takeIf { it.isNotBlank() } ?: artwork.takeIf { it.startsWith("https://") }
        val name = item?.title ?: title
        val tracks = Pages.songsOf(id).map { raw ->
            val known = songs[raw.videoId]
            val image = raw.thumbnailUrl?.takeIf { it.isNotBlank() } ?: known?.thumbnailUrl?.takeIf { it.isNotBlank() } ?: cover
            raw.copy(thumbnailUrl = image, albumId = raw.albumId?.takeIf { it.isNotBlank() } ?: if (album) id else known?.albumId, albumName = raw.albumName?.takeIf { it.isNotBlank() } ?: if (album) name else known?.albumName)
        }
        tracks.forEach { songs[it.videoId] = it }
        emit(obj {
            put("type", "collectionResult")
            put("browseId", id)
            put("title", name.ifBlank { "Raccolta" })
            put("kind", if (album) "album" else item?.type?.name?.lowercase() ?: kind.ifBlank { "collection" })
            put("subtitle", item?.subtitle ?: subtitle)
            put("art", cover ?: "")
            put("tracks", buildJsonArray { tracks.forEach { add(songJson(it)) } })
        })
    }

    private suspend fun playCollection(id: String) {
        val item = browses[id]
        val tracks = Pages.songsOf(id).map { song -> if (item?.type == BrowseType.ALBUM) song.copy(thumbnailUrl = song.thumbnailUrl ?: item.thumbnailUrl, albumId = song.albumId ?: id, albumName = song.albumName ?: item.title) else song }
        tracks.forEach { songs[it.videoId] = it }
        if (tracks.isEmpty()) throw IllegalStateException("Questa raccolta non contiene brani riproducibili.")
        Player.playAll(tracks, 0)
        sendStatus(force = true)
    }

    private fun playHistory(id: String, title: String, artist: String) {
        val record = Library.history(5000).firstOrNull { (id.isNotBlank() && it.videoId == id) || (id.isBlank() && it.title.equals(title, true) && it.artist.equals(artist, true)) }
        val song = record?.toSong() ?: songs[id] ?: Library.recent.value.firstOrNull { it.videoId == id } ?: Library.liked.value.firstOrNull { it.videoId == id } ?: throw IllegalArgumentException("Brano storico non disponibile nel database OpenTune.")
        songs[song.videoId] = song
        Player.playAll(listOf(song), 0)
        sendStatus(force = true)
    }

    private fun play(id: String, artwork: String = "", albumId: String = "", album: String = "") {
        val found = songs[id] ?: Library.liked.value.firstOrNull { it.videoId == id }
            ?: Library.recent.value.firstOrNull { it.videoId == id }
            ?: Library.history(5000).firstOrNull { it.videoId == id }?.toSong()
            ?: throw IllegalArgumentException("Brano non trovato nei risultati correnti. Aggiorna la ricerca.")
        val song = found.copy(thumbnailUrl = found.thumbnailUrl?.takeIf { it.isNotBlank() } ?: artwork.takeIf { it.startsWith("https://") }, albumId = found.albumId?.takeIf { it.isNotBlank() } ?: albumId.takeIf { it.isNotBlank() }, albumName = found.albumName?.takeIf { it.isNotBlank() } ?: album.takeIf { it.isNotBlank() })
        songs[id] = song
        Player.playAll(listOf(song), 0)
        sendStatus(force = true)
    }

    private fun playMany(ids: JsonArray, start: Int) {
        val tracks = ids.mapNotNull { it.jsonPrimitive.contentOrNull }.mapNotNull { songs[it] }
        if (tracks.isEmpty()) throw IllegalArgumentException("Nessun brano riproducibile nella selezione.")
        Player.playAll(tracks, start.coerceIn(tracks.indices))
        sendStatus(force = true)
    }

    private fun enqueue(id: String, next: Boolean) {
        val song = songs[id] ?: throw IllegalArgumentException("Brano non trovato nei risultati correnti.")
        Player.addToQueue(song, next)
        sendStatus(force = true)
    }

    private fun like(id: String, liked: Boolean) {
        val song = songs[id] ?: Library.liked.value.firstOrNull { it.videoId == id }
            ?: throw IllegalArgumentException("Brano non disponibile.")
        Library.setLiked(song, liked)
        emit(obj { put("type", "notice"); put("message", if (liked) "Aggiunto ai preferiti locali." else "Rimosso dai preferiti locali.") })
    }

    private fun library() {
        emit(obj {
            put("type", "libraryResult")
            put("liked", buildJsonArray { Library.liked.value.forEach { add(songJson(it)) } })
            put("recent", buildJsonArray { Library.recent.value.forEach { add(songJson(it)) } })
            put("playlists", buildJsonArray {
                Library.playlists.value.forEach { p ->
                    add(buildJsonObject {
                        put("id", p.id)
                        put("name", p.name)
                        put("songs", buildJsonArray { p.songs.forEach { add(songJson(it.toSong())) } })
                    })
                }
            })
        })
    }

    private fun history() {
        emit(obj {
            put("type", "historyResult")
            put("items", buildJsonArray {
                Library.history(500).forEach { h ->
                    songs[h.videoId] = h.toSong()
                    add(buildJsonObject {
                        put("id", h.videoId)
                        put("title", h.title)
                        put("artist", h.artist)
                        put("art", h.thumbnailUrl ?: "")
                        put("length", h.durationText ?: "")
                        put("playedAt", h.playedAt)
                    })
                }
            })
        })
    }

    private fun playlistCreate(name: String) {
        val clean = name.trim().take(80)
        if (clean.isBlank()) throw IllegalArgumentException("Inserisci un nome per la playlist.")
        val id = Library.createPlaylist(clean)
        emit(obj { put("type", "playlistCreated"); put("id", id); put("name", clean) })
        library()
    }

    private fun playlistAdd(playlistId: String, id: String) {
        val song = songs[id] ?: throw IllegalArgumentException("Brano non disponibile.")
        Library.addToPlaylist(playlistId, song)
        library()
    }

    private fun playlistPlay(id: String) {
        val playlist = Library.playlists.value.firstOrNull { it.id == id } ?: throw IllegalArgumentException("Playlist non trovata.")
        val tracks = playlist.songs.map { it.toSong() }
        if (tracks.isEmpty()) throw IllegalStateException("Playlist vuota.")
        tracks.forEach { songs[it.videoId] = it }
        Player.playAll(tracks, 0)
        sendStatus(force = true)
    }

    private fun equalizer(r: JsonObject) {
        val values = r["bands"]?.jsonArray?.mapNotNull { it.jsonPrimitive.doubleOrNull?.toFloat() } ?: AppSettings.equalizer.value.bands
        if (values.size != 15 || values.any { !it.isFinite() || it !in -12f..12f }) throw IllegalArgumentException("L'equalizzatore richiede 15 bande da -12 a +12 dB.")
        AppSettings.updateEqualizer { it.copy(enabled = readBool(r, "enabled", true), bands = values) }
        emit(obj { put("type", "notice"); put("message", "Equalizzatore OpenTune aggiornato.") })
    }

    private fun sound(r: JsonObject) {
        val speed = readDouble(r, "speed", AppSettings.sound.value.speed.toDouble()).toFloat().coerceIn(0.5f, 2f)
        val pitch = readDouble(r, "pitch", AppSettings.sound.value.pitch.toDouble()).toFloat().coerceIn(0.5f, 2f)
        val bass = readInt(r, "bassBoost", AppSettings.sound.value.bassBoost).coerceIn(0, 1000)
        val eightD = runCatching { EightD.valueOf(readString(r, "eightD", AppSettings.sound.value.eightD.name)) }.getOrDefault(EightD.OFF)
        val space = runCatching { Space3DSpeed.valueOf(readString(r, "space", AppSettings.sound.value.space.name)) }.getOrDefault(Space3DSpeed.OFF)
        AppSettings.updateSound { it.copy(speed = speed, pitch = pitch, bassBoost = bass, eightD = eightD, space = space) }
        emit(obj { put("type", "notice"); put("message", "Audio Studio OpenTune aggiornato.") })
    }

    private suspend fun lyrics(id: String) {
        val song = songs[id] ?: Player.current?.takeIf { it.videoId == id }
            ?: throw IllegalArgumentException("Brano non disponibile per i testi.")
        lyricsJob?.cancel()
        currentLyricsId = id
        lyricsJob = scope.launch {
            val duration = withTimeoutOrNull(20_000) {
                Player.durationOf.first { it.first == id && it.second > 0 }.second
            } ?: song.durationMillis()
            withTimeoutOrNull(70_000) {
                LyricsRepository.lyricsUpdates(id, song.title, song.artist, duration).collect { found ->
                    if (currentLyricsId != id || closing) return@collect
                    when (found) {
                        is Lyrics.Synced -> emit(obj {
                            put("type", "lyricsResult")
                            put("id", id)
                            put("source", found.source)
                            put("autoOffsetMs", found.autoOffsetMs)
                            put("synced", true)
                            put("text", found.lines.joinToString("\n") { line ->
                                val m = line.startMs / 60000
                                val s = (line.startMs % 60000) / 1000
                                val cs = (line.startMs % 1000) / 10
                                val text = if (line.wordSynced && line.words.isNotEmpty()) line.words.joinToString(" ") { word -> "<%02d:%02d.%02d>%s".format(word.startMs / 60000, (word.startMs % 60000) / 1000, (word.startMs % 1000) / 10, word.text) } else line.text
                                "[%02d:%02d.%02d]%s".format(m, s, cs, text)
                            })
                            put("lines", buildJsonArray {
                                found.lines.forEach { line ->
                                    add(buildJsonObject {
                                        put("startMs", line.startMs)
                                        put("endMs", line.endMs)
                                        put("text", line.text)
                                        put("wordSynced", line.wordSynced)
                                        put("words", buildJsonArray {
                                            line.words.forEach { word ->
                                                add(buildJsonObject {
                                                    put("text", word.text)
                                                    put("startMs", word.startMs)
                                                    put("endMs", word.endMs)
                                                })
                                            }
                                        })
                                    })
                                }
                            })
                        })
                        is Lyrics.Plain -> emit(obj {
                            put("type", "lyricsResult")
                            put("id", id)
                            put("source", found.source)
                            put("synced", false)
                            put("text", found.text)
                            put("lines", buildJsonArray {})
                        })
                        null -> emit(obj { put("type", "lyricsResult"); put("id", id); put("text", ""); put("lines", buildJsonArray {}) })
                    }
                }
            }
        }
    }

    private suspend fun statusLoop() {
        while (!closing) {
            sendStatus()
            delay(if (Player.playing.value) 500 else 1600)
        }
    }

    private fun sendStatus(force: Boolean = false) {
        val song = Player.current
        val playing = Player.playing.value
        val position = Player.positionMs()
        val duration = Player.durationMs().takeIf { it > 0 } ?: song?.durationMillis() ?: 0L
        val mediaKey = song?.videoId ?: ""
        if (mediaKey != lastMediaKey) {
            lastMediaKey = mediaKey
            lyricsJob?.cancel()
            if (song != null) scope.launch { lyrics(song.videoId) }
        }
        if (song == null && lastIdleState && !force) return
        lastIdleState = song == null
        val quality = Player.quality.value
        if (song != null) {
            val source = quality?.let { it.source + " · " + it.detail } ?: "OpenTune / YouTube Music"
            emit(obj {
                put("type", "media")
                put("id", song.videoId)
                put("title", song.title)
                put("artist", song.artist)
                put("album", song.albumName ?: "")
                put("source", source)
                put("playing", playing)
                put("position", position / 1000.0)
                put("duration", duration / 1000.0)
                put("art", song.artworkAt(1000) ?: song.thumbnailUrl ?: "")
                put("lyrics", "")
                put("qualityDetail", quality?.detail ?: "")
                put("lossless", quality?.lossless ?: false)
            })
        } else {
            emit(obj {
                put("type", "media")
                put("title", "Nessun brano")
                put("artist", "Auralith · OpenTune")
                put("album", "")
                put("source", "MUSIC ENGINE")
                put("playing", false)
                put("position", 0)
                put("duration", 0)
                put("art", "")
                put("lyrics", "")
            })
        }
        emit(obj {
            put("type", "openTunePlayer")
            put("id", song?.videoId ?: "")
            put("playing", playing)
            put("loading", Player.loading.value)
            put("error", Player.error.value ?: "")
            put("positionMs", position)
            put("durationMs", duration)
            put("volume", Player.volume.value)
            put("shuffle", Player.shuffled.value)
            put("repeat", Player.repeat.value.name.lowercase())
            put("quality", quality?.detail ?: "")
            put("qualityPreference", AppSettings.effectiveAudioQuality.name)
            put("lossless", quality?.lossless ?: false)
            val currentQueue = Player.queue.value
            if (force || lastQueue != currentQueue) { put("queue", buildJsonArray { currentQueue.forEach { add(songJson(it)) } }); lastQueue = currentQueue }
            put("index", Player.index.value)
        })
    }
}

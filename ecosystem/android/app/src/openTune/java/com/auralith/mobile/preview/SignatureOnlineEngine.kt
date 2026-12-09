package com.auralith.mobile.preview

import android.app.Application
import android.content.Context
import android.net.Uri
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.exoplayer.source.MediaSource
import com.opentune.data.Core
import com.opentune.data.MusicRepository
import com.opentune.data.model.SearchFilter
import com.opentune.data.model.SearchResult
import com.opentune.playback.AuralithSongSources
import com.opentune.playback.toMediaItem
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout

/** The upstream catalogue and playback source are reused; Auralith owns the only MediaSession. */
@androidx.annotation.OptIn(androidx.media3.common.util.UnstableApi::class)
internal object SignatureOnlineEngine {
 val available=true
 @Volatile private var initialized=false
 @Synchronized fun initialize(context:Context){
  if(initialized)return
  // Do not initialize the upstream phone updater, usage counting or update lock.
  Core.init(context.applicationContext as Application,phone=false)
  initialized=true
 }
 fun search(query:String):List<MediaItem>{
  check(initialized)
  require(query.isNotBlank()&&query.length<=200)
  val results=runBlocking{withTimeout(25000){MusicRepository.search(query,SearchFilter.SONGS)}}
  return results.mapNotNull{result->when(result){
   is SearchResult.Track->result.song
   is SearchResult.TopTrack->result.song
   is SearchResult.Browse->null
  }}.distinctBy{it.videoId}.take(60).mapNotNull{song->
   if(!song.videoId.matches(Regex("[A-Za-z0-9_-]{11}")))return@mapNotNull null
   val upstream=song.toMediaItem()
   val uri=upstream.localConfiguration?.uri?:return@mapNotNull null
   if(uri.scheme!="opentune"||uri.authority!="track"||uri.pathSegments.size!=1||uri.lastPathSegment!=song.videoId)return@mapNotNull null
   val cover=song.thumbnailUrl?.let{runCatching{java.net.URI(it)}.getOrNull()}?.takeIf{it.scheme.equals("https",true)&&!it.host.isNullOrBlank()&&it.rawUserInfo==null&&it.rawFragment==null}?.let{Uri.parse(it.toASCIIString())}
   val id=MobileMusicSources.register(uri,cover,"opentune")
   MediaItem.Builder().setMediaId(id).setMediaMetadata(MediaMetadata.Builder()
    .setTitle(song.title.take(200)).setArtist(song.artist.take(200)).setAlbumTitle(song.albumName?.take(200)).build()).build()
  }
 }
 fun factory(context:Context):MediaSource.Factory {
  val local=DefaultMediaSourceFactory(context)
  val upstream by lazy { DefaultMediaSourceFactory(AuralithSongSources.factory(context)) }
  return object:MediaSource.Factory by local {
   override fun createMediaSource(mediaItem:MediaItem):MediaSource {
    if(!mediaItem.mediaId.startsWith("authorized-opentune:"))return local.createMediaSource(mediaItem)
    check(initialized)
    return upstream.createMediaSource(mediaItem)
   }
  }
 }
}

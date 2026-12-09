package com.auralith.mobile.preview
import android.net.Uri
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import org.json.JSONObject

/** Checkpoints never store remote sources or credentials. */
internal object MobileLocalSession {
 fun encode(item:MediaItem):JSONObject?{
  val id=item.mediaId
  val uri=Uri.parse(id)
  if(uri.scheme!="content"||uri.authority.isNullOrBlank()||id.length>8192)return null
  return JSONObject().put("id",id)
   .put("title",item.mediaMetadata.title?.toString()?.take(200)?.ifBlank{"Brano"}?:"Brano")
   .put("artist",item.mediaMetadata.artist?.toString()?.take(200).orEmpty())
   .put("album",item.mediaMetadata.albumTitle?.toString()?.take(200).orEmpty())
 }
 fun decode(saved:JSONObject,readable:(String)->Boolean):MediaItem?{
  val id=saved.optString("id")
  val uri=Uri.parse(id)
  if(uri.scheme!="content"||uri.authority.isNullOrBlank()||id.length>8192||!readable(id))return null
  return MediaItem.Builder().setMediaId(id).setUri(uri)
   .setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(uri).build())
   .setMediaMetadata(MediaMetadata.Builder()
    .setTitle(saved.optString("title","Brano").take(200))
    .setArtist(saved.optString("artist").take(200))
    .setAlbumTitle(saved.optString("album").take(200)).build()).build()
 }
 fun merge(vararg sources:List<MediaItem>):List<MediaItem> =
  sources.asSequence().flatten().distinctBy{it.mediaId}.take(2500).toList()
}

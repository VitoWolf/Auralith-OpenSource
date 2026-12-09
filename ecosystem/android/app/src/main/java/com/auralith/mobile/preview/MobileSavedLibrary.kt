package com.auralith.mobile.preview

import android.content.Context
import android.net.Uri
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import org.json.JSONArray
import org.json.JSONObject

/** Persist only device-owned content references; never streaming URLs or credentials. */
internal class MobileSavedLibrary(context:Context){
 private val prefs=context.getSharedPreferences("auralith-saved-library",Context.MODE_PRIVATE)
 private fun read(key:String):List<MediaItem>{
  return runCatching{
   val a=JSONArray(prefs.getString(key,"[]"))
   (0 until a.length().coerceAtMost(500)).mapNotNull{i->
    val x=a.getJSONObject(i);val id=x.getString("id")
    if(!id.startsWith("content:")||id.length>4096)null else MediaItem.Builder().setMediaId(id).setUri(Uri.parse(id))
     .setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(Uri.parse(id)).build())
     .setMediaMetadata(MediaMetadata.Builder().setTitle(x.optString("title","Brano")).setArtist(x.optString("artist")).setAlbumTitle(x.optString("album")).build()).build()
   }.distinctBy{it.mediaId}
  }.getOrDefault(emptyList())
 }
 private fun write(key:String,items:List<MediaItem>){
  val a=JSONArray()
  items.asSequence().filter{it.mediaId.startsWith("content:")&&it.mediaId.length<=4096}.distinctBy{it.mediaId}.take(500).forEach{
   a.put(JSONObject().put("id",it.mediaId).put("title",it.mediaMetadata.title?.toString()?.take(200)?:"Brano").put("artist",it.mediaMetadata.artist?.toString()?.take(200)?:"").put("album",it.mediaMetadata.albumTitle?.toString()?.take(200)?:""))
  }
  prefs.edit().putString(key,a.toString()).apply()
 }
 fun favorites()=read("favorites")
 fun recent()=read("recent")
 fun contains(id:String)=favorites().any{it.mediaId==id}
 fun toggle(item:MediaItem){if(!item.mediaId.startsWith("content:")||MobilePrivacy.active)return;val all=favorites();write("favorites",if(all.any{it.mediaId==item.mediaId})all.filterNot{it.mediaId==item.mediaId}else listOf(item)+all)}
 fun record(item:MediaItem){if(!item.mediaId.startsWith("content:")||MobilePrivacy.active)return;write("recent",(listOf(item)+recent()).take(50))}
}

package com.auralith.mobile.preview

import android.net.Uri
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import org.json.JSONObject

/** Streaming through the registered Jamendo application's documented Tracks API. */
internal class JamendoMusic(private val clientId:String) {
 init { require(clientId.matches(Regex("[A-Za-z0-9_-]{1,128}"))) }
 enum class Quality(val format:String,val label:String){STANDARD("mp31","Standard · MP3"),HIGH("mp32","Alta · MP3 VBR"),LOSSLESS("flac","Lossless · FLAC")}
 fun search(query:String,quality:Quality):List<MediaItem>{
  require(query.length in 1..200)
  val uri=Uri.parse("https://api.jamendo.com/v3.0/tracks/").buildUpon()
   .appendQueryParameter("client_id",clientId)
   .appendQueryParameter("format","json")
   .appendQueryParameter("limit","60")
   .appendQueryParameter("search",query)
   .appendQueryParameter("audioformat",quality.format)
   .appendQueryParameter("imagesize","500")
   .build()
  return parse(MobileMusicServer.readHttps(uri,2*1024*1024))
 }
 companion object {
  private fun https(value:String):Uri? {
   if(value.length>4096)return null
   val p=runCatching{java.net.URI(value)}.getOrNull()?:return null
   return if(p.scheme.equals("https",true)&&!p.host.isNullOrBlank()&&p.rawUserInfo==null&&p.rawFragment==null)Uri.parse(p.toASCIIString()) else null
  }
  internal fun parse(data:ByteArray):List<MediaItem>{
   require(data.size<=2*1024*1024)
   val root=JSONObject(String(data,Charsets.UTF_8))
   require(root.getJSONObject("headers").optString("status")=="success"){"Jamendo non disponibile. Verifica il Client ID."}
   val rows=root.getJSONArray("results")
   val results=mutableListOf<MediaItem>();val ids=mutableSetOf<String>()
   for(i in 0 until rows.length().coerceAtMost(60)){
    val r=rows.optJSONObject(i)?:continue
    val id=r.optString("id");if(!id.matches(Regex("[0-9]{1,30}"))||!ids.add(id))continue
    val stream=https(r.optString("audio"))?:continue
    val cover=https(r.optString("image"))?:https(r.optString("album_image"))
    val key=MobileMusicSources.register(stream,cover,"jamendo")
    val metadata=MediaMetadata.Builder().setTitle(r.optString("name").take(200).ifBlank{"Brano"})
     .setArtist(r.optString("artist_name").take(200)).setAlbumTitle(r.optString("album_name").take(200)).build()
    results.add(MediaItem.Builder().setMediaId(key).setMediaMetadata(metadata).build())
   }
   return results
  }
 }
}

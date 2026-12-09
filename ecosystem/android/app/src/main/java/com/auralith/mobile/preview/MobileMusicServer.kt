package com.auralith.mobile.preview

import android.net.Uri
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import java.net.URI
import java.net.URL
import java.security.MessageDigest
import java.security.SecureRandom
import javax.net.ssl.HttpsURLConnection
import org.json.JSONObject
import java.io.ByteArrayOutputStream

/** Official Subsonic/OpenSubsonic API; no public catalogue or relay is assumed. */
internal class MobileMusicServer(address:String, private val user:String, private val password:String) {
 private val base:Uri
 private data class DownloadTrack(val id:String,val suffix:String)
 private val downloadable=LinkedHashMap<String,DownloadTrack>()
 init {
  val parsed=URI(address.trim())
  require(parsed.scheme.equals("https",true)&&!parsed.host.isNullOrBlank()&&parsed.rawUserInfo==null&&parsed.rawQuery==null&&parsed.rawFragment==null){"Server HTTPS non valido"}
  require(user.isNotBlank()&&user.length<=200&&password.isNotEmpty()&&password.length<=512){"Credenziali non valide"}
  base=Uri.parse(parsed.toASCIIString().trimEnd('/'))
 }
 private fun endpoint(method:String,vararg params:Pair<String,String>):Uri{
  require(method in setOf("ping","search3","stream","getCoverArt","download"))
  val salt=ByteArray(12).also{SecureRandom().nextBytes(it)}.joinToString(""){ "%02x".format(it.toInt() and 255) }
  val token=MessageDigest.getInstance("MD5").digest((password+salt).toByteArray(Charsets.UTF_8)).joinToString(""){"%02x".format(it.toInt() and 255)}
  val builder=base.buildUpon().appendPath("rest").appendPath("$method.view").appendQueryParameter("u",user).appendQueryParameter("t",token).appendQueryParameter("s",salt).appendQueryParameter("v","1.16.1").appendQueryParameter("c","Auralith").appendQueryParameter("f","json")
  for((key,value) in params)builder.appendQueryParameter(key,value)
  return builder.build()
 }
 private fun json(method:String,vararg params:Pair<String,String>):JSONObject{
  val bytes=readHttps(endpoint(method,*params),2*1024*1024)
  val response=JSONObject(String(bytes,Charsets.UTF_8)).getJSONObject("subsonic-response")
  require(response.optString("status")=="ok"){"Il server musicale ha rifiutato la richiesta. Controlla account e autorizzazioni."}
  return response
 }
 fun ping(){json("ping")}
 fun search(query:String,quality:ServerAudioQuality=ServerAudioQuality.ORIGINAL):List<MediaItem>{
  require(query.isNotBlank()&&query.length<=200){"Inserisci una ricerca valida"}
  val response=json("search3","query" to query,"artistCount" to "0","albumCount" to "0","songCount" to "60")
  val songs=response.optJSONObject("searchResult3")?.optJSONArray("song")?:return emptyList()
  val result=mutableListOf<MediaItem>();val ids=mutableSetOf<String>()
  for(i in 0 until songs.length().coerceAtMost(60)){
   val song=songs.optJSONObject(i)?:continue
   val id=song.optString("id");if(id.isBlank()||id.length>512||!ids.add(id)||song.optBoolean("isVideo",false))continue
   val title=song.optString("title").take(200).ifBlank{"Brano"}
   val artist=song.optString("artist").take(200);val album=song.optString("album").take(200)
   val cover=song.optString("coverArt").takeIf{it.isNotBlank()&&it.length<=512}?.let{endpoint("getCoverArt","id" to it,"size" to "512")}
   val source=endpoint("stream","id" to id,*quality.parameters())
   // The session gets an opaque reference, not a credential-bearing URL.
   val localId=MobileMusicSources.register(source,cover)
   val suffix=song.optString("suffix").lowercase(java.util.Locale.ROOT)
   synchronized(downloadable){if(MobileOfflineFiles.mimeFor(suffix)!=null)downloadable[localId]=DownloadTrack(id,suffix);while(downloadable.size>1000)downloadable.remove(downloadable.keys.first())}
   result.add(MediaItem.Builder().setMediaId(localId).setMediaMetadata(MediaMetadata.Builder().setTitle(title).setArtist(artist).setAlbumTitle(album).build()).build())
  }
  return result
 }
 fun canDownload(id:String):Boolean=synchronized(downloadable){downloadable.containsKey(id)}
 fun downloadOriginal(context:android.content.Context,item:MediaItem,cancelled:()->Boolean,progress:(Long,Long)->Unit):MediaItem{
  val track=synchronized(downloadable){downloadable[item.mediaId]}?:error("Risultato non più disponibile")
  return MobileOfflineFiles.save(context,endpoint("download","id" to track.id),item,track.suffix,cancelled,progress)
 }
 companion object {
  fun readHttps(uri:Uri,limit:Int):ByteArray{
   require(uri.scheme.equals("https",true)&&!uri.host.isNullOrBlank())
   val c=URL(uri.toString()).openConnection() as HttpsURLConnection
   c.instanceFollowRedirects=false;c.connectTimeout=10000;c.readTimeout=12000;c.useCaches=false
   try{
    require(c.responseCode in 200..299){"Server musicale non disponibile"}
    return c.inputStream.use{input->val out=ByteArrayOutputStream();val buffer=ByteArray(8192);while(true){val n=input.read(buffer);if(n<0)break;require(out.size()+n<=limit){"Risposta troppo grande"};out.write(buffer,0,n)};out.toByteArray()}
   }finally{c.disconnect()}
  }
 }
}
internal object MobileMusicSources {
 private data class Source(val stream:Uri,val cover:Uri?)
 private val sources=LinkedHashMap<String,Source>()
 @Synchronized fun register(stream:Uri,cover:Uri?,provider:String="subsonic"):String{
  require(provider in setOf("subsonic","jamendo","opentune"))
  val id="authorized-"+provider+":"+java.util.UUID.randomUUID()
  sources[id]=Source(stream,cover)
  while(sources.size>1000)sources.remove(sources.keys.first())
  return id
 }
 @Synchronized fun stream(id:String):Uri?=sources[id]?.stream
 @Synchronized fun cover(id:String):Uri?=sources[id]?.cover
 @Synchronized fun clear(provider:String){sources.keys.removeAll{it.startsWith("authorized-"+provider+":")}}
}

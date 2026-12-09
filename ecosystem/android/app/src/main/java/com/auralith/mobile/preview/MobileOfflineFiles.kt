package com.auralith.mobile.preview

import android.content.ContentValues
import android.content.Context
import android.media.MediaExtractor
import android.media.MediaFormat
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import androidx.media3.common.MediaItem
import java.net.URL
import javax.net.ssl.HttpsURLConnection

/** Original-file endpoint on the user's own Subsonic server; never copies a provider stream cache. */
internal object MobileOfflineFiles {
 const val PATH="Music/Auralith Offline/"
 const val MAX_BYTES=512L*1024*1024
 fun mimeFor(suffix:String):String?=when(suffix.lowercase(java.util.Locale.ROOT)){
  "flac"->"audio/flac";"mp3"->"audio/mpeg";"m4a","aac"->if(suffix.equals("m4a",true))"audio/mp4" else "audio/aac";"ogg","oga"->"audio/ogg";"opus"->"audio/opus";"wav"->"audio/wav";"alac"->"audio/mp4";else->null
 }
 fun save(context:Context,source:Uri,track:MediaItem,suffix:String,cancelled:()->Boolean,progress:(Long,Long)->Unit):MediaItem {
  require(Build.VERSION.SDK_INT>=29){"Salvataggio offline disponibile da Android 10"}
  require(track.mediaId.startsWith("authorized-subsonic:")&&source.scheme=="https"&&source.host!=null&&source.userInfo==null&&source.fragment==null)
  val mime=mimeFor(suffix)?:error("Formato audio non supportato")
  val resolver=context.contentResolver
  val title=track.mediaMetadata.title?.toString()?.take(160)?.ifBlank{"Brano"}?:"Brano"
  val artist=track.mediaMetadata.artist?.toString()?.take(160).orEmpty()
  val safe=(title+" - "+artist).replace(Regex("[^\\p{L}\\p{N} ._-]"),"_").trim(' ','.').take(100).ifBlank{"Auralith"}
  val filename=safe+"-"+java.util.UUID.randomUUID().toString().take(8)+"."+suffix.lowercase(java.util.Locale.ROOT)
  val connection=URL(source.toString()).openConnection() as HttpsURLConnection
  connection.instanceFollowRedirects=false;connection.connectTimeout=10000;connection.readTimeout=15000;connection.useCaches=false
  var pending:Uri?=null
  fun check(){if(cancelled()||Thread.currentThread().isInterrupted||MobilePrivacy.active)throw java.io.InterruptedIOException("Download annullato")}
  try{
   check()
   require(connection.responseCode in 200..299){"Download non autorizzato o non disponibile sul server"}
   val kind=connection.contentType?.substringBefore(';')?.lowercase(java.util.Locale.ROOT).orEmpty()
   require(kind.startsWith("audio/")||kind in setOf("application/octet-stream","application/ogg")){"Risposta non audio"}
   val expected=connection.contentLengthLong
   require(expected<0||expected in 1..MAX_BYTES){"File troppo grande"}
   val uri=resolver.insert(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,ContentValues().apply{
    put(MediaStore.Audio.Media.DISPLAY_NAME,filename);put(MediaStore.Audio.Media.MIME_TYPE,mime)
    put(MediaStore.Audio.Media.TITLE,title);put(MediaStore.Audio.Media.ARTIST,artist)
    put(MediaStore.Audio.Media.ALBUM,track.mediaMetadata.albumTitle?.toString()?.take(160).orEmpty())
    put(MediaStore.Audio.Media.RELATIVE_PATH,PATH);put(MediaStore.Audio.Media.IS_PENDING,1)
   })?:error("Impossibile creare file offline")
   pending=uri
   var total=0L;var last=0L
   connection.inputStream.use{input->requireNotNull(resolver.openOutputStream(uri,"w")).use{out->
    val buffer=ByteArray(65536)
    while(true){
     check();val n=input.read(buffer);if(n<0)break
     total+=n;require(total<=MAX_BYTES){"File troppo grande"};out.write(buffer,0,n)
     val now=android.os.SystemClock.elapsedRealtime();if(now-last>=250){last=now;progress(total,expected)}
    }
   }}
   check();require(total>0&&(expected<0||expected==total)){"Download incompleto"}
   // Reject an XML/JSON/error page or malformed non-audio response before publishing.
   val extractor=MediaExtractor()
   try{
    requireNotNull(resolver.openFileDescriptor(uri,"r")).use{fd->extractor.setDataSource(fd.fileDescriptor)}
    require((0 until extractor.trackCount).any{i->extractor.getTrackFormat(i).getString(MediaFormat.KEY_MIME)?.startsWith("audio/")==true}){"File audio non riconosciuto"}
   }finally{extractor.release()}
   check()
   require(resolver.update(uri,ContentValues().apply{put(MediaStore.Audio.Media.IS_PENDING,0)},null,null)==1){"Salvataggio non riuscito"}
   pending=null;runCatching{progress(total,total)}
   return MediaItem.Builder().setMediaId(uri.toString()).setUri(uri).setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(uri).build()).setMediaMetadata(track.mediaMetadata).build()
  }finally{pending?.let{runCatching{resolver.delete(it,null,null)}};connection.disconnect()}
 }
 fun list(context:Context):List<MediaItem>{
  if(Build.VERSION.SDK_INT<29)return emptyList()
  val result=mutableListOf<MediaItem>()
  val columns=arrayOf(MediaStore.Audio.Media._ID,MediaStore.Audio.Media.TITLE,MediaStore.Audio.Media.ARTIST,MediaStore.Audio.Media.ALBUM)
  context.contentResolver.query(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,columns,
   "${MediaStore.Audio.Media.RELATIVE_PATH}=? AND ${MediaStore.Audio.Media.IS_PENDING}=0",arrayOf(PATH),MediaStore.Audio.Media.DATE_ADDED+" DESC")?.use{c->
    while(c.moveToNext()&&result.size<500){
     val uri=android.content.ContentUris.withAppendedId(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,c.getLong(0))
     val metadata=androidx.media3.common.MediaMetadata.Builder().setTitle(c.getString(1)?:"Brano").setArtist(c.getString(2)).setAlbumTitle(c.getString(3)).build()
     result.add(MediaItem.Builder().setMediaId(uri.toString()).setUri(uri).setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(uri).build()).setMediaMetadata(metadata).build())
    }
   }
  return result
 }
}

package com.auralith.mobile.preview
import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.util.LruCache
import androidx.media3.common.MediaItem

/** In-memory, bounded artwork cache. Never persists signed provider URLs or private thumbnails. */
internal class MobileArtwork(private val context:Context){
 data class Request(val id:String,val local:Uri?,val remote:Uri?)
 private val cache=object:LruCache<String,Bitmap>(12*1024*1024){
  override fun sizeOf(key:String,value:Bitmap)=value.allocationByteCount
 }
 fun request(item:MediaItem):Request?{
  val id=item.mediaId
  val local=(item.requestMetadata.mediaUri?:id.takeIf{it.startsWith("content:")}?.let(Uri::parse))?.takeIf{it.scheme=="content"}
  val remote=MobileMusicSources.cover(id)?.takeIf{it.scheme=="https"}
  return if(local==null&&remote==null)null else Request(id,local,remote)
 }
 private fun key(r:Request,size:Int)=r.id+"@"+size
 fun cached(r:Request,size:Int)=cache.get(key(r,size))
 fun load(r:Request,size:Int):Bitmap?{
  cached(r,size)?.let{return it}
  val bytes=if(r.remote!=null)MobileMusicServer.readHttps(r.remote,4*1024*1024) else {
   val retriever=MediaMetadataRetriever()
   try{retriever.setDataSource(context,requireNotNull(r.local));retriever.embeddedPicture?:return null}finally{retriever.release()}
  }
  if(bytes.size>8*1024*1024)return null
  val bounds=BitmapFactory.Options().apply{inJustDecodeBounds=true}
  BitmapFactory.decodeByteArray(bytes,0,bytes.size,bounds)
  val scale=sampleSize(bounds.outWidth,bounds.outHeight,size)?:return null
  val bitmap=BitmapFactory.decodeByteArray(bytes,0,bytes.size,BitmapFactory.Options().apply{inSampleSize=scale})?:return null
  if(!MobilePrivacy.active)cache.put(key(r,size),bitmap)
  return bitmap
 }
 fun clear(){cache.evictAll()}
 companion object{
  fun sampleSize(width:Int,height:Int,maxDimension:Int):Int?{
   if(width !in 1..16000||height !in 1..16000||maxDimension !in 64..1024)return null
   var scale=1
   while(width/scale>maxDimension||height/scale>maxDimension)scale*=2
   return scale
  }
 }
}

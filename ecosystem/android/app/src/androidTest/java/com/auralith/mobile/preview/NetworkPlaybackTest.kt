package com.auralith.mobile.preview

import android.content.ComponentName
import android.net.Uri
import android.os.Build
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import java.security.MessageDigest
import java.util.concurrent.TimeUnit

/** Live network checks; kept separate from deterministic, offline instrumentation. */
@RunWith(AndroidJUnit4::class)
class NetworkPlaybackTest {
 private val sample=Uri.parse("https://assets.science.nasa.gov/content/dam/science/psd/photojournal/pia/pia16/pia16881/PIA16881.wav")
 private val metadata=MediaMetadata.Builder().setTitle("Sounds of the Ancient Universe").setArtist("NASA").build()
 private fun withController(block:(MediaController)->Unit){
  val inst=InstrumentationRegistry.getInstrumentation()
  val context=inst.targetContext
  ActivityScenario.launch(MainActivity::class.java).use{
   var f:com.google.common.util.concurrent.ListenableFuture<MediaController>?=null
   inst.runOnMainSync{f=MediaController.Builder(context,SessionToken(context,ComponentName(context,PlaybackService::class.java))).buildAsync()}
   val c=f!!.get(25,TimeUnit.SECONDS)
   try{block(c)}finally{inst.runOnMainSync{c.stop();c.clearMediaItems();c.release()}}
  }
 }
 private fun plays(c:MediaController,item:MediaItem){
  val inst=InstrumentationRegistry.getInstrumentation()
  inst.runOnMainSync{c.setMediaItem(item);c.prepare();c.play()}
  var played=false;var failure:String?=null
  for(attempt in 0 until 120){
   Thread.sleep(250)
   inst.runOnMainSync{
    failure=c.playerError?.errorCodeName
    played=c.currentMediaItem?.mediaId==item.mediaId&&c.isPlaying&&c.currentPosition>=600
   }
   if(played||failure!=null)break
  }
  assertNull("Actual Media3 error",failure)
  assertTrue("Playback clock did not advance for the requested item",played)
 }
 @Test fun streamsAuthorizedPublicAudioOverHttps(){
  val item=MediaItem.Builder().setMediaId("authorized-stream:qa-nasa").setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(sample).build()).setMediaMetadata(metadata).build()
  withController{plays(it,item)}
 }
 @Test fun downloadsOriginalAndPlaysLocalCopy(){
  assertTrue("Android 10+ required for MediaStore download QA",Build.VERSION.SDK_INT>=29)
  val context=InstrumentationRegistry.getInstrumentation().targetContext
  val old=MobilePrivacy.active;MobilePrivacy.active=false
  var saved:MediaItem?=null
  try{
   // Public-domain NASA fixture exercises the exact original-file transfer/validation path.
   // No provider credentials or commercial music is required.
   val track=MediaItem.Builder().setMediaId("authorized-subsonic:qa-nasa").setMediaMetadata(metadata).build()
   saved=MobileOfflineFiles.save(context,sample,track,"wav",{false},{_,_->})
   val local=saved
   val uri=Uri.parse(local.mediaId)
   val digest=MessageDigest.getInstance("SHA-1")
   var count=0L
   requireNotNull(context.contentResolver.openInputStream(uri)).use{input->
    val buf=ByteArray(8192)
    while(true){val n=input.read(buf);if(n<0)break;digest.update(buf,0,n);count+=n}
   }
   assertEquals(1764044L,count)
   assertEquals("f99ceafe8954125965ac4808f8a2e716dd8f5093",digest.digest().joinToString(""){"%02x".format(it.toInt() and 255)})
   assertTrue(MobileOfflineFiles.list(context).any{it.mediaId==local.mediaId})
   withController{plays(it,local)}
   val before=MobileOfflineFiles.list(context).map{it.mediaId}.toSet()
   assertTrue(runCatching{MobileOfflineFiles.save(context,sample,track,"wav",{true},{_,_->})}.isFailure)
   assertEquals(before,MobileOfflineFiles.list(context).map{it.mediaId}.toSet())
  }finally{saved?.let{context.contentResolver.delete(Uri.parse(it.mediaId),null,null)};MobilePrivacy.active=old}
 }
 @Test fun integratedCatalogSearchReturnsExactRegisteredIdentity(){
  assertTrue("This test requires the integrated OpenTune APK",SignatureOnlineEngine.available)
  val inst=InstrumentationRegistry.getInstrumentation()
  val context=inst.targetContext
  val old=MobilePrivacy.active;MobilePrivacy.active=false
  try{
   inst.runOnMainSync{SignatureOnlineEngine.initialize(context)}
   val results=SignatureOnlineEngine.search("NASA Apollo 11")
   assertTrue("Live catalogue returned no usable tracks",results.isNotEmpty())
   results.forEach{item->
    assertTrue(item.mediaId.startsWith("authorized-opentune:"))
    assertTrue(!item.mediaMetadata.title.isNullOrBlank())
    val uri=requireNotNull(MobileMusicSources.stream(item.mediaId))
    assertEquals("opentune",uri.scheme);assertEquals("track",uri.authority)
    assertTrue(uri.lastPathSegment?.matches(Regex("[A-Za-z0-9_-]{11}"))==true)
   }
  }finally{MobileMusicSources.clear("opentune");MobilePrivacy.active=old}
 }
}

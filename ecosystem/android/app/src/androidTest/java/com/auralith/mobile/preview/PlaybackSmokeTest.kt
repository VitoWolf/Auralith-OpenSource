package com.auralith.mobile.preview

import android.content.ComponentName
import android.content.ContentValues
import android.os.Build
import android.provider.MediaStore
import androidx.media3.common.MediaItem
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.*
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.TimeUnit

@RunWith(AndroidJUnit4::class)
class PlaybackSmokeTest {
 @Test fun signatureDesignUsesArtworkHueAndSquareResponsiveLayout(){
  val red=android.graphics.Bitmap.createBitmap(32,32,android.graphics.Bitmap.Config.ARGB_8888)
  val blue=android.graphics.Bitmap.createBitmap(32,32,android.graphics.Bitmap.Config.ARGB_8888)
  try{
   red.eraseColor(android.graphics.Color.rgb(204,45,75));blue.eraseColor(android.graphics.Color.rgb(25,92,205))
   val r=MobileSignatureDesign.accent(red);val b=MobileSignatureDesign.accent(blue)
   assertTrue(android.graphics.Color.red(r)>android.graphics.Color.blue(r))
   assertTrue(android.graphics.Color.blue(b)>android.graphics.Color.red(b))
   assertNotEquals(r,b)
   red.eraseColor(android.graphics.Color.BLACK);assertEquals(MobileSignatureDesign.defaultAccent,MobileSignatureDesign.accent(red))
  }finally{red.recycle();blue.recycle()}
  assertFalse(MobileSignatureDesign.wide(390));assertTrue(MobileSignatureDesign.wide(1200))
  assertTrue(MobileSignatureDesign.artworkSize(390,false)<=340)
  assertTrue(MobileSignatureDesign.artworkSize(1200,true)<=260)
  val frame=android.graphics.Bitmap.createBitmap(96,96,android.graphics.Bitmap.Config.ARGB_8888)
  try{
   val canvas=android.graphics.Canvas(frame)
   for(style in 0..3){
    val surface=SignatureLiquidGlass(android.graphics.Color.MAGENTA,100f,style)
    surface.setBounds(0,0,96,96);surface.draw(canvas)
    assertTrue(android.graphics.Color.alpha(frame.getPixel(48,48))>0)
    surface.setBounds(0,0,0,0);surface.draw(canvas)
   }
  }finally{frame.recycle()}
  ActivityScenario.launch(MainActivity::class.java).use{scenario->
   scenario.onActivity{activity->
    fun find(view:android.view.View,description:String):android.view.View?{
     if(view.contentDescription?.toString()==description)return view
     if(view is android.view.ViewGroup)for(i in 0 until view.childCount){val result=find(view.getChildAt(i),description);if(result!=null)return result}
     return null
    }
    val root=activity.window.decorView
    val art=requireNotNull(find(root,"Cornice copertina quadrata"))
    assertEquals(art.layoutParams.width,art.layoutParams.height)
    assertTrue(art.layoutParams.width>0)
    assertNotNull(find(root,"Player Signature"))
    assertTrue(find(root,"Riproduci o metti in pausa") is SignatureIconButton)
    assertTrue(find(root,"Brano successivo") is SignatureIconButton)
    val width=activity.resources.configuration.screenWidthDp
    val isWide=MobileSignatureDesign.wide(width)
    val expected=InstrumentationRegistry.getArguments().getString("auralithLayout")
    if(expected=="tablet")assertTrue("Tablet branch must be exercised: width="+width,isWide)
    if(expected=="phone")assertFalse("Phone branch must be exercised: width="+width,isWide)
    if(isWide)assertNotNull(find(root,"Navigazione tablet")) else assertNull(find(root,"Navigazione tablet"))
    assertEquals("Auralith",activity.applicationInfo.loadLabel(activity.packageManager).toString())
    assertEquals(com.auralith.mobile.preview.R.drawable.auralith_brand,activity.applicationInfo.icon)
   }
  }
 }

 @Test fun localSessionPreservesMetadataAndRejectsRemoteReferences(){
  val id="content://media/external/audio/media/77"
  val item=MediaItem.Builder().setMediaId(id).setMediaMetadata(androidx.media3.common.MediaMetadata.Builder().setTitle("Test").setArtist("Artist").setAlbumTitle("Album").build()).build()
  val encoded=requireNotNull(MobileLocalSession.encode(item))
  val decoded=requireNotNull(MobileLocalSession.decode(encoded){it==id})
  assertEquals(id,decoded.mediaId)
  assertEquals("Artist",decoded.mediaMetadata.artist.toString())
  assertEquals("Album",decoded.mediaMetadata.albumTitle.toString())
  assertEquals(id,decoded.requestMetadata.mediaUri.toString())
  assertNull(MobileLocalSession.decode(encoded){false})
  assertNull(MobileLocalSession.encode(MediaItem.Builder().setMediaId("authorized-subsonic:test").build()))
  assertNull(MobileLocalSession.decode(org.json.JSONObject().put("id","https://example.org/a?token=secret")){true})
  val legacy=org.json.JSONObject().put("id",id).put("title","Legacy")
  assertEquals("Legacy",MobileLocalSession.decode(legacy){true}?.mediaMetadata?.title.toString())
  val second=MediaItem.Builder().setMediaId("content://documents/audio/88").build()
  assertEquals(listOf(id,second.mediaId),MobileLocalSession.merge(listOf(item),listOf(second,item)).map{it.mediaId})
 }

 @Test fun diagnosticsRedactUrlsAndCatchExpiredReferences(){
  val error=androidx.media3.common.PlaybackException("https://example.com/?token=secret",java.io.IOException("password=secret"),androidx.media3.common.PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_FAILED)
  val summary=MobilePlaybackDiagnostics.errorSummary(error)
  assertTrue(summary.contains("NETWORK_CONNECTION_FAILED"))
  assertTrue(summary.contains("IOException"))
  assertFalse(summary.contains("secret"))
  assertFalse(summary.contains("example.com"))
  val local=MediaItem.Builder().setMediaId("content://media/external/audio/media/1").build()
  assertNull(MobilePlaybackDiagnostics.requestError(local))
  val remote=MediaItem.Builder().setMediaId("authorized-opentune:expired").build()
  assertNotNull(MobilePlaybackDiagnostics.requestError(remote))
  assertEquals("OpenTune",MobilePlaybackDiagnostics.provider(remote.mediaId))
 }

 @Test fun artworkSamplingIsBounded(){
  assertEquals(1,MobileArtwork.sampleSize(128,128,128))
  assertEquals(8,MobileArtwork.sampleSize(4096,4096,600))
  assertEquals(16,MobileArtwork.sampleSize(2000,300,128))
  assertNull(MobileArtwork.sampleSize(-1,500,128))
  assertNull(MobileArtwork.sampleSize(20000,500,128))
 }

 @Test fun lyricsFollowPlaybackClockAndOffset(){
  val lines=MobileLyrics.parse("[offset:-100]\n[00:02.30]Seconda\n[00:01.2][00:03.005]Prima\n[ar:Artist]")
  assertEquals(listOf(1100L,2200L,2905L),lines.map{it.timeMs})
  assertEquals(-1,MobileLyrics.active(lines,1099))
  assertEquals(0,MobileLyrics.active(lines,1100))
  assertEquals(1,MobileLyrics.active(lines,2500))
  assertEquals(2,MobileLyrics.active(lines,9000))
  assertTrue(runCatching{MobileLyrics.parse("No timestamps")}.isFailure)
  assertTrue(runCatching{MobileLyrics.parse("x".repeat(262145))}.isFailure)
 }

 @Test fun audioQualityReflectsActualFormatAndOriginalPolicy(){
  val a=androidx.media3.common.Format.Builder().setSampleMimeType("audio/flac").setSampleRate(96000).setChannelCount(2).build()
  val b=androidx.media3.common.Format.Builder().setSampleMimeType("audio/mp4a-latm").setAverageBitrate(320000).setSampleRate(44100).build()
  assertTrue(MobileAudioQuality.describe(a).contains("FLAC · Lossless"))
  assertTrue(MobileAudioQuality.describe(a).contains("96,0 kHz"))
  assertFalse(MobileAudioQuality.describe(b).contains("Lossless"))
  assertTrue(MobileAudioQuality.describe(b).contains("320 kbps"))
  assertEquals(mapOf("format" to "raw"),ServerAudioQuality.ORIGINAL.parameters().toMap())
  assertEquals(mapOf("maxBitRate" to "320"),ServerAudioQuality.HIGH.parameters().toMap())
  assertEquals("audio/flac",MobileOfflineFiles.mimeFor("FLAC"))
  assertNull(MobileOfflineFiles.mimeFor("html"))
 }
 @Test fun jamendoUsesOnlyAuthorizedHttpsStream(){
  val json="""{"headers":{"status":"success"},"results":[{"id":"1","name":"QA","artist_name":"Artist","audio":"https://example.com/audio.flac","image":"https://example.com/cover.jpg"},{"id":"2","name":"Unsafe","audio":"http://example.com/audio.mp3"},{"id":"3","name":"Credentials","audio":"https://user:pass@example.com/audio.mp3"},{"id":"1","name":"Duplicate","audio":"https://example.com/duplicate.mp3"}]}"""
  val tracks=JamendoMusic.parse(json.toByteArray())
  assertEquals(1,tracks.size)
  val item=tracks.single()
  assertTrue(item.mediaId.startsWith("authorized-jamendo:"))
  assertEquals("QA",item.mediaMetadata.title.toString())
  assertNull(item.localConfiguration)
  assertEquals("https://example.com/audio.flac",MobileMusicSources.stream(item.mediaId).toString())
  assertEquals("https://example.com/cover.jpg",MobileMusicSources.cover(item.mediaId).toString())
  MobileMusicSources.clear("jamendo")
  assertNull(MobileMusicSources.stream(item.mediaId))
 }
 @Test fun savedLibraryExcludesRemoteAndPrivateTracks(){
  val context=InstrumentationRegistry.getInstrumentation().targetContext
  val prefs=context.getSharedPreferences("auralith-saved-library",android.content.Context.MODE_PRIVATE)
  val old=MobilePrivacy.active
  prefs.edit().clear().commit()
  try{
   MobilePrivacy.active=false
   val library=MobileSavedLibrary(context)
   val local=MediaItem.Builder().setMediaId("content://media/external/audio/media/999999").setUri("content://media/external/audio/media/999999").build()
   val remote=MediaItem.Builder().setMediaId("authorized-jamendo:test").build()
   library.toggle(local);library.record(local);library.toggle(remote);library.record(remote)
   assertEquals(listOf(local.mediaId),library.favorites().map{it.mediaId})
   assertEquals(listOf(local.mediaId),library.recent().map{it.mediaId})
   MobilePrivacy.active=true
   library.toggle(local)
   assertTrue(library.contains(local.mediaId))
   MobilePrivacy.active=false
   library.toggle(local)
   assertTrue(library.favorites().isEmpty())
  }finally{MobilePrivacy.active=old;prefs.edit().clear().commit()}
 }

 @Test fun resolvesControllerUriAndAdvancesAudioClock(){
  assumeTrue(Build.VERSION.SDK_INT>=29)
  val instrumentation=InstrumentationRegistry.getInstrumentation()
  val context=instrumentation.targetContext
  val resolver=context.contentResolver
  val uri=requireNotNull(resolver.insert(MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,ContentValues().apply{
   put(MediaStore.Audio.Media.DISPLAY_NAME,"auralith-qa-"+System.nanoTime()+".wav")
   put(MediaStore.Audio.Media.MIME_TYPE,"audio/wav")
   put(MediaStore.Audio.Media.RELATIVE_PATH,"Music/AuralithQA")
   put(MediaStore.Audio.Media.IS_PENDING,1)
  }))
  try{
   // A synthetic PCM signal, not a downloaded song.
   val samples=16000*4
   val bytes=ByteBuffer.allocate(44+samples*2).order(ByteOrder.LITTLE_ENDIAN)
   bytes.put("RIFF".toByteArray()).putInt(36+samples*2).put("WAVEfmt ".toByteArray()).putInt(16)
   bytes.putShort(1.toShort()).putShort(1.toShort()).putInt(16000).putInt(32000).putShort(2.toShort()).putShort(16.toShort())
   bytes.put("data".toByteArray()).putInt(samples*2)
   repeat(samples){i->bytes.putShort((1000*kotlin.math.sin(i*2.0*Math.PI*440/16000)).toInt().toShort())}
   resolver.openOutputStream(uri)!!.use{it.write(bytes.array())}
   resolver.update(uri,ContentValues().apply{put(MediaStore.Audio.Media.IS_PENDING,0)},null,null)
   ActivityScenario.launch(MainActivity::class.java).use{
    var future:com.google.common.util.concurrent.ListenableFuture<MediaController>?=null
    instrumentation.runOnMainSync{future=MediaController.Builder(context,SessionToken(context,ComponentName(context,PlaybackService::class.java))).buildAsync()}
    val controller=future!!.get(15,TimeUnit.SECONDS)
    try{
     instrumentation.runOnMainSync{
      // Deliberately omit localConfiguration to exercise the resolver.
      val requested=MediaItem.Builder().setMediaId(uri.toString()).setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(uri).build()).build()
      controller.setMediaItem(requested);controller.prepare();controller.play()
     }
     var success=false;var failure:String?=null
     for(i in 0 until 60){
      Thread.sleep(200)
      instrumentation.runOnMainSync{failure=controller.playerError?.errorCodeName;success=controller.playbackState==Player.STATE_READY&&controller.currentPosition>350}
      if(success||failure!=null)break
     }
     assertNull("Playback error",failure);assertTrue("Actual playback clock did not advance",success)
    }finally{instrumentation.runOnMainSync{controller.stop();controller.clearMediaItems();controller.release()}}
   }
  }finally{resolver.delete(uri,null,null)}
 }
}

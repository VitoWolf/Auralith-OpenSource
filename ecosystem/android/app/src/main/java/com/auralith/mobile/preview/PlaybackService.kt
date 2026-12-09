package com.auralith.mobile.preview
import android.app.PendingIntent
import android.content.Intent
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.MediaItem
import androidx.media3.common.Player
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.session.MediaSession
import androidx.media3.session.MediaSessionService
import androidx.media3.common.util.UnstableApi
import com.google.common.util.concurrent.Futures
import com.google.common.util.concurrent.ListenableFuture
import org.json.JSONArray
import org.json.JSONObject

@androidx.annotation.OptIn(UnstableApi::class)
class PlaybackService : MediaSessionService() {
 private var session: MediaSession? = null
 private val handler=Handler(Looper.getMainLooper())
 private val prefs get()=getSharedPreferences("auralith-local-session",MODE_PRIVATE)
 private var deadline=0L
 private var lastSave=0L
 private val tick=object:Runnable{override fun run(){val p=session?.player?:return;val now=SystemClock.elapsedRealtime();if(deadline>0&&now>=deadline){deadline=0;p.pause();prefs.edit().remove("sleepDeadline").apply()};if(now-lastSave>=5000){save(p);lastSave=now};handler.postDelayed(this,1000)}}
 private fun save(p:Player){if(MobilePrivacy.active)return;if(p.mediaItemCount==0||p.currentMediaItem?.mediaId?.startsWith("authorized-")==true)return;val items=JSONArray();for(i in 0 until p.mediaItemCount.coerceAtMost(500)){val m=p.getMediaItemAt(i);items.put(MobileLocalSession.encode(m)?:return)};val data=JSONObject().put("items",items).put("index",p.currentMediaItemIndex).put("position",p.currentPosition.coerceAtLeast(0)).put("shuffle",p.shuffleModeEnabled).put("repeat",p.repeatMode);prefs.edit().putString("session",data.toString()).apply()}
 private fun restore(p:ExoPlayer){try{val raw=prefs.getString("session",null)?:return;val data=JSONObject(raw);val items=data.getJSONArray("items");if(items.length() !in 1..500)return;val permissions=contentResolver.persistedUriPermissions.filter{it.isReadPermission}.map{it.uri.toString()}.toSet();val restored=mutableListOf<MediaItem>();var index=0;val requested=data.optInt("index",0);var found=false;for(i in 0 until items.length()){val t=items.optJSONObject(i)?:continue;val item=MobileLocalSession.decode(t){id->(id in permissions||id.startsWith("content://media/"))&&runCatching{contentResolver.openFileDescriptor(Uri.parse(id),"r")?.use{true}?:false}.getOrDefault(false)}?:continue;if(i==requested){index=restored.size;found=true};restored.add(item)};if(restored.isEmpty())return;p.setMediaItems(restored,index.coerceIn(restored.indices),if(found)data.optLong("position",0).coerceIn(0,86400000) else 0);p.shuffleModeEnabled=data.optBoolean("shuffle",false);p.repeatMode=data.optInt("repeat",0).coerceIn(0,2);p.prepare();p.playWhenReady=false}catch(_:Exception){}}
 override fun onCreate() {
  super.onCreate()
  val player = ExoPlayer.Builder(this).setMediaSourceFactory(SignatureOnlineEngine.factory(this)).build()
  player.setAudioAttributes(AudioAttributes.Builder().setUsage(C.USAGE_MEDIA).setContentType(C.AUDIO_CONTENT_TYPE_MUSIC).build(), true)
  player.setHandleAudioBecomingNoisy(true)
  player.addListener(object:Player.Listener{override fun onAudioSessionIdChanged(audioSessionId:Int){MobileEqualizer.attach(this@PlaybackService,audioSessionId)}})
  MobileEqualizer.attach(this,player.audioSessionId)
  val intent = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
  restore(player)
  session = MediaSession.Builder(this, player).setSessionActivity(intent).setCallback(object:MediaSession.Callback{
   override fun onAddMediaItems(session:MediaSession,controller:MediaSession.ControllerInfo,mediaItems:MutableList<MediaItem>):ListenableFuture<MutableList<MediaItem>>{
    if(controller.packageName!=packageName)return Futures.immediateFailedFuture(SecurityException("External catalogue access denied"))
    return try{
     require(mediaItems.size in 1..500)
     val resolved=mediaItems.map{item->
      val isEngine=item.mediaId.startsWith("authorized-opentune:")
      val uri=if(isEngine||item.mediaId.startsWith("authorized-subsonic:")||item.mediaId.startsWith("authorized-jamendo:"))MobileMusicSources.stream(item.mediaId)?:throw IllegalArgumentException("Music server session expired") else item.localConfiguration?.uri?:item.requestMetadata.mediaUri?:item.mediaId.takeIf{it.startsWith("content:")}?.let(Uri::parse)?:throw IllegalArgumentException("Audio source missing")
      if(isEngine)require(!MobilePrivacy.active&&SignatureOnlineEngine.available&&uri.scheme=="opentune"&&uri.authority=="track"&&uri.pathSegments.size==1&&uri.lastPathSegment?.matches(Regex("[A-Za-z0-9_-]{11}"))==true) else require(uri.scheme=="content"||(uri.scheme.equals("https",true)&&!uri.host.isNullOrBlank()&&uri.userInfo==null&&uri.fragment==null))
      item.buildUpon().setUri(uri).build()
     }.toMutableList()
     Futures.immediateFuture(resolved)
    }catch(e:Exception){Futures.immediateFailedFuture(e)}
   }
  }).build()
  AuralithWidget.publish(this,player)
  player.addListener(object:Player.Listener{override fun onEvents(player:Player,events:Player.Events){AuralithWidget.publish(this@PlaybackService,player);if(events.contains(Player.EVENT_TIMELINE_CHANGED)||events.contains(Player.EVENT_MEDIA_ITEM_TRANSITION)||events.contains(Player.EVENT_POSITION_DISCONTINUITY)||events.contains(Player.EVENT_PLAY_WHEN_READY_CHANGED)||events.contains(Player.EVENT_REPEAT_MODE_CHANGED)||events.contains(Player.EVENT_SHUFFLE_MODE_ENABLED_CHANGED))save(player)}})
  // Sleep timer is deliberately session-only; do not carry a stale timer across a process restart.
  prefs.edit().remove("sleepDeadline").apply()
  handler.post(tick)
 }
 override fun onStartCommand(intent:Intent?,flags:Int,startId:Int):Int{
  if(intent?.action==MobilePrivacy.ACTION){
   MobilePrivacy.active=intent.getBooleanExtra("enabled",false)
   session?.player?.let{p->
    if(MobilePrivacy.active&&(0 until p.mediaItemCount).any{p.getMediaItemAt(it).mediaId.startsWith("authorized-opentune:")}){p.pause();p.stop();p.clearMediaItems()}
    AuralithWidget.publish(this,p)
   }
   if(MobilePrivacy.active)MobileMusicSources.clear("opentune")
   return START_NOT_STICKY
  }
  if(intent?.action==AuralithWidget.ACTION){if(MobilePrivacy.active)return START_NOT_STICKY;val p=session?.player;if(p!=null&&p.mediaItemCount>0){when(intent.getStringExtra("command")){"toggle"->if(p.isPlaying)p.pause() else {p.playWhenReady=true;if(p.playbackState==Player.STATE_IDLE)p.prepare();p.play()};"previous"->p.seekToPreviousMediaItem();"next"->p.seekToNextMediaItem()};AuralithWidget.publish(this,p)};return START_NOT_STICKY}
  if(intent?.action=="com.auralith.mobile.SLEEP"){val minutes=intent.getIntExtra("minutes",0).coerceIn(0,180);deadline=if(minutes==0)0 else SystemClock.elapsedRealtime()+minutes*60000L;prefs.edit().putLong("sleepDeadline",deadline).apply();return START_NOT_STICKY}
  return super.onStartCommand(intent,flags,startId)
 }
 override fun onGetSession(controllerInfo: MediaSession.ControllerInfo): MediaSession? = session
 override fun onDestroy() { handler.removeCallbacks(tick);MobileEqualizer.release();session?.run { save(player);AuralithWidget.idle(this@PlaybackService);player.release();release() }; session=null;super.onDestroy() }
}

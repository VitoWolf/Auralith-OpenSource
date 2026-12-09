package com.auralith.mobile.preview
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import androidx.media3.common.MediaItem
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import java.security.MessageDigest

internal object MobilePlaybackDiagnostics {
 fun provider(id:String)=when{
  id.startsWith("authorized-opentune:")->"OpenTune"
  id.startsWith("authorized-subsonic:")->"Server personale"
  id.startsWith("authorized-jamendo:")->"Jamendo"
  id.startsWith("authorized-")->"HTTPS"
  id.startsWith("content:")->"Locale"
  else->"Nessuna"
 }
 fun expired(item:MediaItem):Boolean{
  val id=item.mediaId
  return (id.startsWith("authorized-opentune:")||id.startsWith("authorized-subsonic:")||id.startsWith("authorized-jamendo:"))&&MobileMusicSources.stream(id)==null
 }
 fun requestError(item:MediaItem):String?=when{
  item.mediaId.startsWith("authorized-opentune:")&&MobilePrivacy.active->"OpenTune non disponibile durante l'ascolto privato"
  expired(item)->"Risultato scaduto: ripeti la ricerca nel Music Hub"
  else->null
 }
 fun explain(code:String):String=when{
  code.contains("HTTP")||code.contains("BAD_HTTP_STATUS")->"La sorgente ha rifiutato la richiesta audio"
  code.contains("NETWORK")||code.contains("TIMEOUT")->"Connessione o risposta della sorgente non disponibile"
  code.contains("DECOD")||code.contains("PARSING")||code.contains("AUDIO_TRACK")->"Formato o uscita audio non supportati"
  code.contains("FILE_NOT_FOUND")||code.contains("NO_PERMISSION")->"File non accessibile"
  else->"Riproduzione non riuscita"
 }
 // Only error code and class names: exception messages and URLs may contain credentials.
 fun errorSummary(error:PlaybackException?):String{
  if(error==null)return "none"
  val parts=mutableListOf(error.errorCodeName)
  var cause=error.cause;var depth=0
  while(cause!=null&&depth++<5){
   parts.add(cause.javaClass.simpleName.filter{it.isLetterOrDigit()||it=='_'} .take(80))
   val next=cause.cause;if(next===cause)break;cause=next
  }
  return parts.joinToString(" / ")
 }
 @Suppress("DEPRECATION")
 private fun signing(context:Context):String=runCatching{
  val signatures=if(Build.VERSION.SDK_INT>=28)context.packageManager.getPackageInfo(context.packageName,PackageManager.GET_SIGNING_CERTIFICATES).signingInfo?.apkContentsSigners else context.packageManager.getPackageInfo(context.packageName,PackageManager.GET_SIGNATURES).signatures
  val cert=signatures?.firstOrNull()?:return@runCatching "unavailable"
  MessageDigest.getInstance("SHA-256").digest(cert.toByteArray()).joinToString(""){"%02x".format(it.toInt() and 255)}
 }.getOrDefault("unavailable")
 fun report(context:Context,player:MediaController?,lastError:String?):String{
  val version=runCatching{context.packageManager.getPackageInfo(context.packageName,0).versionName}.getOrNull()?:"unknown"
  val state=when(player?.playbackState){Player.STATE_IDLE->"IDLE";Player.STATE_BUFFERING->"BUFFERING";Player.STATE_READY->"READY";Player.STATE_ENDED->"ENDED";else->"disconnected"}
  return listOf(
   "Auralith Android "+version,
   "Android API "+Build.VERSION.SDK_INT,
   "Engine="+SignatureOnlineEngine.available,
   "Signing SHA256="+signing(context),
   "Source="+provider(player?.currentMediaItem?.mediaId.orEmpty()),
   "State="+state,
   "Playing="+(player?.isPlaying==true),
   "Position ms="+(player?.currentPosition?.coerceAtLeast(0)?:0),
   "Queue size="+(player?.mediaItemCount?:0),
   "Error="+(if(player?.playerError!=null)errorSummary(player.playerError) else lastError?:"none")
  ).joinToString("\n")
 }
}

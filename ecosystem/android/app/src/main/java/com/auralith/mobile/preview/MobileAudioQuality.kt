package com.auralith.mobile.preview
import androidx.media3.common.C
import androidx.media3.common.Format
import androidx.media3.common.Player
import androidx.media3.common.util.UnstableApi
import java.util.Locale

internal enum class ServerAudioQuality(val label:String,val maxKbps:Int?,val format:String?){
 ORIGINAL("Originale · nessuna transcodifica richiesta",null,"raw"),
 HIGH("Alta · massimo 320 kbps",320,null),
 STANDARD("Standard · massimo 160 kbps",160,null),
 SAVER("Risparmio dati · massimo 96 kbps",96,null);
 fun parameters():Array<Pair<String,String>>{
  val p=mutableListOf<Pair<String,String>>()
  maxKbps?.let{p.add("maxBitRate" to it.toString())}
  format?.let{p.add("format" to it)}
  return p.toTypedArray()
 }
}
@androidx.annotation.OptIn(UnstableApi::class)
internal object MobileAudioQuality{
 fun describe(player:Player):String{
  val group=player.currentTracks.groups.firstOrNull{it.type==C.TRACK_TYPE_AUDIO&&it.isSelected}
  val index=group?.let{g->(0 until g.length).firstOrNull{g.isTrackSelected(it)}}
  val f=if(group!=null&&index!=null)group.getTrackFormat(index) else null
  return describe(f)
 }
 fun describe(f:Format?):String{
  if(f==null)return "Qualità effettiva · in attesa del flusso"
  val mime=f.sampleMimeType?.lowercase(Locale.ROOT).orEmpty()
  val codec=when(mime){"audio/flac"->"FLAC";"audio/alac"->"ALAC";"audio/raw"->"PCM";"audio/mpeg"->"MP3";"audio/mp4a-latm"->"AAC";"audio/opus"->"Opus";"audio/vorbis"->"Vorbis";else->mime.removePrefix("audio/").uppercase(Locale.ROOT).ifBlank{"Audio"}}
  val parts=mutableListOf(codec)
  if(mime in setOf("audio/flac","audio/alac","audio/raw"))parts.add("Lossless")
  if(f.bitrate>0)parts.add("${f.bitrate/1000} kbps")
  if(f.sampleRate>0)parts.add(String.format(Locale.ITALY,"%.1f kHz",f.sampleRate/1000.0))
  if(f.channelCount>0)parts.add("${f.channelCount} ch")
  // Source bit depth and physical DAC output are not inferred from decoder PCM.
  return parts.joinToString(" · ")
 }
}

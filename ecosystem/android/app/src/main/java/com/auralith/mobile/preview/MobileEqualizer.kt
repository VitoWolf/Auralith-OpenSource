package com.auralith.mobile.preview

import android.content.Context
import android.media.audiofx.Equalizer
import android.os.Looper

/** One equalizer attached only to the actual ExoPlayer audio session; never global session zero. */
internal object MobileEqualizer {
 data class Band(val centerHz:Int,val level:Int)
 data class State(val available:Boolean,val enabled:Boolean,val min:Int,val max:Int,val bands:List<Band>,val message:String)
 private var fx:Equalizer?=null
 private var sessionId=0
 private var failure="Avvia un brano per attivare l'equalizzatore"
 private fun prefs(context:Context)=context.getSharedPreferences("auralith-equalizer",Context.MODE_PRIVATE)
 private fun main(){check(Looper.myLooper()==Looper.getMainLooper())}
 fun attach(context:Context,id:Int){
  main()
  if(id==sessionId&&fx!=null)return
  release()
  if(id<=0)return
  sessionId=id
  try{
   val eq=Equalizer(0,id)
   fx=eq
   if(!eq.hasControl())error("Controllo audio non disponibile")
   val p=prefs(context);val range=eq.bandLevelRange
   val count=eq.numberOfBands.toInt().coerceIn(0,32)
   for(i in 0 until count){
    val band=i.toShort()
    val key="band_"+eq.getCenterFreq(band)
    val gain=p.getInt(key,0).coerceIn(range[0].toInt(),range[1].toInt())
    eq.setBandLevel(band,gain.toShort())
   }
   eq.enabled=p.getBoolean("enabled",false)
   failure=""
  }catch(_:Exception){release();sessionId=id;failure="Equalizzatore non supportato da questa uscita audio"}
 }
 fun state():State{
  main()
  val eq=fx?:return State(false,false,0,0,emptyList(),failure)
  return runCatching{
   if(!eq.hasControl())return State(false,false,0,0,emptyList(),"Controllo audio occupato")
   val range=eq.bandLevelRange
   State(true,eq.enabled,range[0].toInt(),range[1].toInt(),(0 until eq.numberOfBands.toInt().coerceIn(0,32)).map{
    Band(eq.getCenterFreq(it.toShort())/1000,eq.getBandLevel(it.toShort()).toInt())
   },"")
  }.getOrElse{State(false,false,0,0,emptyList(),"Equalizzatore non disponibile")}
 }
 fun enable(context:Context,enabled:Boolean):Boolean{
  main();val eq=fx?:return false
  return runCatching{check(eq.hasControl());eq.enabled=enabled;check(eq.enabled==enabled);prefs(context).edit().putBoolean("enabled",enabled).apply();true}.getOrDefault(false)
 }
 fun set(context:Context,index:Int,value:Int):Boolean{
  main();val eq=fx?:return false
  return runCatching{
   check(eq.hasControl());require(index in 0 until eq.numberOfBands.toInt())
   val range=eq.bandLevelRange
   val gain=value.coerceIn(range[0].toInt(),range[1].toInt())
   val band=index.toShort();eq.setBandLevel(band,gain.toShort())
   prefs(context).edit().putInt("band_"+eq.getCenterFreq(band),gain).apply();true
  }.getOrDefault(false)
 }
 fun flat(context:Context):Boolean{
  val state=state();return state.available&&state.bands.indices.map{set(context,it,0)}.all{it}
 }
 fun release(){
  main();runCatching{fx?.release()};fx=null;sessionId=0;failure="Avvia un brano per attivare l'equalizzatore"
 }
}

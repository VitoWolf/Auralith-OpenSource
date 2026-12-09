package com.music.vivi.auralith

import android.app.Activity
import android.app.Application
import android.app.AlertDialog
import android.app.KeyguardManager
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.PixelFormat
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.provider.Settings
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.widget.*
import androidx.media3.common.Player
import com.music.vivi.MainActivity
import com.music.vivi.R
import kotlin.math.max

/** Optional app-owned island. Never reads the foreground app, accessibility, microphone or notifications. */
object IslandVisibility : Application.ActivityLifecycleCallbacks {
 private val started=java.util.Collections.newSetFromMap(java.util.IdentityHashMap<Activity,Boolean>())
 val foreground:Boolean get()=started.isNotEmpty()
 override fun onActivityStarted(a:Activity){started.add(a)}
 override fun onActivityStopped(a:Activity){started.remove(a)}
 override fun onActivityDestroyed(a:Activity){started.remove(a)}
 override fun onActivityCreated(a:Activity,b:Bundle?){}
 override fun onActivityResumed(a:Activity){}
 override fun onActivityPaused(a:Activity){}
 override fun onActivitySaveInstanceState(a:Activity,b:Bundle){}
}

object IslandSettings {
 const val PREFS="auralith-island"
 const val MODE="mode"
 fun show(context:Context){
  val prefs=context.getSharedPreferences(PREFS,Context.MODE_PRIVATE)
  val choices=arrayOf("Controlli di sistema / isola nativa (se supportata)","Isola Auralith · centrata sotto la barra di stato","Isola Auralith · più in basso (evita la pillola nativa)")
  AlertDialog.Builder(context).setTitle("Dynamic Island")
   .setSingleChoiceItems(choices,prefs.getInt(MODE,0).coerceIn(0,2)){dialog,index->
    if(index!=0&&!Settings.canDrawOverlays(context)){
     dialog.dismiss()
     AlertDialog.Builder(context).setTitle("Consenti visualizzazione sopra altre app")
      .setMessage("L'isola appare soltanto durante l'ascolto fuori da Auralith, a schermo sbloccato. Non legge le altre app. Puoi revocare il permesso in qualsiasi momento. Dopo averlo concesso, torna qui e scegli la modalità.")
      .setNegativeButton("Annulla",null).setPositiveButton("Apri impostazioni"){_,_->
       runCatching{context.startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION,Uri.parse("package:"+context.packageName)))}
        .onFailure{Toast.makeText(context,"Apri manualmente il permesso sopra altre app",Toast.LENGTH_LONG).show()}
      }.show()
    }else{prefs.edit().putInt(MODE,index).apply();dialog.dismiss()}
   }.setNegativeButton("Chiudi",null).show()
 }
}

/** Uses the existing service and current MediaSession player, including after player replacement. */
@androidx.media3.common.util.UnstableApi
class AuralithIsland(private val context:Context,private val currentPlayer:()->Player?,private val isPrivate:()->Boolean){
 private val handler=Handler(Looper.getMainLooper())
 private val prefs=context.getSharedPreferences(IslandSettings.PREFS,Context.MODE_PRIVATE)
 private val window=context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
 private val power=context.getSystemService(Context.POWER_SERVICE) as PowerManager
 private val keyguard=context.getSystemService(Context.KEYGUARD_SERVICE) as KeyguardManager
 private var root:LinearLayout?=null
 private var image:ImageView?=null
 private var title:TextView?=null
 private var subtitle:TextView?=null
 private var controls:LinearLayout?=null
 private var play:Button?=null
 private var progress:ProgressBar?=null
 private var lastKey=""
 private var cover:Bitmap?=null
 private var expanded=false
 private var running=false
 private var lastMode=-1
 private var accent=0xffa78bfa.toInt()
 private val tick=object:Runnable{
  override fun run(){
   if(!running)return
   try{refresh()}catch(_:Exception){hide()}
   if(running)handler.postDelayed(this,if(root!=null)750 else 1500)
  }
 }
 fun start(){if(!running){running=true;handler.post(tick)}}
 fun stop(){running=false;handler.removeCallbacks(tick);hide()}
 private fun dp(value:Int)=(value*context.resources.displayMetrics.density+.5f).toInt()
 private fun text(value:String,size:Float,bold:Boolean=false)=TextView(context).apply{
  text=value;textSize=size;setTextColor(Color.WHITE);maxLines=1;ellipsize=TextUtils.TruncateAt.END
  if(bold)setTypeface(Typeface.DEFAULT,Typeface.BOLD)
 }
 private fun button(value:String,desc:String,action:()->Unit)=Button(context).apply{
  text=value;contentDescription=desc;isAllCaps=false;textSize=19f;setTextColor(Color.WHITE)
  minWidth=0;minimumWidth=0;minHeight=0;minimumHeight=0;setPadding(0,0,0,0)
  background=GradientDrawable().apply{setColor(0x20ffffff);cornerRadius=dp(22).toFloat()}
  setOnClickListener{runCatching{action()}}
 }
 private fun skin(){
  root?.background=GradientDrawable(GradientDrawable.Orientation.TL_BR,intArrayOf(0xff141321.toInt(),0xff090910.toInt(),0xff141321.toInt())).apply{
   cornerRadius=dp(if(expanded)25 else 30).toFloat();setStroke(dp(1),accent)
  }
  progress?.progressTintList=android.content.res.ColorStateList.valueOf(accent)
 }
 private fun show(mode:Int){
  val outer=LinearLayout(context).apply{orientation=LinearLayout.VERTICAL;setPadding(dp(9),dp(6),dp(9),dp(6));elevation=dp(8).toFloat()}
  val line=LinearLayout(context).apply{gravity=Gravity.CENTER_VERTICAL}
  image=ImageView(context).apply{scaleType=ImageView.ScaleType.CENTER_CROP;setImageResource(R.drawable.auralith_windows_brand);background=GradientDrawable().apply{setColor(0xff202030.toInt());cornerRadius=dp(12).toFloat()};clipToOutline=true;contentDescription="Copertina"}
  line.addView(image,LinearLayout.LayoutParams(dp(38),dp(38)))
  val words=LinearLayout(context).apply{orientation=LinearLayout.VERTICAL;setPadding(dp(9),0,dp(4),0)}
  title=text("Auralith",13f,true);subtitle=text("",11f).apply{setTextColor(0xffb8b6c8.toInt())}
  words.addView(title);words.addView(subtitle)
  words.setOnClickListener{expanded=!expanded;controls?.visibility=if(expanded)View.VISIBLE else View.GONE;progress?.visibility=if(expanded)View.VISIBLE else View.GONE;skin()}
  line.addView(words,LinearLayout.LayoutParams(0,-2,1f))
  play=button("▶","Riproduci o metti in pausa"){currentPlayer()?.let{if(it.playWhenReady)it.pause() else it.play()}}
  line.addView(play,LinearLayout.LayoutParams(dp(44),dp(44)))
  outer.addView(line)
  progress=ProgressBar(context,null,android.R.attr.progressBarStyleHorizontal).apply{max=1000;visibility=View.GONE}
  outer.addView(progress,LinearLayout.LayoutParams(-1,dp(5)))
  controls=LinearLayout(context).apply{gravity=Gravity.CENTER;visibility=View.GONE}
  controls?.let{row->
   row.addView(button("⏮","Brano precedente"){currentPlayer()?.seekToPreviousMediaItem()},LinearLayout.LayoutParams(dp(48),dp(42)))
   row.addView(button("⏭","Brano successivo"){currentPlayer()?.seekToNextMediaItem()},LinearLayout.LayoutParams(dp(48),dp(42)))
   row.addView(button("↗","Apri Auralith"){context.startActivity(Intent(context,MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP))},LinearLayout.LayoutParams(dp(48),dp(42)))
   row.addView(button("×","Disattiva isola"){prefs.edit().putInt(IslandSettings.MODE,0).apply();hide()},LinearLayout.LayoutParams(dp(48),dp(42)))
   outer.addView(row)
  }
  val width=minOf(dp(310),context.resources.displayMetrics.widthPixels-dp(20)).coerceAtLeast(dp(180))
  val params=WindowManager.LayoutParams(width,WindowManager.LayoutParams.WRAP_CONTENT,WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL,PixelFormat.TRANSLUCENT).apply{
   gravity=Gravity.TOP or Gravity.CENTER_HORIZONTAL;y=dp(if(mode==2)52 else 8)
  }
  root=outer;expanded=false;skin()
  try{window.addView(outer,params);lastMode=mode}catch(e:Exception){hide()}
 }
 private fun hide(){
  root?.let{runCatching{window.removeViewImmediate(it)}}
  root=null;image=null;title=null;subtitle=null;controls=null;play=null;progress=null;lastKey="";cover=null;lastMode=-1;expanded=false
 }
 private fun refresh(){
  val mode=prefs.getInt(IslandSettings.MODE,0)
  val player=currentPlayer()
  val visible=mode in 1..2&&Settings.canDrawOverlays(context)&&!IslandVisibility.foreground&&power.isInteractive&&!keyguard.isKeyguardLocked&&!isPrivate()&&player!=null&&player.currentMediaItem!=null&&(player.isPlaying||(player.playWhenReady&&player.playbackState==Player.STATE_BUFFERING))
  if(!visible){hide();return}
  val p=player?:return
  if(root!=null&&lastMode!=mode)hide()
  if(root==null)show(mode)
  if(root==null)return
  val meta=p.mediaMetadata
  val key=p.currentMediaItem?.mediaId.orEmpty()+"|"+meta.title.orEmpty()+"|"+meta.artist.orEmpty()
  if(key!=lastKey){
   lastKey=key;title?.text=meta.title?.toString()?.take(160)?:"Auralith";subtitle?.text=meta.artist?.toString()?.take(120).orEmpty()
   val bytes=meta.artworkData
   cover=if(bytes!=null&&bytes.size in 1..4194304)runCatching{
    val opts=BitmapFactory.Options().apply{inJustDecodeBounds=true};BitmapFactory.decodeByteArray(bytes,0,bytes.size,opts)
    if(opts.outWidth !in 1..12000||opts.outHeight !in 1..12000)null else{
     var sample=1;while(max(opts.outWidth,opts.outHeight)/sample>128)sample*=2
     BitmapFactory.decodeByteArray(bytes,0,bytes.size,BitmapFactory.Options().apply{inSampleSize=sample})
    }
   }.getOrNull() else null
   accent=0xffa78bfa.toInt()
   cover?.let{b->
    val color=b.getPixel(b.width/2,b.height/2);val hsv=FloatArray(3);Color.colorToHSV(color,hsv)
    if(hsv[1]>.12f){hsv[1]=hsv[1].coerceIn(.35f,.85f);hsv[2]=.88f;accent=Color.HSVToColor(hsv)}
    image?.setImageBitmap(b)
   }?:image?.setImageResource(R.drawable.auralith_windows_brand)
   skin()
  }
  play?.text=if(p.playWhenReady)"Ⅱ" else "▶"
  val duration=p.duration
  progress?.progress=if(duration>0)(p.currentPosition.coerceIn(0L,duration).toDouble()/duration*1000).toInt() else 0
 }
}

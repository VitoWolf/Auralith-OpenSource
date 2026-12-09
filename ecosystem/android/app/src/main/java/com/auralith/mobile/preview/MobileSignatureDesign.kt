package com.auralith.mobile.preview

import android.content.Context
import android.graphics.*
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.view.View
import kotlin.math.*

/** Native Signature theme. No WebView, bitmap backgrounds, artificial spectrum or new audio engine. */
internal object MobileSignatureDesign {
 val defaultAccent=Color.rgb(166,132,244)
 fun mix(a:Int,b:Int,t:Float):Int{
  val f=t.coerceIn(0f,1f)
  return Color.rgb((Color.red(a)*(1-f)+Color.red(b)*f).roundToInt(),(Color.green(a)*(1-f)+Color.green(b)*f).roundToInt(),(Color.blue(a)*(1-f)+Color.blue(b)*f).roundToInt())
 }
 fun accent(bitmap:Bitmap):Int{
  val histogram=FloatArray(24)
  val red=FloatArray(24);val green=FloatArray(24);val blue=FloatArray(24)
  val hsv=FloatArray(3)
  // Sample the original without allocating or rescaling another bitmap.
  for(y in 0 until 24)for(x in 0 until 24){
   val color=bitmap.getPixel((x*bitmap.width/24).coerceAtMost(bitmap.width-1),(y*bitmap.height/24).coerceAtMost(bitmap.height-1))
   Color.colorToHSV(color,hsv)
   if(Color.alpha(color)<128||hsv[1]<.14f||hsv[2]<.12f)continue
   val i=(hsv[0]/15).toInt().coerceIn(0,23)
   val weight=(.35f+hsv[1])*sqrt(hsv[2])
   histogram[i]+=weight;red[i]+=Color.red(color)*weight;green[i]+=Color.green(color)*weight;blue[i]+=Color.blue(color)*weight
  }
  val best=histogram.indices.maxByOrNull{histogram[it]}?:return defaultAccent
  val total=histogram[best]
  if(total<2f)return defaultAccent
  val dominant=Color.rgb((red[best]/total).roundToInt().coerceIn(0,255),(green[best]/total).roundToInt().coerceIn(0,255),(blue[best]/total).roundToInt().coerceIn(0,255))
  Color.colorToHSV(dominant,hsv)
  hsv[1]=hsv[1].coerceIn(.32f,.78f);hsv[2]=hsv[2].coerceIn(.78f,1f)
  return Color.HSVToColor(hsv)
 }
 fun wide(widthDp:Int)=widthDp>=840
 fun artworkSize(widthDp:Int,wide:Boolean)=if(wide)((widthDp-170)*.26f).roundToInt().coerceIn(138,260) else (widthDp-72).coerceIn(112,340)
 fun panel(accent:Int,radius:Float,selected:Boolean=false):Drawable=SignatureLiquidGlass(accent,radius,if(selected)1 else 0)
 fun control(accent:Int,radius:Float,primary:Boolean,selected:Boolean=false):Drawable{
  return if(primary||selected)SignatureLiquidGlass(accent,radius,if(primary)2 else 1)
  else GradientDrawable().apply{cornerRadius=radius;setColor(0x08ffffff)}
 }

}

/** Low-cost ambient light: shaders are refreshed only on color or size change. */
internal class SignatureAmbient:Drawable(){
 var accent=MobileSignatureDesign.defaultAccent
  set(value){if(field!=value){field=value;rebuild();invalidateSelf()}}
 private val paint=Paint(Paint.ANTI_ALIAS_FLAG)
 private var glow:Shader?=null
 private var lower:Shader?=null
 private var wave:Shader?=null
 private val wavePath=Path()
 private var cover:Bitmap?=null
 private var coverShader:Shader?=null
 fun setArtwork(bitmap:Bitmap?){cover=bitmap;rebuild();invalidateSelf()}
 private fun rebuild(){
  val w=bounds.width().toFloat();val h=bounds.height().toFloat()
  if(w<=0||h<=0)return
  glow=RadialGradient(w*.16f,h*.20f,max(w*.76f,h*.58f),intArrayOf(MobileSignatureDesign.mix(0xff131426.toInt(),accent,.52f),0x0010111d),null,Shader.TileMode.CLAMP)
  val secondary=MobileSignatureDesign.mix(accent,0xff5088d6.toInt(),.35f)
  lower=RadialGradient(w*.91f,h*.61f,max(w*.60f,h*.50f),intArrayOf(MobileSignatureDesign.mix(0xff10111d.toInt(),secondary,.36f),0x0010111d),null,Shader.TileMode.CLAMP)
  wavePath.reset();wavePath.moveTo(0f,h*.37f);wavePath.cubicTo(w*.26f,h*.20f,w*.52f,h*.62f,w,h*.26f);wavePath.lineTo(w,h*.55f);wavePath.cubicTo(w*.50f,h*.72f,w*.21f,h*.35f,0f,h*.57f);wavePath.close()
  wave=LinearGradient(0f,h*.22f,w,h*.60f,intArrayOf(0x008067cf,(accent and 0xffffff) or 0x32000000,(secondary and 0xffffff) or 0x24000000),null,Shader.TileMode.CLAMP)
  coverShader=cover?.let{b->BitmapShader(b,Shader.TileMode.CLAMP,Shader.TileMode.CLAMP).apply{val scale=max(w/b.width,h/b.height);setLocalMatrix(Matrix().apply{setScale(scale,scale);postTranslate((w-b.width*scale)/2,(h-b.height*scale)/2)})}}

 }
 override fun onBoundsChange(bounds:Rect){super.onBoundsChange(bounds);rebuild()}
 override fun draw(canvas:Canvas){
  canvas.drawColor(0xff090a12.toInt())
  if(coverShader!=null){paint.shader=coverShader;paint.isFilterBitmap=true;paint.alpha=78;canvas.drawRect(bounds,paint);paint.alpha=255;paint.shader=null;canvas.drawColor(0xad090a12.toInt())}
  paint.shader=glow;canvas.drawRect(bounds,paint)
  paint.shader=lower;canvas.drawRect(bounds,paint)
  paint.shader=wave;canvas.drawPath(wavePath,paint)
  paint.shader=null
 }
 override fun setAlpha(alpha:Int){paint.alpha=alpha}
 override fun setColorFilter(filter:ColorFilter?){paint.colorFilter=filter}
 @Deprecated("Drawable opacity") override fun getOpacity()=PixelFormat.OPAQUE
}

/** Renders real audio-session EQ gains. Empty bands intentionally produce no curve. */
internal class SignatureEqGraph(context:Context):View(context){
 var accent=MobileSignatureDesign.defaultAccent
  set(value){field=value;invalidate()}
 private var state:MobileEqualizer.State?=null
 private val paint=Paint(Paint.ANTI_ALIAS_FLAG)
 fun update(value:MobileEqualizer.State){if(state!=value){state=value;invalidate()}}
 override fun onDraw(canvas:Canvas){
  super.onDraw(canvas)
  val s=state?:return
  val bands=s.bands
  if(!s.available||bands.isEmpty())return
  val density=resources.displayMetrics.density
  val left=12*density;val right=width-left;val top=12*density;val bottom=height-22*density
  if(right<=left||bottom<=top)return
  val range=(s.max-s.min).coerceAtLeast(1)
  val curve=Path();val points=mutableListOf<Pair<Float,Float>>()
  paint.shader=null;paint.strokeWidth=density;paint.color=0x304d4a65;paint.style=Paint.Style.STROKE
  for(i in 0..3){val y=top+(bottom-top)*i/3f;canvas.drawLine(left,y,right,y,paint)}
  for(i in bands.indices){
   val x=if(bands.size==1)(left+right)/2 else left+(right-left)*i/(bands.size-1)
   val y=bottom-(bottom-top)*(bands[i].level-s.min).toFloat().div(range).coerceIn(0f,1f)
   canvas.drawLine(x,top,x,bottom,paint)
   points.add(x to y)
  }
  points.forEachIndexed{i,p->if(i==0)curve.moveTo(p.first,p.second) else curve.lineTo(p.first,p.second)}
  paint.color=if(s.enabled)accent else 0xff858496.toInt();paint.strokeWidth=2.3f*density;paint.strokeJoin=Paint.Join.ROUND;canvas.drawPath(curve,paint)
  paint.style=Paint.Style.FILL
  points.forEach{p->canvas.drawCircle(p.first,p.second,3*density,paint)}
  paint.textSize=10*density;paint.textAlign=Paint.Align.CENTER;paint.color=0xffb5b3c5.toInt()
  val stride=ceil(bands.size/5.0).toInt().coerceAtLeast(1)
  for(i in bands.indices step stride){
   val hz=bands[i].centerHz
   canvas.drawText(if(hz>=1000)"%.1fk".format(java.util.Locale.US,hz/1000f) else hz.toString(),points[i].first,height-6*density,paint)
  }
 }
}

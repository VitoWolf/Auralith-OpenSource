package com.auralith.mobile.preview
import android.graphics.*
import android.graphics.drawable.Drawable
import android.content.Context
import android.widget.Button
import kotlin.math.*

/** Cached native glass layers and album-derived light ribbons. No continuous rendering loop. */
internal class SignatureLiquidGlass(
 private val accent:Int,private val radius:Float,private val style:Int
):Drawable(){
 private val paint=Paint(Paint.ANTI_ALIAS_FLAG)
 private val rect=RectF()
 private val clip=Path()
 private val ribbon=Path()
 private var fill:Shader?=null
 private var light:Shader?=null
 private var edge:Shader?=null
 private var sheen:Shader?=null
 private var ribbonShade:Shader?=null
 private var safeRadius=0f
 override fun onBoundsChange(b:Rect){
  super.onBoundsChange(b);rect.set(b);rect.inset(.7f,.7f)
  val w=rect.width();val h=rect.height();if(w<=0||h<=0)return
  safeRadius=radius.coerceIn(0f,min(w,h)/2f)
  clip.reset();clip.addRoundRect(rect,safeRadius,safeRadius,Path.Direction.CW)
  val dark=0xff0d0e19.toInt();val violet=MobileSignatureDesign.mix(accent,0xff8167ee.toInt(),.22f)
  val cool=MobileSignatureDesign.mix(accent,0xff3f98ce.toInt(),.30f)
  val strength=when(style){2->.82f;1->.40f;3->.27f;else->.19f}
  fill=LinearGradient(rect.left,rect.top,rect.right,rect.bottom,intArrayOf(MobileSignatureDesign.mix(dark,accent,strength),MobileSignatureDesign.mix(dark,violet,if(style==2).48f else .08f),MobileSignatureDesign.mix(dark,cool,if(style==2).57f else .18f)),floatArrayOf(0f,.52f,1f),Shader.TileMode.CLAMP)
  light=RadialGradient(rect.left+w*.22f,rect.top+h*.04f,max(w*.68f,h*.65f),intArrayOf(withAlpha(accent,if(style==2)120 else 48),withAlpha(accent,0)),null,Shader.TileMode.CLAMP)
  edge=LinearGradient(rect.left,rect.top,rect.right,rect.bottom,intArrayOf(withAlpha(Color.WHITE,if(style==2)180 else 64),withAlpha(accent,if(style==1||style==2)210 else 75),withAlpha(cool,100),withAlpha(Color.WHITE,20)),floatArrayOf(0f,.31f,.78f,1f),Shader.TileMode.CLAMP)
  sheen=LinearGradient(rect.left,rect.top,rect.left,rect.top+h*.65f,intArrayOf(0x20ffffff,0x00ffffff),null,Shader.TileMode.CLAMP)
  ribbonShade=LinearGradient(rect.left,rect.bottom,rect.right,rect.top,intArrayOf(withAlpha(accent,32),withAlpha(accent,0)),null,Shader.TileMode.CLAMP)
  ribbon.reset();ribbon.moveTo(rect.left,rect.top+h*.83f)
  ribbon.cubicTo(rect.left+w*.28f,rect.top+h*.40f,rect.left+w*.48f,rect.top+h*1.10f,rect.right,rect.top+h*.55f)
  ribbon.lineTo(rect.right,rect.bottom);ribbon.lineTo(rect.left,rect.bottom);ribbon.close()
 }
 private fun withAlpha(c:Int,a:Int)=(c and 0xffffff) or (a shl 24)
 override fun draw(canvas:Canvas){
  if(rect.isEmpty)return
  // Round-rect primitives avoid allocating a clip mask for every glass surface.
  paint.style=Paint.Style.FILL;paint.shader=fill;canvas.drawRoundRect(rect,safeRadius,safeRadius,paint)
  paint.shader=light;canvas.drawRoundRect(rect,safeRadius,safeRadius,paint)
  if(style==3){
   canvas.save();canvas.clipPath(clip)
   paint.shader=ribbonShade;canvas.drawPath(ribbon,paint);canvas.restore()
  }
  paint.shader=sheen;canvas.drawRoundRect(rect,safeRadius,safeRadius,paint)
  paint.shader=edge;paint.style=Paint.Style.STROKE;paint.strokeWidth=if(style==2)1.8f else 1.15f
  canvas.drawRoundRect(rect,safeRadius,safeRadius,paint);paint.shader=null;paint.style=Paint.Style.FILL
 }
 override fun getOutline(outline:Outline){if(!bounds.isEmpty)outline.setRoundRect(bounds,safeRadius)}
 override fun setAlpha(alpha:Int){paint.alpha=alpha;invalidateSelf()}
 override fun setColorFilter(filter:ColorFilter?){paint.colorFilter=filter;invalidateSelf()}
 @Deprecated("Drawable opacity") override fun getOpacity()=PixelFormat.TRANSLUCENT
}

/** Shared vector icon language. Glyphs are drawn, not font/emoji approximations. */
internal class SignatureGlyph(private val name:String,private val size:Int,private val tint:Int):Drawable(){
 private val p=Paint(Paint.ANTI_ALIAS_FLAG)
 override fun getIntrinsicWidth()=size
 override fun getIntrinsicHeight()=size
 override fun draw(c:Canvas){
  c.save();c.translate(bounds.left.toFloat(),bounds.top.toFloat());c.scale(bounds.width()/24f,bounds.height()/24f)
  p.color=tint;p.strokeWidth=1.8f;p.strokeCap=Paint.Cap.ROUND;p.strokeJoin=Paint.Join.ROUND;p.style=Paint.Style.STROKE
  fun line(x:Float,y:Float,u:Float,v:Float)=c.drawLine(x,y,u,v,p)
  fun path(vararg points:Float,close:Boolean=false,filled:Boolean=false){
   val a=Path();a.moveTo(points[0],points[1]);for(i in 2 until points.size step 2)a.lineTo(points[i],points[i+1]);if(close)a.close()
   p.style=if(filled)Paint.Style.FILL else Paint.Style.STROKE;c.drawPath(a,p);p.style=Paint.Style.STROKE
  }
  when(name){
   "play"->path(8f,4f,20f,12f,8f,20f,close=true,filled=true)
   "pause"->{p.style=Paint.Style.FILL;c.drawRoundRect(6f,4f,10f,20f,1.3f,1.3f,p);c.drawRoundRect(14f,4f,18f,20f,1.3f,1.3f,p)}
   "next"->{path(5f,4f,17f,12f,5f,20f,close=true,filled=true);line(19f,5f,19f,19f)}
   "previous"->{path(19f,4f,7f,12f,19f,20f,close=true,filled=true);line(5f,5f,5f,19f)}
   "shuffle"->{path(3f,6f,6f,6f,17f,18f,21f,18f);path(17f,14f,21f,18f,17f,22f);path(3f,18f,6f,18f,10f,13f);path(14f,9f,17f,6f,21f,6f);path(17f,2f,21f,6f,17f,10f)}
   "repeat","repeat1"->{path(3f,11f,3f,7f,6f,4f,20f,4f);path(16f,1f,20f,4f,16f,7f);path(21f,13f,21f,17f,18f,20f,4f,20f);path(8f,17f,4f,20f,8f,23f);if(name=="repeat1"){line(11f,10f,13f,8f);line(13f,8f,13f,16f)}}
   "search"->{c.drawCircle(10f,10f,6f,p);line(14.5f,14.5f,20f,20f)}
   "home"->{path(3f,10f,12f,3f,21f,10f);path(5f,9f,5f,21f,10f,21f,10f,15f,14f,15f,14f,21f,19f,21f,19f,9f)}
   "library"->{c.drawRoundRect(3f,4f,7f,20f,1f,1f,p);c.drawRoundRect(10f,4f,14f,20f,1f,1f,p);path(17f,5f,20f,4f,23f,19f,20f,20f,close=true)}
   "profile"->{c.drawCircle(12f,7f,4f,p);c.drawArc(4f,13f,20f,26f,180f,180f,false,p)}
   "heart","heart_on"->{val h=Path();h.moveTo(12f,21f);h.cubicTo(2f,14f,1f,9f,5f,5f);h.cubicTo(8f,2f,11f,5f,12f,7f);h.cubicTo(13f,5f,16f,2f,19f,5f);h.cubicTo(23f,9f,22f,14f,12f,21f);h.close();if(name=="heart_on")p.style=Paint.Style.FILL;c.drawPath(h,p)}
   "more"->{p.style=Paint.Style.FILL;for(x in listOf(5f,12f,19f))c.drawCircle(x,12f,1.5f,p)}
   "queue"->{for(y in listOf(5f,10f,15f))line(3f,y,15f,y);path(18f,9f,21f,12f,18f,15f);line(3f,20f,11f,20f)}
   "connect"->{c.drawRoundRect(3f,4f,21f,16f,2f,2f,p);line(12f,16f,12f,21f);line(8f,21f,16f,21f)}
   "music"->{path(9f,17f,9f,5f,20f,3f,20f,15f);line(9f,8f,20f,6f);c.drawOval(3f,15f,9f,20f,p);c.drawOval(14f,13f,20f,18f,p)}
   "chevron"->path(9f,5f,16f,12f,9f,19f)
   else->{c.drawCircle(12f,12f,7f,p)}
  }
  c.restore()
 }
 override fun setAlpha(alpha:Int){p.alpha=alpha}
 override fun setColorFilter(filter:ColorFilter?){p.colorFilter=filter}
 @Deprecated("Drawable opacity") override fun getOpacity()=PixelFormat.TRANSLUCENT
}
internal class SignatureIconButton(context:Context):Button(context){
 var glyph="play"
  set(v){if(field!=v){field=v;invalidate()}}
 var glyphTint=Color.WHITE
  set(v){if(field!=v){field=v;invalidate()}}
 var glyphDp=24
 private var cachedIcon:SignatureGlyph?=null
 private var cachedKey=""
 override fun onDraw(canvas:Canvas){
  val size=(glyphDp*resources.displayMetrics.density).roundToInt().coerceAtMost(min(width,height))
  if(size<=0)return
  val key="$glyph:$glyphTint:$size"
  if(cachedIcon==null||key!=cachedKey){cachedKey=key;cachedIcon=SignatureGlyph(glyph,size,glyphTint)}
  cachedIcon?.let{it.setBounds((width-size)/2,(height-size)/2,(width+size)/2,(height+size)/2);it.draw(canvas)}
 }
}

package com.auralith.mobile.preview
import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.widget.RemoteViews
import androidx.media3.common.Player

class AuralithWidget : AppWidgetProvider() {
 override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) { render(context,ids) }
 companion object {
  const val ACTION="com.auralith.mobile.WIDGET_CONTROL"
  private var title="Auralith"
  private var artist="Apri il player"
  private var active=false
  private var playing=false
  fun publish(context:Context,p:Player) {
   if(MobilePrivacy.active){if(active||title!="Ascolto privato"){active=false;playing=false;title="Ascolto privato";artist="Apri il player";render(context)};return}
   val a=p.mediaItemCount>0
   val t=if(a)p.mediaMetadata.title?.toString()?.take(100)?:"Brano" else "Auralith"
   val r=if(a)p.mediaMetadata.artist?.toString()?.take(80)?:"Player locale" else "Apri il player"
   if(a==active&&t==title&&r==artist&&p.isPlaying==playing)return
   title=t;artist=r;active=a;playing=p.isPlaying;render(context)
  }
  fun idle(context:Context){active=false;playing=false;title="Auralith";artist="Apri il player";render(context)}
  private fun render(context:Context,provided:IntArray?=null) {
   val manager=AppWidgetManager.getInstance(context)
   val ids=provided?:manager.getAppWidgetIds(ComponentName(context,AuralithWidget::class.java))
   if(ids.isEmpty())return
   val views=RemoteViews(context.packageName,R.layout.auralith_widget)
   val flags=PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
   val open=PendingIntent.getActivity(context,811,Intent(context,MainActivity::class.java),flags)
   views.setTextViewText(R.id.widget_title,title)
   views.setTextViewText(R.id.widget_artist,artist)
   views.setTextViewText(R.id.widget_play,if(playing)"Pausa" else "Play")
   views.setOnClickPendingIntent(R.id.widget_title,open)
   for((i,command) in listOf("previous","toggle","next").withIndex()){
    val id=listOf(R.id.widget_previous,R.id.widget_play,R.id.widget_next)[i]
    val intent=if(active)PendingIntent.getService(context,820+i,Intent(context,PlaybackService::class.java).setAction(ACTION).putExtra("command",command),flags) else open
    views.setOnClickPendingIntent(id,intent)
   }
   manager.updateAppWidget(ids,views)
  }
 }
}

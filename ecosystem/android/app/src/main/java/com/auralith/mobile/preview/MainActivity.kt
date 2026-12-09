package com.auralith.mobile.preview
import android.Manifest
import android.app.Activity
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.content.ContentUris
import android.content.res.ColorStateList
import android.provider.MediaStore
import android.media.MediaMetadataRetriever
import android.text.TextWatcher
import android.text.Editable
import java.util.concurrent.Executors
import androidx.media3.common.util.UnstableApi
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import java.net.URI
import androidx.media3.common.PlaybackException
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.provider.OpenableColumns
import android.view.Gravity
import android.view.View
import android.widget.*
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import com.google.common.util.concurrent.ListenableFuture

@androidx.annotation.OptIn(UnstableApi::class)
class MainActivity : Activity() {
 private var controller: MediaController? = null
 private var future: ListenableFuture<MediaController>? = null
 private val handler=Handler(Looper.getMainLooper())
 private lateinit var titleView: TextView
 private lateinit var detail: TextView
 private lateinit var play: Button
 private lateinit var seek: SeekBar
 private lateinit var time: TextView
 private lateinit var queue: LinearLayout
 private lateinit var timerLabel:TextView
 private lateinit var shuffleButton:Button
 private lateinit var repeatButton:Button
 private var compact=false
 private var catalog=emptyList<AuthorizedTrack>()
 private var playbackError:String?=null
 private var requestNotice:String?=null
 private var requestedMediaId:String?=null
 private var requestStartedAt=0L
 private var lastDiagnosticError:String?=null
 private lateinit var dashboard:LinearLayout
 private lateinit var libraryPage:LinearLayout
 private lateinit var browsePage:LinearLayout
 private lateinit var localFilter:EditText
 private lateinit var mainScroll:ScrollView
 private val navGlyphs=java.util.WeakHashMap<Button,String>()
 private lateinit var settingsPage:LinearLayout
 private lateinit var libraryRows:LinearLayout
 private lateinit var libraryStatus:TextView
 private lateinit var searchField:EditText
 private lateinit var artwork:ImageView
 private lateinit var glassPlayer:LinearLayout
 private lateinit var shell:LinearLayout
 private lateinit var miniTitle:TextView
 private lateinit var miniArtist:TextView
 private lateinit var miniPlay:Button
 private lateinit var miniArtwork:ImageView
 private lateinit var miniDock:LinearLayout
 private lateinit var sourceLabel:TextView
 private lateinit var playbackNotice:TextView
 private lateinit var artworkLoader:MobileArtwork
 private val artworkWorker=Executors.newSingleThreadExecutor()
 private val rowArtworkWorker=Executors.newFixedThreadPool(2)
 private data class RowCover(val target:java.lang.ref.WeakReference<ImageView>,val request:MobileArtwork.Request,var attempted:Boolean=false)
 private val rowCovers=mutableListOf<RowCover>()
 private var rowArtworkJobs=0
 private var lastQueueSignature=""
 private lateinit var coverPlaceholder:TextView
 private lateinit var homeRecent:LinearLayout
 private var libraryItems=emptyList<MediaItem>()
 private var importedItems=emptyList<MediaItem>()
 private var scannedItems=emptyList<MediaItem>()
 private var musicServer:MobileMusicServer?=null
 private var serverGeneration=0
 private var serverQuality=ServerAudioQuality.ORIGINAL
 private lateinit var serverQualityButton:Button
 private lateinit var actualQuality:TextView
 private lateinit var lyricCard:LinearLayout
 private lateinit var lyricPrevious:TextView
 private lateinit var lyricCurrent:TextView
 private lateinit var lyricNext:TextView
 private var lyricKey=""
 private var pendingLyricKey=""
 private var lyrics=emptyList<MobileLyrics.Line>()
 private var lyricIndex=Int.MIN_VALUE
 private lateinit var offlineStatus:TextView
 private lateinit var offlineRows:LinearLayout
 private var offlineItems=emptyList<MediaItem>()
 private val downloadWorker=Executors.newSingleThreadExecutor()
 private var downloadCancel:java.util.concurrent.atomic.AtomicBoolean?=null
 private var offlineGeneration=0
 private var engineGeneration=0
 private lateinit var engineStatus:TextView
 private lateinit var engineRows:LinearLayout
 private var jamendo:JamendoMusic?=null
 private var jamendoQuality=JamendoMusic.Quality.HIGH
 private var jamendoGeneration=0
 private lateinit var jamendoStatus:TextView
 private lateinit var jamendoRows:LinearLayout
 private lateinit var qualityButton:Button
 private lateinit var savedRows:LinearLayout
 private lateinit var favoriteButton:Button
 private lateinit var localLibrary:MobileSavedLibrary
 private var lastRecorded=""
 private var lastFavoriteKey=""
 private lateinit var artworkFrame:FrameLayout
 private lateinit var coverModeButton:Button
 private var coverMode=0
 private lateinit var onlineStatus:TextView
 private lateinit var onlineRows:LinearLayout
 private var recentItems=emptyList<MediaItem>()
 private var activePage="home"
 private var artKey=""
 private var accent=MobileSignatureDesign.defaultAccent
 private val ambient=SignatureAmbient()
 private var themeAnimator:android.animation.ValueAnimator?=null
 private val surfaceThemes=java.util.WeakHashMap<View,Int>()
 private val controlThemes=java.util.WeakHashMap<Button,Boolean>()
 private val navButtons=mutableListOf<Pair<String,Button>>()
 private lateinit var sidePanel:LinearLayout
 private lateinit var queueTab:Button
 private lateinit var lyricsTab:Button
 private lateinit var queueScroll:ScrollView
 private lateinit var eqGraph:SignatureEqGraph
 private lateinit var eqStatus:TextView
 private lateinit var homeFavorites:LinearLayout
 private var showLyrics=false
 private var lastEqRefresh=0L
 private var wideLayout=false
 private val worker=Executors.newSingleThreadExecutor()
 private var libraryGeneration=0
 private var uiAlive=true
 private var pendingIndex=0
 private var dragging=false
 private var pendingItems: List<MediaItem>?=null
 private val tick=object:Runnable { override fun run(){ refresh();loadVisibleCovers();handler.postDelayed(this,500) } }
 private fun dp(v:Int)=(v*resources.displayMetrics.density).toInt()
 private fun label(text:String,size:Float,bold:Boolean=false)=TextView(this).apply{
  this.text=text;textSize=size;setTextColor(0xfff7f5fc.toInt());setTypeface(Typeface.create(if(bold)"sans-serif-medium" else "sans-serif",Typeface.NORMAL));setLineSpacing(0f,1.12f);includeFontPadding=false
 }
 private fun muted(text:String,size:Float=13f)=label(text,size).apply{setTextColor(0xffb8b5c9.toInt())}
 private fun blend(a:Int,b:Int,weight:Float)=MobileSignatureDesign.mix(a,b,weight)
 private fun card(base:Int=accent,radius:Int=24)=MobileSignatureDesign.panel(base,dp(radius).toFloat())
 private fun surface(view:View,radius:Int=24){surfaceThemes[view]=radius;view.background=card(radius=radius)}
 private fun button(text:String,fn:()->Unit)=Button(this).apply{
  this.text=text;isAllCaps=false;setTextColor(0xffeeeaf7.toInt());textSize=13f
  setTypeface(Typeface.create("sans-serif-medium",Typeface.NORMAL));minHeight=dp(44);minimumHeight=dp(44);minWidth=0;minimumWidth=0
  setPadding(dp(10),dp(8),dp(10),dp(8));backgroundTintList=null;stateListAnimator=null;elevation=0f
  controlThemes[this]=false;styleControl(this,false);setOnClickListener{fn()}
 }
 private fun styleControl(button:Button,primary:Boolean,selected:Boolean=false){
  val radius=dp(if(button is SignatureIconButton)100 else if(primary)26 else 18).toFloat()
  button.backgroundTintList=null
  button.background=android.graphics.drawable.RippleDrawable(ColorStateList.valueOf(0x33ffffff),MobileSignatureDesign.control(accent,radius,primary,selected),null)
  val tint=if(primary||selected)Color.WHITE else 0xffdedbea.toInt()
  button.setTextColor(tint)
  if(button is SignatureIconButton)button.glyphTint=tint
  navGlyphs[button]?.let{name->val icon=SignatureGlyph(name,dp(21),tint);icon.setBounds(0,0,dp(21),dp(21));if(wideLayout)button.setCompoundDrawables(icon,null,null,null) else button.setCompoundDrawables(null,icon,null,null)}
 }
 private fun primary(text:String,fn:()->Unit)=button(text,fn).apply{controlThemes[this]=true;styleControl(this,true)}
 private fun iconButton(glyph:String,description:String,primary:Boolean=false,fn:()->Unit)=SignatureIconButton(this).apply{
  text="";contentDescription=description;minWidth=0;minimumWidth=0;minHeight=0;minimumHeight=0;setPadding(0,0,0,0);backgroundTintList=null;stateListAnimator=null;elevation=0f
  this.glyph=glyph;glyphDp=if(primary)30 else 23
  controlThemes[this]=primary;styleControl(this,primary);setOnClickListener{fn()}
 }
 private fun navButton(name:String,caption:String,fn:()->Unit)=button(caption,fn).apply{
  navGlyphs[this]=when(name){"home"->"home";"browse"->"search";"library"->"library";else->"profile"}
  compoundDrawablePadding=dp(6);gravity=if(wideLayout)Gravity.CENTER_VERTICAL or Gravity.START else Gravity.CENTER
  textSize=if(wideLayout)14f else 11f;minHeight=dp(if(wideLayout)48 else 58);minimumHeight=minHeight
  styleControl(this,false,name==activePage)
 }

 private fun section(text:String)=label(text,20f,true).apply{setPadding(0,dp(22),0,dp(12))}
 private fun space(root:LinearLayout,height:Int){root.addView(View(this),LinearLayout.LayoutParams(1,dp(height)))}
 private fun column()=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL}
 private fun row()=LinearLayout(this).apply{orientation=LinearLayout.HORIZONTAL;gravity=Gravity.CENTER_VERTICAL}
 private fun addWeighted(row:LinearLayout,view:View){row.addView(view,LinearLayout.LayoutParams(0,-2,1f).apply{marginEnd=dp(6)})}
 private fun panel(padding:Int=16)=column().apply{surface(this);setPadding(dp(padding),dp(padding),dp(padding),dp(padding))}
 private fun page(name:String){
  val changed=activePage!=name
  activePage=name;dashboard.visibility=if(name=="home")View.VISIBLE else View.GONE;libraryPage.visibility=if(name=="library")View.VISIBLE else View.GONE;browsePage.visibility=if(name=="browse")View.VISIBLE else View.GONE;settingsPage.visibility=if(name=="settings")View.VISIBLE else View.GONE
  if(::miniDock.isInitialized)miniDock.visibility=if(!wideLayout&&name=="home")View.GONE else View.VISIBLE
  navButtons.forEach{(key,b)->styleControl(b,false,key==name)}
  if(name=="library")renderLibrary()
  if(changed&&::mainScroll.isInitialized)mainScroll.scrollTo(0,0)
 }
 private fun choosePanel(lyricsSelected:Boolean){
  showLyrics=lyricsSelected
  queueScroll.visibility=if(lyricsSelected||compact)View.GONE else View.VISIBLE
  lyricCard.visibility=if(lyricsSelected)View.VISIBLE else View.GONE
  styleControl(queueTab,false,!lyricsSelected);styleControl(lyricsTab,false,lyricsSelected)
 }
 private fun refreshEq(force:Boolean=false){
  if(!::eqGraph.isInitialized)return
  val now=android.os.SystemClock.elapsedRealtime()
  if(!force&&now-lastEqRefresh<2500)return
  lastEqRefresh=now
  val state=MobileEqualizer.state()
  eqGraph.update(state);eqGraph.visibility=if(state.available)View.VISIBLE else View.GONE
  eqStatus.text=if(!state.available)state.message else if(state.enabled)"Attivo · "+state.bands.size+" bande" else "Bypass · "+state.bands.size+" bande disponibili"
 }
 private fun togglePlayback(){
  val c=controller?:return
  if(c.mediaItemCount==0){page("browse");return}
  requestNotice=null;lastDiagnosticError=null
  if(c.playerError!=null||c.playbackState==Player.STATE_IDLE){playbackError=null;c.prepare();c.play();return}
  if(c.playbackState==Player.STATE_ENDED){c.seekTo(c.currentMediaItemIndex,0);c.play();return}
  if(c.playWhenReady)c.pause() else c.play()
 }
 private fun pickAudio(){startActivityForResult(Intent(Intent.ACTION_OPEN_DOCUMENT).apply{type="audio/*";addCategory(Intent.CATEGORY_OPENABLE);putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION)},42)}
 private fun pickCatalog(){startActivityForResult(Intent(Intent.ACTION_OPEN_DOCUMENT).apply{type="application/json";addCategory(Intent.CATEGORY_OPENABLE)},43)}
 private fun askStream(){val input=EditText(this).apply{hint="https://…/audio.mp3";setSingleLine(true);inputType=android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_URI};android.app.AlertDialog.Builder(this).setTitle("Streaming diretto").setMessage("Inserisci un URL audio autorizzato. La sorgente non viene salvata o sincronizzata.").setView(input).setNegativeButton("Annulla",null).setPositiveButton("Riproduci"){_,_->openStream(input.text.toString())}.show()}
 private fun timer(){val times=arrayOf("Disattiva","10 minuti","30 minuti","60 minuti","90 minuti");val values=intArrayOf(0,10,30,60,90);android.app.AlertDialog.Builder(this).setTitle("Sleep Timer").setItems(times){_,i->startService(Intent(this,PlaybackService::class.java).setAction("com.auralith.mobile.SLEEP").putExtra("minutes",values[i]))}.show()}
 private fun searchEngine(){
  if(!SignatureOnlineEngine.available)return
  val query=searchField.text.toString().trim().take(200)
  if(query.isBlank()){engineStatus.text="Cerca un titolo o un artista";return}
  if(MobilePrivacy.active){engineStatus.text="Disattiva l'ascolto privato per la sorgente OpenTune";return}
  val g=++engineGeneration
  engineStatus.text="Ricerca OpenTune…";engineRows.removeAllViews()
  try{SignatureOnlineEngine.initialize(this)}catch(_:Exception){engineStatus.text="Motore OpenTune non disponibile";return}
  worker.execute{
   val result=runCatching{SignatureOnlineEngine.search(query)}
   handler.post{
    if(uiAlive&&g==engineGeneration&&!MobilePrivacy.active){
     result.onSuccess{items->
      engineStatus.text=if(items.isEmpty())"Nessun brano trovato" else "${items.size} risultati OpenTune"
      if(items.isNotEmpty()){
       engineRows.addView(primary("▶ Riproduci risultati"){if(!MobilePrivacy.active)startItems(items)})
       items.forEachIndexed{i,item->engineRows.addView(trackRow(item){if(!MobilePrivacy.active)startItems(items,i)})}
      }
     }.onFailure{engineStatus.text="Ricerca non riuscita · verifica la connessione o la disponibilità della sorgente"}
    }
   }
  }
 }
 private fun configureJamendo(){
  val input=EditText(this).apply{hint="Client ID Jamendo";setSingleLine(true);inputType=android.text.InputType.TYPE_CLASS_TEXT}
  android.app.AlertDialog.Builder(this).setTitle("Music Hub · Jamendo").setMessage("Inserisci il Client ID della tua applicazione registrata su developer.jamendo.com. Catalogo indipendente, streaming autorizzato; non include tutti i brani commerciali. Nessun download.").setView(input).setNegativeButton("Annulla",null).setPositiveButton("Attiva"){_,_->
   runCatching{JamendoMusic(input.text.toString().trim())}.onSuccess{jamendo=it;jamendoGeneration++;jamendoRows.removeAllViews();jamendoStatus.text="Jamendo configurato · cerca un brano"}.onFailure{jamendoStatus.text="Client ID non valido"}
   input.text.clear()
  }.show()
 }
 private fun searchJamendo(){
  val client=jamendo?:run{configureJamendo();return}
  val q=searchField.text.toString().trim().take(200);if(q.isEmpty()){jamendoStatus.text="Scrivi un titolo, artista o album";return}
  val g=++jamendoGeneration;val quality=jamendoQuality;jamendoStatus.text="Ricerca Jamendo…";jamendoRows.removeAllViews()
  worker.execute{val result=runCatching{client.search(q,quality)};handler.post{if(uiAlive&&g==jamendoGeneration&&client===jamendo){result.onSuccess{items->jamendoStatus.text=if(items.isEmpty())"Nessun risultato Jamendo" else "${items.size} risultati · ${quality.label}";if(items.isNotEmpty()){jamendoRows.addView(primary("▶ Riproduci risultati"){startItems(items)});items.forEachIndexed{i,item->jamendoRows.addView(trackRow(item){startItems(items,i)})}}}.onFailure{jamendoStatus.text="Ricerca non riuscita. Controlla Client ID e connessione."}}}}
 }
 private fun chooseJamendoQuality(){
  val qualities=JamendoMusic.Quality.entries
  android.app.AlertDialog.Builder(this).setTitle("Qualità streaming Jamendo").setSingleChoiceItems(qualities.map{it.label}.toTypedArray(),jamendoQuality.ordinal){dialog,i->jamendoQuality=qualities[i];qualityButton.text=jamendoQuality.label;jamendoGeneration++;jamendoRows.removeAllViews();jamendoStatus.text="Qualità cambiata · cerca nuovamente";dialog.dismiss()}.setNegativeButton("Annulla",null).show()
 }
 private fun toggleFavorite(){
  val item=controller?.currentMediaItem?:return
  if(!item.mediaId.startsWith("content:")){android.widget.Toast.makeText(this,"I preferiti persistenti supportano per ora i brani locali.",android.widget.Toast.LENGTH_SHORT).show();return}
  if(MobilePrivacy.active){android.widget.Toast.makeText(this,"Disattiva l'ascolto privato per salvare il brano.",android.widget.Toast.LENGTH_SHORT).show();return}
  localLibrary.toggle(item);drawSaved();(favoriteButton as SignatureIconButton).glyph=if(localLibrary.contains(item.mediaId))"heart_on" else "heart"
 }
 private fun drawSaved(){
  if(!::savedRows.isInitialized)return
  savedRows.removeAllViews();val favorites=localLibrary.favorites()
  drawHomeFavorites(favorites)
  if(favorites.isEmpty())savedRows.addView(muted("Nessun preferito. Tocca il cuore nel player."))else{
   savedRows.addView(primary("▶ Riproduci preferiti"){startItems(favorites)})
   favorites.take(100).forEachIndexed{i,item->savedRows.addView(trackRow(item){startItems(favorites,i)})}
  }
 }
 private fun cycleCoverMode(){
  coverMode=(coverMode+1)%3
  applyCoverMode()
 }
 private fun applyCoverMode(){
  val labels=listOf("Cover Focus","Vinyl","Aura")
  coverModeButton.contentDescription="Visualizzazione · "+labels[coverMode]
  val round=coverMode!=0
  artworkFrame.background=SignatureLiquidGlass(accent,dp(if(round)200 else 25).toFloat(),1)
  artworkFrame.clipToOutline=true
  artworkFrame.scaleX=if(coverMode==2).88f else 1f
  artworkFrame.scaleY=artworkFrame.scaleX
  glassPlayer.background=SignatureLiquidGlass(accent,dp(30).toFloat(),3)
 }
 private fun connectMusicServer(){
  val fields=column().apply{setPadding(dp(18),0,dp(18),0)}
  val url=EditText(this).apply{hint="https://music.example.com";setSingleLine(true);inputType=android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_URI}
  val user=EditText(this).apply{hint="Utente";setSingleLine(true)}
  val pass=EditText(this).apply{hint="Password";setSingleLine(true);inputType=android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD}
  fields.addView(url);fields.addView(user);fields.addView(pass)
  android.app.AlertDialog.Builder(this).setTitle("Music Hub · server personale").setMessage("Collega un server Subsonic o Navidrome HTTPS per cercare e ascoltare la tua musica. Le credenziali rimangono in memoria per questa sessione.").setView(fields).setNegativeButton("Annulla",null).setPositiveButton("Collega"){_,_->
   val address=url.text.toString();val name=user.text.toString();val secret=pass.text.toString();pass.text.clear()
   val g=++serverGeneration;onlineStatus.text="Connessione al server…"
   worker.execute{val result=runCatching{MobileMusicServer(address,name,secret).also{it.ping()}};handler.post{if(uiAlive&&g==serverGeneration){result.onSuccess{musicServer=it;onlineStatus.text="Server musicale connesso · cerca un brano";onlineRows.removeAllViews()}.onFailure{onlineStatus.text="Connessione non riuscita. Controlla HTTPS e credenziali."}}}}
  }.show()
 }
 private fun openEqualizer(){
  val state=MobileEqualizer.state()
  if(!state.available){android.app.AlertDialog.Builder(this).setTitle("Equalizzatore").setMessage(state.message).setPositiveButton("OK",null).show();return}
  val scroll=ScrollView(this);val controls=column().apply{setPadding(dp(20),dp(8),dp(20),dp(12))};scroll.addView(controls)
  controls.addView(muted("Bande effettive dell'uscita audio. Disattiva l'EQ per evitare elaborazione aggiuntiva."))
  val enabled=Switch(this).apply{text="Equalizzatore attivo";isChecked=state.enabled}
  controls.addView(enabled)
  enabled.setOnCheckedChangeListener{_,on->if(!MobileEqualizer.enable(this,on))Toast.makeText(this,"Controllo EQ non disponibile",Toast.LENGTH_SHORT).show()}
  val sliders=mutableListOf<SeekBar>()
  state.bands.forEachIndexed{i,band->
   val frequency=if(band.centerHz>=1000)String.format(java.util.Locale.ITALY,"%.1f kHz",band.centerHz/1000.0) else "${band.centerHz} Hz"
   fun caption(gain:Int)=frequency+"   "+String.format(java.util.Locale.ITALY,"%+.1f dB",gain/100.0)
   val level=label(caption(band.level),14f);controls.addView(level)
   val slider=SeekBar(this).apply{max=(state.max-state.min).coerceAtLeast(1);progress=(band.level-state.min).coerceIn(0,max);progressTintList=android.content.res.ColorStateList.valueOf(accent)}
   controls.addView(slider);sliders.add(slider)
   slider.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{
    override fun onStartTrackingTouch(bar:SeekBar?){}
    override fun onStopTrackingTouch(bar:SeekBar?){}
    override fun onProgressChanged(bar:SeekBar?,value:Int,fromUser:Boolean){if(fromUser){val gain=value+state.min;if(MobileEqualizer.set(this@MainActivity,i,gain))level.text=caption(gain)}}
   })
  }
  val dialog=android.app.AlertDialog.Builder(this).setTitle("Audio · Equalizzatore").setView(scroll).setPositiveButton("Chiudi",null).setNeutralButton("Flat",null).create()
  dialog.setOnShowListener{dialog.getButton(android.app.AlertDialog.BUTTON_NEUTRAL).setOnClickListener{if(MobileEqualizer.flat(this)){dialog.dismiss();openEqualizer()}else Toast.makeText(this,"EQ non disponibile",Toast.LENGTH_SHORT).show()}}
  dialog.show()
 }
 private fun pickLyrics(){
  val key=controller?.currentMediaItem?.mediaId?:run{Toast.makeText(this,"Seleziona prima un brano",Toast.LENGTH_SHORT).show();return}
  if(MobilePrivacy.active)return
  pendingLyricKey=key
  startActivityForResult(Intent(Intent.ACTION_OPEN_DOCUMENT).apply{type="*/*";addCategory(Intent.CATEGORY_OPENABLE)},44)
 }
 private fun importLyrics(uri:Uri){
  val expected=pendingLyricKey;pendingLyricKey=""
  if(expected.isEmpty()||MobilePrivacy.active)return
  worker.execute{
   val parsed=runCatching{
    val raw=requireNotNull(contentResolver.openInputStream(uri)).use{input->
     val bytes=java.io.ByteArrayOutputStream();val buffer=ByteArray(8192)
     while(true){val n=input.read(buffer);if(n<0)break;require(bytes.size()+n<=262144){"File LRC troppo grande"};bytes.write(buffer,0,n)}
     String(bytes.toByteArray(),Charsets.UTF_8)
    }
    MobileLyrics.parse(raw)
   }
   handler.post{if(uiAlive&&!MobilePrivacy.active&&controller?.currentMediaItem?.mediaId==expected){
    parsed.onSuccess{lyrics=it;lyricKey=expected;lyricIndex=Int.MIN_VALUE;controller?.let{player->updateLyrics(player)}}.onFailure{Toast.makeText(this,"File LRC non valido o troppo grande",Toast.LENGTH_SHORT).show()}
   }}
  }
 }
 private fun updateLyrics(player:MediaController){
  val same=player.currentMediaItem?.mediaId==lyricKey&&!MobilePrivacy.active&&lyrics.isNotEmpty()
  val index=if(same)MobileLyrics.active(lyrics,player.currentPosition) else Int.MIN_VALUE
  if(index==lyricIndex)return
  lyricIndex=index
  lyricPrevious.text=if(same)lyrics.getOrNull(index-1)?.text.orEmpty() else ""
  lyricCurrent.text=if(same)lyrics.getOrNull(index)?.text?:"♫" else "Importa un file LRC del brano"
  lyricNext.text=if(same)lyrics.getOrNull(index+1)?.text.orEmpty() else "Testi sincronizzati · sessione corrente"
 }
 private fun chooseServerQuality(){
  val qualities=ServerAudioQuality.entries
  android.app.AlertDialog.Builder(this).setTitle("Qualità server personale").setSingleChoiceItems(qualities.map{it.label}.toTypedArray(),serverQuality.ordinal){dialog,i->
   serverQuality=qualities[i];serverQualityButton.text=serverQuality.label;serverGeneration++;onlineRows.removeAllViews();onlineStatus.text="Qualità cambiata · cerca nuovamente";dialog.dismiss()
  }.setNegativeButton("Annulla",null).show()
 }
 private fun downloadOffline(client:MobileMusicServer,item:MediaItem){
  if(Build.VERSION.SDK_INT<29){offlineStatus.text="Download offline richiede Android 10 o successivo";return}
  if(MobilePrivacy.active||downloadCancel!=null||client!==musicServer)return
  android.app.AlertDialog.Builder(this).setTitle("Salva per ascolto offline").setMessage("Scarica il file originale dal tuo server personale in Music/Auralith Offline. Conferma solo se sei autorizzato a conservarne una copia.").setNegativeButton("Annulla",null).setPositiveButton("Scarica"){_,_->
   if(MobilePrivacy.active||downloadCancel!=null||client!==musicServer)return@setPositiveButton
   val cancel=java.util.concurrent.atomic.AtomicBoolean(false);downloadCancel=cancel
   val progress=android.app.ProgressDialog(this).apply{setTitle("Download offline");setMessage("Preparazione…");setProgressStyle(android.app.ProgressDialog.STYLE_HORIZONTAL);max=100;isIndeterminate=true;setCancelable(false);setButton(android.content.DialogInterface.BUTTON_NEGATIVE,"Annulla"){_,_->cancel.set(true)};show()}
   downloadWorker.execute{
    val result=runCatching{client.downloadOriginal(applicationContext,item,{cancel.get()}){bytes,total->
     handler.post{if(uiAlive&&downloadCancel===cancel&&!cancel.get()){
      progress.isIndeterminate=total<=0
      if(total>0)progress.progress=((bytes*100)/total).toInt().coerceIn(0,100)
      progress.setMessage(String.format(java.util.Locale.ITALY,"%.1f MB scaricati",bytes/1048576.0))
     }}
    }}
    handler.post{if(uiAlive&&downloadCancel===cancel){downloadCancel=null;progress.dismiss();result.onSuccess{saved->offlineItems=MobileLocalSession.merge(listOf(saved),offlineItems);offlineStatus.text="Brano disponibile offline";rebuildLocalLibrary();loadOffline()}.onFailure{offlineStatus.text=if(cancel.get())"Download annullato" else "Download non riuscito: verifica permessi, formato e spazio sul dispositivo"}}}
   }
  }.show()
 }
 private fun loadOffline(){
  if(!::offlineRows.isInitialized)return
  val g=++offlineGeneration
  worker.execute{val result=runCatching{MobileOfflineFiles.list(applicationContext)};handler.post{if(uiAlive&&g==offlineGeneration){result.onSuccess{offlineItems=it;rebuildLocalLibrary();drawOffline()}.onFailure{offlineStatus.text="Libreria offline non disponibile"}}}}
 }
 private fun drawOffline(){
  offlineRows.removeAllViews()
  offlineStatus.text=if(offlineItems.isEmpty())"Nessun download. Salva un brano dal tuo server personale." else "${offlineItems.size} brani disponibili senza rete"
  if(offlineItems.isNotEmpty()){
   offlineRows.addView(primary("▶ Riproduci offline"){startItems(offlineItems)})
   offlineItems.take(100).forEachIndexed{i,item->offlineRows.addView(trackRow(item){startItems(offlineItems,i)})}
  }
 }
 private fun searchOnline(){
  val client=musicServer?:run{connectMusicServer();return}
  val query=searchField.text.toString().trim().take(200);if(query.isEmpty()){onlineStatus.text="Scrivi un titolo, artista o album";return}
  val g=++serverGeneration;val quality=serverQuality;onlineStatus.text="Ricerca online…";onlineRows.removeAllViews()
  worker.execute{val result=runCatching{client.search(query,quality)};handler.post{if(uiAlive&&g==serverGeneration&&client===musicServer){result.onSuccess{items->onlineStatus.text=if(items.isEmpty())"Nessun brano trovato sul server" else "${items.size} risultati online";if(items.isNotEmpty()){onlineRows.addView(primary("▶ Riproduci risultati online"){startItems(items)});items.forEachIndexed{i,item->onlineRows.addView(trackRow(item){startItems(items,i)});if(client.canDownload(item.mediaId)&&Build.VERSION.SDK_INT>=29)onlineRows.addView(button("↓  Salva originale offline"){downloadOffline(client,item)})}}}.onFailure{onlineStatus.text="Ricerca non riuscita. Controlla il server."}}}}
 }
 private fun disconnectMusicServer(){downloadCancel?.set(true);serverGeneration++;musicServer=null;onlineRows.removeAllViews();onlineStatus.text="Server non collegato";val c=controller;if(c?.currentMediaItem?.mediaId?.startsWith("authorized-subsonic:")==true){c.stop();c.clearMediaItems()};recentItems=recentItems.filterNot{it.mediaId.startsWith("authorized-subsonic:")};drawRecent();MobileMusicSources.clear("subsonic")}
 private fun rebuildLocalLibrary(){
  libraryItems=MobileLocalSession.merge(importedItems,offlineItems,scannedItems)
  libraryStatus.text=if(libraryItems.isEmpty())"Nessun file audio trovato. Importa un file o aggiungi una sorgente HTTPS." else libraryItems.size.toString()+" brani sul dispositivo"
  renderLibrary()
 }
 private fun restoreImportedDocuments(){
  worker.execute{
   val result=runCatching{
    contentResolver.persistedUriPermissions.asSequence().filter{it.isReadPermission}.take(500).mapNotNull{permission->
     val uri=permission.uri
     if(uri.scheme!="content")return@mapNotNull null
     runCatching{
      val name=uriName(uri)
      val mime=contentResolver.getType(uri).orEmpty()
      if(!mime.startsWith("audio/")&&!Regex("\\.(mp3|m4a|aac|wav|flac|ogg|opus|aiff|alac|wma|caf)$",RegexOption.IGNORE_CASE).containsMatchIn(name))return@runCatching null
      if(contentResolver.openFileDescriptor(uri,"r")?.use{true}!=true)return@runCatching null
      mediaItem(uri,uri.toString(),name)
     }.getOrNull()
    }.toList()
   }
   handler.post{if(uiAlive)result.onSuccess{importedItems=MobileLocalSession.merge(importedItems,it);rebuildLocalLibrary()}}
  }
 }
 private fun scanMusic(){
  val permission=if(Build.VERSION.SDK_INT>=33)Manifest.permission.READ_MEDIA_AUDIO else Manifest.permission.READ_EXTERNAL_STORAGE
  if(checkSelfPermission(permission)!=PackageManager.PERMISSION_GRANTED){requestPermissions(arrayOf(permission),51);return}
  val generation=++libraryGeneration;libraryStatus.text="Ricerca della musica sul dispositivo…"
  worker.execute {
   val result=runCatching {
    val items=mutableListOf<MediaItem>()
    val audio=MediaStore.Audio.Media.EXTERNAL_CONTENT_URI
    val columns=arrayOf(MediaStore.Audio.Media._ID,MediaStore.Audio.Media.TITLE,MediaStore.Audio.Media.ARTIST,MediaStore.Audio.Media.ALBUM)
    contentResolver.query(audio,columns,null,null,MediaStore.Audio.Media.TITLE+" ASC")?.use{c->
     while(c.moveToNext()&&items.size<2000){
      val uri=ContentUris.withAppendedId(audio,c.getLong(0))
      val title=c.getString(1)?.takeIf{it.isNotBlank()}?:"Brano audio"
      val artist=c.getString(2)?.takeUnless{it=="<unknown>"}?:""
      val album=c.getString(3)?.takeUnless{it=="<unknown>"}?:""
      items.add(mediaItem(uri,uri.toString(),title,artist,album))
     }
    }
    items.toList()
   }
   handler.post{if(uiAlive&&generation==libraryGeneration){result.onSuccess{scannedItems=it;rebuildLocalLibrary()}.onFailure{libraryStatus.text="Accesso alla libreria non riuscito"}}}
  }
 }
 override fun onRequestPermissionsResult(code:Int,permissions:Array<out String>,results:IntArray){super.onRequestPermissionsResult(code,permissions,results);if(code==51){if(results.firstOrNull()==PackageManager.PERMISSION_GRANTED)scanMusic() else libraryStatus.text="Permesso musica negato. Puoi importare file manualmente."}}
 private fun mediaItem(uri:Uri,id:String,title:String,artist:String="",album:String="")=MediaItem.Builder().setUri(uri).setMediaId(id).setRequestMetadata(MediaItem.RequestMetadata.Builder().setMediaUri(uri).build()).setMediaMetadata(MediaMetadata.Builder().setTitle(title).setArtist(artist).setAlbumTitle(album).build()).build()
 private fun startItems(items:List<MediaItem>,index:Int=0){
  if(items.isEmpty()||index !in items.indices)return
  val selected=items[index]
  MobilePlaybackDiagnostics.requestError(selected)?.let{message->
   requestNotice=message;lastDiagnosticError="REQUEST_REJECTED";Toast.makeText(this,message,Toast.LENGTH_LONG).show();return
  }
  val start=(index-249).coerceAtLeast(0)
  val bounded=items.drop(start).take(500)
  val before=bounded.take(index-start).filter{MobilePlaybackDiagnostics.requestError(it)==null}
  val after=bounded.drop(index-start+1).filter{MobilePlaybackDiagnostics.requestError(it)==null}
  val valid=before+selected+after
  playbackError=null;requestNotice=null;lastDiagnosticError=null
  requestedMediaId=selected.mediaId;requestStartedAt=android.os.SystemClock.elapsedRealtime()
  val c=controller
  if(c==null){pendingItems=valid;pendingIndex=before.size;detail.text="Preparazione del player…"}
  else{
   runCatching{c.setMediaItems(valid,before.size,0);c.prepare();c.play()}.onFailure{
    requestedMediaId=null;requestNotice="Richiesta non accettata dal player";lastDiagnosticError="REQUEST_REJECTED"
   }
  }
  page("home")
 }
 private fun loadVisibleCovers(){
  rowCovers.removeAll{it.target.get()==null}
  if(rowArtworkJobs>=4)return
  val rect=android.graphics.Rect()
  for(entry in rowCovers){
   if(rowArtworkJobs>=4)break
   val view=entry.target.get()?:continue
   if(entry.attempted||!view.isAttachedToWindow||!view.isShown||!view.getGlobalVisibleRect(rect))continue
   entry.attempted=true
   val hit=artworkLoader.cached(entry.request,128);if(hit!=null){view.setImageBitmap(hit);continue}
   rowArtworkJobs++
   rowArtworkWorker.execute{
    val bitmap=runCatching{artworkLoader.load(entry.request,128)}.getOrNull()
    handler.post{rowArtworkJobs=(rowArtworkJobs-1).coerceAtLeast(0);if(uiAlive&&bitmap!=null&&(!MobilePrivacy.active||!entry.request.id.startsWith("authorized-opentune:")))entry.target.get()?.takeIf{it.isAttachedToWindow}?.setImageBitmap(bitmap)}
   }
  }
 }
 private fun sourceName(id:String)=when{
  id.startsWith("authorized-opentune:")->"MUSIC HUB · OPENTUNE"
  id.startsWith("authorized-subsonic:")->"MUSIC HUB · SERVER PERSONALE"
  id.startsWith("authorized-jamendo:")->"MUSIC HUB · JAMENDO"
  id.startsWith("authorized-")->"STREAMING HTTPS"
  id.startsWith("content:")->"LIBRERIA · AUDIO LOCALE"
  else->"AURALITH SIGNATURE"
 }
 private fun statusText(c:MediaController):String{
  val error=c.playerError?.errorCodeName?:playbackError
  if(error!=null)return MobilePlaybackDiagnostics.explain(error)+" · premi Play per riprovare"
  requestNotice?.let{return it}
  requestedMediaId?.let{return "Richiesta al player in corso…"}
  return when{
   c.mediaItemCount==0->"Scegli un brano nel Music Hub o nella libreria"
   c.playbackState==Player.STATE_BUFFERING->"Caricamento audio…"
   c.playbackState==Player.STATE_ENDED->"Riproduzione terminata"
   c.isPlaying->"In riproduzione"
   else->"In pausa"
  }
 }
 private fun checkRequest(c:MediaController){
  val expected=requestedMediaId?:return
  if(c.currentMediaItem?.mediaId==expected){requestedMediaId=null;return}
  if(android.os.SystemClock.elapsedRealtime()-requestStartedAt>12000){
   requestedMediaId=null
   requestNotice="Il player non ha accettato il brano. Ripeti la ricerca o copia la diagnostica."
   lastDiagnosticError="SESSION_REQUEST_TIMEOUT"
  }
 }
 private fun copyDiagnostics(){
  val report=MobilePlaybackDiagnostics.report(this,controller,lastDiagnosticError)
  android.app.AlertDialog.Builder(this).setTitle("Diagnostica audio").setMessage(report+"\n\nNon contiene titoli, URL, credenziali o token.").setNegativeButton("Chiudi",null).setPositiveButton("Copia"){_,_->
   (getSystemService(CLIPBOARD_SERVICE) as android.content.ClipboardManager).setPrimaryClip(android.content.ClipData.newPlainText("Auralith diagnostica",report))
   Toast.makeText(this,"Diagnostica copiata",Toast.LENGTH_SHORT).show()
  }.show()
 }
 private fun trackRow(item:MediaItem,action:()->Unit):View{val b=row().apply{setPadding(dp(6),dp(6),dp(6),dp(6));isClickable=true;isFocusable=true;setOnClickListener{action()}};val icon=label("♪",22f,true).apply{gravity=Gravity.CENTER;background=card(radius=12);setTextColor(accent)};val frame=FrameLayout(this).apply{surface(this,11);clipToOutline=true};frame.addView(icon,FrameLayout.LayoutParams(-1,-1));val image=ImageView(this).apply{scaleType=ImageView.ScaleType.CENTER_CROP;importantForAccessibility=View.IMPORTANT_FOR_ACCESSIBILITY_NO};frame.addView(image,FrameLayout.LayoutParams(-1,-1));b.addView(frame,LinearLayout.LayoutParams(dp(42),dp(42)));artworkLoader.request(item)?.let{request->rowCovers.add(RowCover(java.lang.ref.WeakReference(image),request))};val words=column().apply{setPadding(dp(12),0,dp(8),0)};words.addView(label(item.mediaMetadata.title?.toString()?:"Brano",15f,true).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END});words.addView(muted(listOfNotNull(item.mediaMetadata.artist?.toString()?.takeIf{it.isNotBlank()},item.mediaMetadata.albumTitle?.toString()?.takeIf{it.isNotBlank()}).joinToString(" · ").ifBlank{"Audio"},12f).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END});b.addView(words,LinearLayout.LayoutParams(0,-2,1f));b.addView(ImageView(this).apply{setImageDrawable(SignatureGlyph("chevron",dp(15),0xff8f8c9f.toInt()));importantForAccessibility=View.IMPORTANT_FOR_ACCESSIBILITY_NO},LinearLayout.LayoutParams(dp(16),dp(16)));b.layoutParams=LinearLayout.LayoutParams(-1,-2).apply{bottomMargin=dp(6)};return b}
 private fun renderLibrary(){if(!::libraryRows.isInitialized)return;libraryRows.removeAllViews();val terms=localFilter.text.toString().lowercase(java.util.Locale.ROOT).split(Regex("\\s+")).filter{it.isNotBlank()};val all=libraryItems+catalog.map{mediaItem(Uri.parse(it.url),"authorized-catalog:"+it.id,it.title,it.artist,it.album)};val found=all.filter{item->val text=listOf(item.mediaMetadata.title,item.mediaMetadata.artist,item.mediaMetadata.albumTitle).joinToString(" ").lowercase(java.util.Locale.ROOT);terms.all{text.contains(it)}};if(found.isEmpty())libraryRows.addView(muted("Nessun risultato"));else {libraryRows.addView(primary("▶  Riproduci risultati"){startItems(found)});space(libraryRows,8);found.take(150).forEachIndexed{i,item->libraryRows.addView(trackRow(item){startItems(found,i)})};if(found.size>150)libraryRows.addView(muted("Primi 150 risultati. Affina la ricerca per gli altri."))}}
 private fun coverTile(item:MediaItem,action:()->Unit):View{
  val tile=column().apply{isClickable=true;isFocusable=true;setOnClickListener{action()};setPadding(dp(2),dp(3),dp(2),dp(3))}
  val frame=FrameLayout(this).apply{surface(this,15);clipToOutline=true}
  frame.addView(label("♫",28f,true).apply{gravity=Gravity.CENTER;setTextColor(accent)},FrameLayout.LayoutParams(-1,-1))
  val image=ImageView(this).apply{scaleType=ImageView.ScaleType.CENTER_CROP;importantForAccessibility=View.IMPORTANT_FOR_ACCESSIBILITY_NO}
  frame.addView(image,FrameLayout.LayoutParams(-1,-1));artworkLoader.request(item)?.let{rowCovers.add(RowCover(java.lang.ref.WeakReference(image),it))}
  tile.addView(frame,LinearLayout.LayoutParams(dp(88),dp(88)));space(tile,7)
  tile.addView(label(item.mediaMetadata.title?.toString()?:"Brano",12f,true).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END})
  tile.addView(muted(item.mediaMetadata.artist?.toString().orEmpty(),11f).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END})
  tile.layoutParams=LinearLayout.LayoutParams(dp(100),-2).apply{marginEnd=dp(8)}
  return tile
 }
 private fun drawRecent(){
  if(!::homeRecent.isInitialized)return
  homeRecent.removeAllViews()
  if(recentItems.isEmpty())homeRecent.addView(muted("I tuoi ascolti recenti appariranno qui."))
  else recentItems.take(8).forEach{item->homeRecent.addView(coverTile(item){startItems(listOf(item))})}
 }
 private fun drawHomeFavorites(favorites:List<MediaItem>){
  if(!::homeFavorites.isInitialized)return
  homeFavorites.removeAllViews()
  if(favorites.isEmpty())homeFavorites.addView(muted("I brani locali salvati con il cuore appariranno qui."))
  else favorites.take(8).forEach{item->homeFavorites.addView(coverTile(item){startItems(listOf(item))})}
 }
 private fun coverStrip(items:LinearLayout)=HorizontalScrollView(this).apply{isHorizontalScrollBarEnabled=false;clipToPadding=false;addView(items,FrameLayout.LayoutParams(-2,-2))}
 private fun updateArtwork(c:MediaController){
  val item=c.currentMediaItem;val key=item?.mediaId?:""
  if(key==artKey)return
  artKey=key;artwork.setImageDrawable(null);miniArtwork.setImageDrawable(null);coverPlaceholder.visibility=View.VISIBLE
  ambient.setArtwork(null)
  val request=item?.let{artworkLoader.request(it)}
  if(request==null){changeAccent(MobileSignatureDesign.defaultAccent);return}
  artworkWorker.execute{
   val bitmap=runCatching{artworkLoader.load(request,1024)}.getOrNull()
   val next=bitmap?.let{runCatching{MobileSignatureDesign.accent(it)}.getOrDefault(MobileSignatureDesign.defaultAccent)}?:MobileSignatureDesign.defaultAccent
   val small=bitmap?.let{runCatching{Bitmap.createScaledBitmap(it,12,12,true).let{b->if(b===it)b.copy(Bitmap.Config.ARGB_8888,false) else b}}.getOrNull()}
   handler.post{
    if(uiAlive&&artKey==key){
     if(bitmap!=null){artwork.setImageBitmap(bitmap);miniArtwork.setImageBitmap(bitmap);coverPlaceholder.visibility=View.GONE}
     ambient.setArtwork(small);changeAccent(next)
    }else small?.recycle()
   }
  }
 }
 private fun changeAccent(next:Int){
  themeAnimator?.cancel()
  if(accent==next){ambient.accent=next;applyPlayerAccent();return}
  val from=ambient.accent
  accent=next;applyPlayerAccent()
  themeAnimator=android.animation.ValueAnimator.ofArgb(from,next).apply{
   duration=320
   addUpdateListener{ambient.accent=it.animatedValue as Int}
   start()
  }
 }
 private fun applyPlayerAccent(){
  surfaceThemes.entries.toList().forEach{(view,radius)->view.background=MobileSignatureDesign.panel(accent,dp(radius).toFloat(),view.isSelected)}
  controlThemes.entries.toList().forEach{(view,primary)->styleControl(view,primary)}
  seek.progressTintList=ColorStateList.valueOf(accent);seek.thumbTintList=ColorStateList.valueOf(accent)
  seek.progressBackgroundTintList=ColorStateList.valueOf(0xff393644.toInt())
  sourceLabel.setTextColor(blend(accent,Color.WHITE,.23f));lyricCurrent.setTextColor(blend(accent,Color.WHITE,.55f));coverPlaceholder.setTextColor(accent)
  eqGraph.accent=accent
  navButtons.forEach{(name,view)->styleControl(view,false,name==activePage)}
  choosePanel(showLyrics);applyCoverMode()
 }
 override fun onCreate(savedInstanceState:Bundle?) {
  super.onCreate(savedInstanceState)
  artworkLoader=MobileArtwork(applicationContext)
  localLibrary=MobileSavedLibrary(this);recentItems=localLibrary.recent()
  val screenWidth=resources.configuration.screenWidthDp
  wideLayout=MobileSignatureDesign.wide(screenWidth)
  window.statusBarColor=0xff0a0b13.toInt();window.navigationBarColor=0xff0a0b13.toInt()
  window.decorView.systemUiVisibility=0
  shell=column().apply{background=ambient;setPadding(dp(12),dp(6),dp(12),dp(9))}
  if(Build.VERSION.SDK_INT>=35)shell.setOnApplyWindowInsetsListener{v,insets->val bars=insets.getInsets(android.view.WindowInsets.Type.systemBars());v.setPadding(dp(12)+bars.left,dp(6)+bars.top,dp(12)+bars.right,dp(9)+bars.bottom);insets}
  setContentView(shell)
  val body=row().apply{gravity=Gravity.TOP}
  shell.addView(body,LinearLayout.LayoutParams(-1,0,1f))
  val scroll=ScrollView(this).apply{isFillViewport=true;clipToPadding=false;isVerticalScrollBarEnabled=false};mainScroll=scroll
  val mainColumn=column()
  if(wideLayout){
   val rail=panel(14).apply{contentDescription="Navigazione tablet"}
   val brandRow=row();val logo=ImageView(this).apply{setImageResource(R.drawable.auralith_brand);contentDescription="Auralith";scaleType=ImageView.ScaleType.FIT_CENTER}
   brandRow.addView(logo,LinearLayout.LayoutParams(dp(42),dp(42)))
   val word=column().apply{setPadding(dp(8),0,0,0)};word.addView(label("Auralith",21f,true));word.addView(muted("S I G N A T U R E",9f));brandRow.addView(word,LinearLayout.LayoutParams(0,-2,1f));rail.addView(brandRow);space(rail,24)
   rail.addView(muted("ASCOLTA",10f));space(rail,8)
   for((name,caption) in listOf("home" to "In riproduzione","browse" to "Esplora","library" to "Libreria","settings" to "Impostazioni")){
    val b=navButton(name,caption){page(name)}
    navButtons.add(name to b);rail.addView(b);space(rail,7)
   }
   space(rail,16);rail.addView(muted("LA TUA MUSICA",10f));space(rail,8)
   rail.addView(button("♫  Libreria locale"){page("library");scroll.smoothScrollTo(0,0)})
   space(rail,6);rail.addView(button("♡  Preferiti"){page("library");scroll.post{scroll.smoothScrollTo(0,savedRows.top)}})
   space(rail,6);rail.addView(button("↓  Offline"){page("library");scroll.post{scroll.smoothScrollTo(0,offlineRows.top)}})
   space(rail,16);rail.addView(muted("DISPOSITIVI",10f));space(rail,8)
   rail.addView(button("☷  Coda"){page("home");choosePanel(false);scroll.smoothScrollTo(0,0)})
   space(rail,6);rail.addView(button("≋  Connect"){startActivity(Intent(this,ConnectActivity::class.java))})
   rail.addView(View(this),LinearLayout.LayoutParams(1,0,1f))
   rail.addView(muted("SIGNATURE / ANDROID",10f))
   body.addView(rail,LinearLayout.LayoutParams(dp(166),-1).apply{marginEnd=dp(12)})
  }else{
   val header=row();val logo=ImageView(this).apply{setImageResource(R.drawable.auralith_brand);contentDescription="Auralith";scaleType=ImageView.ScaleType.FIT_CENTER};header.addView(logo,LinearLayout.LayoutParams(dp(40),dp(40)))
   val brand=column().apply{setPadding(dp(10),0,0,0)};brand.addView(label("Auralith",24f,true));brand.addView(muted("S I G N A T U R E",9f));header.addView(brand,LinearLayout.LayoutParams(0,-2,1f));header.addView(iconButton("search","Cerca musica"){page("browse");searchField.requestFocus();(getSystemService(INPUT_METHOD_SERVICE) as android.view.inputmethod.InputMethodManager).showSoftInput(searchField,android.view.inputmethod.InputMethodManager.SHOW_IMPLICIT)},LinearLayout.LayoutParams(dp(44),dp(44)));header.addView(iconButton("connect","Auralith Connect"){startActivity(Intent(this,ConnectActivity::class.java))},LinearLayout.LayoutParams(dp(44),dp(44)));mainColumn.addView(header,LinearLayout.LayoutParams(-1,dp(56)))
  }
  body.addView(mainColumn,LinearLayout.LayoutParams(0,-1,1f))
  mainColumn.addView(scroll,LinearLayout.LayoutParams(-1,0,1f))
  val content=column();scroll.addView(content)
  dashboard=column();libraryPage=column();browsePage=column();settingsPage=column();content.addView(dashboard);content.addView(browsePage);content.addView(libraryPage);content.addView(settingsPage)
  val heading=row();val headingText=column();headingText.addView(muted("MUSIC PLAYER / SIGNATURE",10f));headingText.addView(label("In riproduzione",if(wideLayout)28f else 25f,true));heading.addView(headingText,LinearLayout.LayoutParams(0,-2,1f))
  heading.addView(button("⌕ Cerca"){page("browse");scroll.smoothScrollTo(0,0);searchField.requestFocus();(getSystemService(INPUT_METHOD_SERVICE) as android.view.inputmethod.InputMethodManager).showSoftInput(searchField,android.view.inputmethod.InputMethodManager.SHOW_IMPLICIT)})
  if(wideLayout){dashboard.addView(heading);space(dashboard,12)}else space(dashboard,6)
  glassPlayer=column().apply{background=SignatureLiquidGlass(accent,dp(30).toFloat(),3);setPadding(dp(if(wideLayout)18 else 16),dp(20),dp(if(wideLayout)18 else 16),dp(15));contentDescription="Player Signature"}
  val top=LinearLayout(this).apply{orientation=if(wideLayout)LinearLayout.HORIZONTAL else LinearLayout.VERTICAL;gravity=Gravity.CENTER_VERTICAL}
  glassPlayer.addView(top)
  val art=FrameLayout(this).apply{background=SignatureLiquidGlass(accent,dp(25).toFloat(),1);clipToOutline=true;contentDescription="Cornice copertina quadrata";setPadding(dp(2),dp(2),dp(2),dp(2));elevation=dp(7).toFloat()};artworkFrame=art
  val coverSize=dp(if(wideLayout)MobileSignatureDesign.artworkSize(screenWidth,true) else minOf(MobileSignatureDesign.artworkSize(screenWidth,false),(resources.configuration.screenHeightDp*.42f).toInt().coerceAtLeast(150)))
  top.addView(art,LinearLayout.LayoutParams(coverSize,coverSize).apply{gravity=Gravity.CENTER_HORIZONTAL;if(wideLayout)marginEnd=dp(18) else bottomMargin=dp(16)})
  coverPlaceholder=label("♫",70f,true).apply{gravity=Gravity.CENTER;setTextColor(accent)};art.addView(coverPlaceholder,FrameLayout.LayoutParams(-1,-1))
  artwork=ImageView(this).apply{scaleType=ImageView.ScaleType.FIT_CENTER;contentDescription="Copertina del brano"};art.addView(artwork,FrameLayout.LayoutParams(-1,-1))
  val info=column().apply{if(!wideLayout)gravity=Gravity.CENTER_HORIZONTAL}
  if(wideLayout)top.addView(info,LinearLayout.LayoutParams(0,-2,1f)) else top.addView(info,LinearLayout.LayoutParams(-1,-2))
  sourceLabel=muted("AURALITH SIGNATURE",11f);info.addView(sourceLabel);space(info,8)
  titleView=label("Nessun brano",if(wideLayout)29f else 27f,true).apply{maxLines=2;ellipsize=android.text.TextUtils.TruncateAt.END;if(!wideLayout)gravity=Gravity.CENTER};info.addView(titleView);space(info,5)
  detail=muted("Scegli un brano nella libreria",15f).apply{maxLines=2;ellipsize=android.text.TextUtils.TruncateAt.END;if(!wideLayout)gravity=Gravity.CENTER};info.addView(detail);space(info,8)
  playbackNotice=muted("Scegli un brano nel Music Hub o nella libreria",11f).apply{if(!wideLayout)gravity=Gravity.CENTER};info.addView(playbackNotice)
  space(info,10)
  val experience=row().apply{gravity=if(wideLayout)Gravity.START else Gravity.CENTER};favoriteButton=iconButton("heart","Preferiti"){toggleFavorite()};coverModeButton=iconButton("music","Visualizzazione copertina"){cycleCoverMode()};experience.addView(favoriteButton,LinearLayout.LayoutParams(dp(44),dp(44)));experience.addView(coverModeButton,LinearLayout.LayoutParams(dp(44),dp(44)));experience.addView(iconButton("more","Opzioni brano"){android.app.AlertDialog.Builder(this).setTitle("Riproduzione").setItems(arrayOf("Equalizzatore","Sleep timer","Coda di riproduzione","Testi sincronizzati")){_,i->when(i){0->openEqualizer();1->timer();2->choosePanel(false);3->choosePanel(true)}}.show()},LinearLayout.LayoutParams(dp(44),dp(44)));info.addView(experience)
  space(glassPlayer,15)
  seek=SeekBar(this).apply{progressTintList=ColorStateList.valueOf(accent);thumbTintList=ColorStateList.valueOf(accent);contentDescription="Posizione riproduzione";setPadding(dp(8),0,dp(8),0)}
  glassPlayer.addView(seek,LinearLayout.LayoutParams(-1,dp(28)))
  val timeline=row();time=muted("0:00 / 0:00",12f);timeline.addView(time,LinearLayout.LayoutParams(0,-2,1f));actualQuality=muted("Qualità effettiva",11f);actualQuality.gravity=Gravity.END;timeline.addView(actualQuality,LinearLayout.LayoutParams(0,-2,1.6f));glassPlayer.addView(timeline);space(glassPlayer,11)
  val controls=row().apply{gravity=Gravity.CENTER}
  shuffleButton=iconButton("shuffle","Riproduzione casuale"){controller?.let{it.shuffleModeEnabled=!it.shuffleModeEnabled}}
  repeatButton=iconButton("repeat","Ripetizione"){controller?.let{it.repeatMode=(it.repeatMode+1)%3}}
  val previous=iconButton("previous","Brano precedente"){controller?.seekToPreviousMediaItem()}
  val next=iconButton("next","Brano successivo"){controller?.seekToNextMediaItem()}
  play=iconButton("play","Riproduci o metti in pausa",true){togglePlayback()}
  for(b in listOf(shuffleButton,previous,play,next,repeatButton)){
   val isPlay=b===play
   controls.addView(b,LinearLayout.LayoutParams(dp(if(isPlay)66 else 42),dp(if(isPlay)66 else 46)).apply{marginStart=dp(2);marginEnd=dp(2)})
  }
  glassPlayer.addView(controls)
  space(glassPlayer,7);val tools=row();timerLabel=muted("Timer disattivato",11f);tools.addView(timerLabel,LinearLayout.LayoutParams(0,-2,1f));tools.addView(button("Timer"){timer()});glassPlayer.addView(tools)
  sidePanel=panel(13)
  val tabs=row();queueTab=button("Coda"){choosePanel(false)};lyricsTab=button("Testi"){choosePanel(true)};addWeighted(tabs,queueTab);addWeighted(tabs,lyricsTab);sidePanel.addView(tabs);space(sidePanel,12)
  queue=column();queue.addView(muted("La coda è vuota"));queueScroll=ScrollView(this).apply{isFillViewport=false;isVerticalScrollBarEnabled=true;isNestedScrollingEnabled=true;addView(queue)}
  sidePanel.addView(queueScroll,LinearLayout.LayoutParams(-1,dp(if(wideLayout)310 else 172)))
  lyricCard=column().apply{setPadding(dp(7),dp(6),dp(7),dp(8))}
  lyricPrevious=muted("",15f);lyricCurrent=label("Importa un file LRC del brano",23f,true);lyricNext=muted("Testi sincronizzati · sessione corrente",15f);lyricCard.addView(lyricPrevious);space(lyricCard,9);lyricCard.addView(lyricCurrent);space(lyricCard,9);lyricCard.addView(lyricNext);space(lyricCard,12);lyricCard.addView(button("Importa testo LRC"){pickLyrics()});sidePanel.addView(lyricCard)
  if(wideLayout){
   val upper=row().apply{gravity=Gravity.TOP}
   upper.addView(glassPlayer,LinearLayout.LayoutParams(0,-2,2.1f).apply{marginEnd=dp(12)})
   upper.addView(sidePanel,LinearLayout.LayoutParams(0,-2,1f));dashboard.addView(upper)
  }else{dashboard.addView(glassPlayer);space(dashboard,12);dashboard.addView(sidePanel)}
  space(dashboard,12)
  val equalizer=panel(14);equalizer.addView(label("Equalizzatore",17f,true));space(equalizer,8)
  eqGraph=SignatureEqGraph(this).apply{contentDescription="Curva delle bande audio reali"};equalizer.addView(eqGraph,LinearLayout.LayoutParams(-1,dp(105)))
  eqStatus=muted("In attesa della sessione audio",12f);equalizer.addView(eqStatus);space(equalizer,8);equalizer.addView(button("Regola EQ"){openEqualizer()})
  val favorites=panel(14);favorites.addView(label("Preferiti",17f,true));space(favorites,10);homeFavorites=row();favorites.addView(coverStrip(homeFavorites));drawHomeFavorites(localLibrary.favorites())
  val connect=panel(14);connect.addView(label("Connect & dispositivi",17f,true));space(connect,10)
  connect.addView(muted("DISPOSITIVO LOCALE",10f));space(connect,4);connect.addView(label(Build.MODEL.take(60),15f,true));space(connect,6);connect.addView(muted("Gestisci gli altri player tramite Auralith Connect.",12f));space(connect,10);connect.addView(button("≋  Apri Connect"){startActivity(Intent(this,ConnectActivity::class.java))})
  if(wideLayout){
   val lower=row().apply{gravity=Gravity.TOP}
   lower.addView(equalizer,LinearLayout.LayoutParams(0,-2,1f).apply{marginEnd=dp(10)})
   lower.addView(favorites,LinearLayout.LayoutParams(0,-2,1.15f).apply{marginEnd=dp(10)})
   lower.addView(connect,LinearLayout.LayoutParams(0,-2,1f));dashboard.addView(lower)
  }else{dashboard.addView(favorites);space(dashboard,12);dashboard.addView(connect);space(dashboard,12);dashboard.addView(equalizer)}
  space(dashboard,12);val recent=panel(14);recent.addView(label("Ascoltati di recente",18f,true));space(recent,12);homeRecent=row();recent.addView(coverStrip(homeRecent));dashboard.addView(recent);drawRecent();space(dashboard,12)
  choosePanel(false)
  // Browse and the personal library are separate destinations, not one long settings form.
  browsePage.addView(label("Esplora",34f,true));space(browsePage,5);browsePage.addView(muted("Trova la musica che vuoi ascoltare.",14f));space(browsePage,16)
  searchField=EditText(this).apply{hint="Cerca brani, artisti, album…";setSingleLine(true);setTextColor(Color.WHITE);setHintTextColor(0xffc7bed8.toInt());surface(this,24);setPadding(dp(16),dp(14),dp(16),dp(14));imeOptions=android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH}
  browsePage.addView(searchField);space(browsePage,12)
  searchField.setOnEditorActionListener{_,action,_->if(action==android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH){(getSystemService(INPUT_METHOD_SERVICE) as android.view.inputmethod.InputMethodManager).hideSoftInputFromWindow(searchField.windowToken,0);if(SignatureOnlineEngine.available)searchEngine() else if(musicServer!=null)searchOnline() else {localFilter.setText(searchField.text);page("library")};true}else false}
  if(SignatureOnlineEngine.available){
   val hub=panel(16);hub.addView(label("Music Hub",22f,true));space(hub,5);hub.addView(muted("Ricerca e riproduzione integrata"));space(hub,12);hub.addView(primary("Cerca musica"){searchEngine()})
   engineStatus=muted("Cerca un titolo o un artista");space(hub,9);hub.addView(engineStatus);engineRows=column();hub.addView(engineRows);browsePage.addView(hub);space(browsePage,14)
  }
  val personal=panel(16);personal.addView(label("La tua musica online",19f,true));space(personal,8)
  val sourceControls=row();addWeighted(sourceControls,button("Collega server"){connectMusicServer()});addWeighted(sourceControls,primary("Cerca"){searchOnline()});personal.addView(sourceControls)
  serverQualityButton=button(serverQuality.label){chooseServerQuality()};personal.addView(serverQualityButton);onlineStatus=muted("Subsonic / Navidrome HTTPS");personal.addView(onlineStatus);onlineRows=column();personal.addView(onlineRows);browsePage.addView(personal);space(browsePage,12)
  val independent=panel(16);independent.addView(label("Musica indipendente",19f,true));space(independent,8)
  val jamendoControls=row();addWeighted(jamendoControls,button("Attiva Jamendo"){configureJamendo()});addWeighted(jamendoControls,primary("Cerca"){searchJamendo()});independent.addView(jamendoControls)
  qualityButton=button(jamendoQuality.label){chooseJamendoQuality()};independent.addView(qualityButton);jamendoStatus=muted("Richiede Client ID personale");independent.addView(jamendoStatus);jamendoRows=column();independent.addView(jamendoRows);browsePage.addView(independent);space(browsePage,14)
  browsePage.addView(button("Apri sorgente HTTPS autorizzata"){askStream()});browsePage.addView(button("Importa catalogo musicale"){pickCatalog()})
  libraryPage.addView(label("La tua libreria",32f,true));space(libraryPage,12)
  localFilter=EditText(this).apply{hint="Filtra la tua musica";setSingleLine(true);setTextColor(Color.WHITE);setHintTextColor(0xffc7bed8.toInt());surface(this,24);setPadding(dp(16),dp(12),dp(16),dp(12))}
  libraryPage.addView(localFilter);space(libraryPage,12)
  val imports=row();addWeighted(imports,primary("Scansiona"){scanMusic()});addWeighted(imports,button("Importa audio"){pickAudio()});libraryPage.addView(imports)
  libraryPage.addView(section("Preferiti"));savedRows=column();libraryPage.addView(savedRows);drawSaved()
  libraryPage.addView(section("Offline"));offlineStatus=muted("Caricamento libreria offline…");libraryPage.addView(offlineStatus);offlineRows=column();libraryPage.addView(offlineRows);libraryPage.addView(button("Aggiorna offline"){loadOffline()})
  libraryPage.addView(section("Brani sul dispositivo"));libraryStatus=muted("Consenti l'accesso alla musica per trovare automaticamente i tuoi brani.");libraryPage.addView(libraryStatus);space(libraryPage,14);libraryRows=column();libraryPage.addView(libraryRows)
  localFilter.addTextChangedListener(object:TextWatcher{override fun beforeTextChanged(s:CharSequence?,start:Int,count:Int,after:Int){};override fun onTextChanged(s:CharSequence?,start:Int,before:Int,count:Int){renderLibrary()};override fun afterTextChanged(s:Editable?){} })
  settingsPage.addView(label("Il tuo spazio",32f,true));space(settingsPage,8);settingsPage.addView(muted("Personalizza l'ascolto e i dispositivi.",14f))
  settingsPage.addView(section("Audio"));settingsPage.addView(button("Diagnostica audio · copia report"){copyDiagnostics()});settingsPage.addView(button("Equalizzatore avanzato"){openEqualizer()});settingsPage.addView(muted("Le bande dipendono dal dispositivo e dalla sessione audio attiva."));settingsPage.addView(section("Esperienza"));settingsPage.addView(button("Gym / Auto · comandi grandi"){compact=!compact;controls.childrenForMode(compact);choosePanel(showLyrics);titleView.textSize=if(compact)32f else if(wideLayout)28f else 25f;page("home")});settingsPage.addView(button("Sleep timer"){timer()});settingsPage.addView(button("Riprova riproduzione"){controller?.let{playbackError=null;it.prepare();it.play()}});settingsPage.addView(button("Auralith Connect"){startActivity(Intent(this,ConnectActivity::class.java))})
  settingsPage.addView(Switch(this).apply{text="Ascolto privato";setTextColor(Color.WHITE);isChecked=MobilePrivacy.active;setOnCheckedChangeListener{_,enabled->MobilePrivacy.active=enabled;if(enabled){requestedMediaId=null;requestNotice=null;lastDiagnosticError=null;artworkLoader.clear();lyrics=emptyList();lyricKey="";pendingLyricKey="";controller?.let{updateLyrics(it)};downloadCancel?.set(true);engineGeneration++;if(::engineRows.isInitialized){engineRows.removeAllViews();engineStatus.text="OpenTune sospeso durante l\'ascolto privato"};recentItems=recentItems.filterNot{it.mediaId.startsWith("authorized-opentune:")};drawRecent();if(pendingItems?.any{it.mediaId.startsWith("authorized-opentune:")}==true)pendingItems=null};startService(Intent(this@MainActivity,PlaybackService::class.java).setAction(MobilePrivacy.ACTION).putExtra("enabled",enabled))}})
  settingsPage.addView(muted("In ascolto privato non si aggiorna la sessione salvata e Connect non condivide il player."))
  settingsPage.addView(section("Sorgenti musicali"));settingsPage.addView(button("Collega server musicale HTTPS"){page("browse");connectMusicServer()});settingsPage.addView(button("Disconnetti server musicale"){disconnectMusicServer()});settingsPage.addView(muted("Musica locale, Subsonic / Navidrome, Jamendo e sorgenti HTTPS autorizzate. OpenTune, quando incluso, usa la sua sorgente originale; la disponibilità dei singoli brani dipende dal fornitore."))
  val dock=row().apply{surface(this,22);setPadding(dp(10),dp(8),dp(10),dp(8))};miniDock=dock;val dockCover=FrameLayout(this).apply{surface(this,11);clipToOutline=true};dockCover.addView(label("♪",20f,true).apply{gravity=Gravity.CENTER},FrameLayout.LayoutParams(-1,-1));miniArtwork=ImageView(this).apply{scaleType=ImageView.ScaleType.CENTER_CROP;contentDescription="Copertina corrente"};dockCover.addView(miniArtwork,FrameLayout.LayoutParams(-1,-1));dockCover.setOnClickListener{page("home");scroll.smoothScrollTo(0,0)};dock.addView(dockCover,LinearLayout.LayoutParams(dp(46),dp(46)));val dockText=column().apply{setPadding(dp(10),0,dp(6),0)};miniTitle=label("Nessun brano",14f,true).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END};miniArtist=muted("Auralith",12f).apply{maxLines=1;ellipsize=android.text.TextUtils.TruncateAt.END};dockText.addView(miniTitle);dockText.addView(miniArtist);dockText.setOnClickListener{page("home");scroll.smoothScrollTo(0,0)};dock.addView(dockText,LinearLayout.LayoutParams(0,-2,1f));miniPlay=iconButton("play","Riproduci o pausa nel dock",true){togglePlayback()};if(wideLayout){dock.addView(iconButton("previous","Precedente nel dock"){controller?.seekToPreviousMediaItem()},LinearLayout.LayoutParams(dp(44),dp(44)));dock.addView(miniPlay,LinearLayout.LayoutParams(dp(52),dp(48)));dock.addView(iconButton("next","Successivo nel dock"){controller?.seekToNextMediaItem()},LinearLayout.LayoutParams(dp(44),dp(44)))}else dock.addView(miniPlay,LinearLayout.LayoutParams(dp(52),dp(48)));space(shell,8);shell.addView(dock,LinearLayout.LayoutParams(-1,-2));space(shell,5)
  if(!wideLayout){val nav=row().apply{surface(this,30);setPadding(dp(5),dp(4),dp(5),dp(4))};for((name,caption) in listOf("home" to "Home","browse" to "Cerca","library" to "Libreria","settings" to "Tu")){val b=navButton(name,caption){page(name)};navButtons.add(name to b);nav.addView(b,LinearLayout.LayoutParams(0,-2,1f).apply{marginStart=dp(2);marginEnd=dp(2)})};shell.addView(nav)}
  page("home");applyPlayerAccent();refreshEq(true);loadOffline();restoreImportedDocuments()
  seek.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{override fun onProgressChanged(s:SeekBar?,p:Int,u:Boolean){};override fun onStartTrackingTouch(s:SeekBar?){dragging=true};override fun onStopTrackingTouch(s:SeekBar?){controller?.seekTo((s?.progress?:0)*1000L);dragging=false}})
  val permission=if(Build.VERSION.SDK_INT>=33)Manifest.permission.READ_MEDIA_AUDIO else Manifest.permission.READ_EXTERNAL_STORAGE
  if(checkSelfPermission(permission)==PackageManager.PERMISSION_GRANTED)scanMusic()
  if(Build.VERSION.SDK_INT>=33&&checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED)requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS),10)
 }
 override fun onStart(){super.onStart();val f=MediaController.Builder(this,SessionToken(this,ComponentName(this,PlaybackService::class.java))).buildAsync();future=f;f.addListener({if(future===f){try{controller=f.get();pendingItems?.let{items->controller?.apply{setMediaItems(items,pendingIndex.coerceIn(items.indices),0);prepare();play()};pendingItems=null};controller?.addListener(object:Player.Listener{override fun onEvents(player:Player,events:Player.Events){playbackError=player.playerError?.errorCodeName;refresh();renderQueue()};override fun onPlayerError(error:PlaybackException){playbackError=error.errorCodeName;lastDiagnosticError=MobilePlaybackDiagnostics.errorSummary(error);requestedMediaId=null;refresh()}});refresh();renderQueue()}catch(e:Exception){detail.text="Player non disponibile";lastDiagnosticError="CONTROLLER_CONNECTION_FAILED";requestedMediaId=null}}},mainExecutor);handler.post(tick)}
 override fun onStop(){lastQueueSignature="";handler.removeCallbacks(tick);future?.let{MediaController.releaseFuture(it)};future=null;controller=null;super.onStop()}
 private fun openStream(input:String){try{val u=URI(input.trim());require(u.scheme.equals("https",true)&&!u.host.isNullOrBlank()&&u.rawUserInfo==null&&u.rawFragment==null){"URL HTTPS non valido"};require(u.toASCIIString().length<=4096){"URL troppo lungo"};val item=mediaItem(Uri.parse(u.toASCIIString()),"authorized-stream:"+java.util.UUID.randomUUID(),"Streaming HTTPS",u.host);startItems(listOf(item))}catch(e:Exception){playbackError=e.message?:"URL non valido";detail.text=playbackError}}
 private fun showCatalog(){if(catalog.isEmpty()){android.app.AlertDialog.Builder(this).setTitle("Catalogo musicale").setMessage("Importa prima un manifest JSON Auralith con URL audio HTTPS che sei autorizzato a riprodurre. Il catalogo è temporaneo.").setPositiveButton("OK",null).show();return};val search=EditText(this).apply{hint="Cerca brano, artista, album";setSingleLine(true)};val rows=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL};val scroll=ScrollView(this).apply{addView(rows)};val body=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;setPadding(dp(16),dp(8),dp(16),dp(8));addView(search);addView(scroll,LinearLayout.LayoutParams(-1,dp(360)))};val dialog=android.app.AlertDialog.Builder(this).setTitle("Catalogo autorizzato").setView(body).setNegativeButton("Chiudi",null).create();fun draw(){rows.removeAllViews();val items=AuthorizedCatalog.search(catalog,search.text.toString());rows.addView(label(items.size.toString()+" risultati",14f));if(items.isNotEmpty())rows.addView(button("Riproduci tutti i risultati"){dialog.dismiss();playCatalog(items,0)});items.forEachIndexed{i,t->rows.addView(button(t.title+" · "+t.artist+" · "+t.album){dialog.dismiss();playCatalog(items,i)})}};search.addTextChangedListener(object:android.text.TextWatcher{override fun beforeTextChanged(s:CharSequence?,start:Int,count:Int,after:Int){};override fun onTextChanged(s:CharSequence?,start:Int,before:Int,count:Int){draw()};override fun afterTextChanged(s:android.text.Editable?){}});draw();dialog.show()}
 private fun playCatalog(items:List<AuthorizedTrack>,index:Int){startItems(items.map{mediaItem(Uri.parse(it.url),"authorized-catalog:"+it.id,it.title,it.artist,it.album)},index)}
 private fun importCatalog(uri:Uri){try{val data=contentResolver.openInputStream(uri)?.use{input->val output=java.io.ByteArrayOutputStream();val buffer=ByteArray(8192);while(true){val n=input.read(buffer);if(n<0)break;if(output.size()+n>1048576)throw IllegalArgumentException("Catalogo troppo grande");output.write(buffer,0,n)};output.toByteArray()}?:throw IllegalArgumentException("File non leggibile");catalog=AuthorizedCatalog.parse(String(data,Charsets.UTF_8));renderLibrary();android.app.AlertDialog.Builder(this).setTitle("Catalogo importato").setMessage(catalog.size.toString()+" brani. Gli URL non sono inviati a Connect o salvati nelle sessioni.").setPositiveButton("Esplora"){_,_->showCatalog()}.setNegativeButton("Chiudi",null).show()}catch(e:Exception){android.app.AlertDialog.Builder(this).setTitle("Catalogo non valido").setMessage(e.message?: "Importazione non riuscita").setPositiveButton("OK",null).show()}}
 private fun uriName(uri:Uri):String=try{contentResolver.query(uri,arrayOf(OpenableColumns.DISPLAY_NAME),null,null,null)?.use{if(it.moveToFirst())it.getString(0) else null}?: "Brano audio"}catch(e:Exception){"Brano audio"}
 @Deprecated("Document picker compatibility") override fun onActivityResult(requestCode:Int,resultCode:Int,data:Intent?){super.onActivityResult(requestCode,resultCode,data);if(requestCode==44){if(resultCode==RESULT_OK)data?.data?.let{importLyrics(it)} else pendingLyricKey="";return};if(requestCode==43){if(resultCode==RESULT_OK)data?.data?.let{importCatalog(it)};return};if(requestCode!=42||resultCode!=RESULT_OK||data==null)return;val uris=mutableListOf<Uri>();data.clipData?.let{for(i in 0 until it.itemCount)uris.add(it.getItemAt(i).uri)};data.data?.let{if(!uris.contains(it))uris.add(it)};playbackError=null;val items=uris.take(500).mapNotNull{uri->try{contentResolver.takePersistableUriPermission(uri,Intent.FLAG_GRANT_READ_URI_PERMISSION);mediaItem(uri,uri.toString(),uriName(uri))}catch(e:Exception){null}};if(items.isEmpty()){detail.text="Nessun file accessibile";return};importedItems=MobileLocalSession.merge(items,importedItems);rebuildLocalLibrary();startItems(items)}
 private fun LinearLayout.childrenForMode(on:Boolean){for(i in 0 until childCount){val v=getChildAt(i);if(v is Button){v.textSize=if(on)26f else 14f;v.minHeight=dp(if(on)80 else 48)}}}
 private fun fmt(ms:Long):String{val seconds=ms.coerceAtLeast(0)/1000;return "%d:%02d".format(seconds/60,seconds%60)}
 private fun refresh(){val c=controller?:return;titleView.text=c.mediaMetadata.title?: "Nessun brano";detail.text=c.mediaMetadata.artist?.takeIf{it.isNotBlank()}?: "Auralith";sourceLabel.text=sourceName(c.currentMediaItem?.mediaId.orEmpty());checkRequest(c);playbackNotice.text=statusText(c);val glyph=if(c.playWhenReady&&c.playerError==null&&c.playbackState!=Player.STATE_ENDED)"pause" else "play";(play as SignatureIconButton).glyph=glyph;(miniPlay as SignatureIconButton).glyph=glyph;miniTitle.text=titleView.text;miniArtist.text=if(c.playerError!=null||playbackError!=null||c.playbackState==Player.STATE_BUFFERING)playbackNotice.text else detail.text;actualQuality.text=MobileAudioQuality.describe(c);updateArtwork(c);updateLyrics(c);val current=c.currentMediaItem;val favoriteKey=current?.mediaId?:"";if(favoriteKey!=lastFavoriteKey){lastFavoriteKey=favoriteKey;(favoriteButton as SignatureIconButton).glyph=if(current!=null&&localLibrary.contains(current.mediaId))"heart_on" else "heart"};if(!MobilePrivacy.active&&c.isPlaying&&current!=null&&current.mediaId!=lastRecorded){lastRecorded=current.mediaId;recentItems=(listOf(current)+recentItems.filter{it.mediaId!=current.mediaId}).take(12);localLibrary.record(current);drawRecent()};if(current==null)lastRecorded="";(shuffleButton as SignatureIconButton).glyphTint=if(c.shuffleModeEnabled)accent else 0xffdedbea.toInt();(repeatButton as SignatureIconButton).glyph=if(c.repeatMode==1)"repeat1" else "repeat";(repeatButton as SignatureIconButton).glyphTint=if(c.repeatMode!=0)accent else 0xffdedbea.toInt();refreshEq();val deadline=getSharedPreferences("auralith-local-session",MODE_PRIVATE).getLong("sleepDeadline",0);val remaining=(deadline-android.os.SystemClock.elapsedRealtime()).coerceAtLeast(0);timerLabel.text=if(remaining>0)"Pausa tra "+fmt(remaining) else "Timer disattivato";val duration=c.duration.coerceIn(0,Int.MAX_VALUE.toLong()*1000L);seek.max=(duration/1000).toInt();if(!dragging)seek.progress=(c.currentPosition.coerceAtLeast(0)/1000).toInt();time.text=fmt(c.currentPosition)+" / "+fmt(duration)}
 private fun renderQueue(){
  val c=controller?:return
  val signature=buildString{append(c.currentMediaItemIndex);append(':');append(c.mediaItemCount);for(i in 0 until c.mediaItemCount.coerceAtMost(100)){append('|');append(c.getMediaItemAt(i).mediaId)}}
  if(signature==lastQueueSignature)return
  lastQueueSignature=signature
  queue.removeAllViews();queueTab.text="Coda ("+c.mediaItemCount+")"
  if(c.mediaItemCount==0)queue.addView(muted("La coda è vuota"))
  for(i in 0 until c.mediaItemCount.coerceAtMost(100)){
   val item=c.getMediaItemAt(i)
   val itemView=trackRow(item){controller?.let{player->if(i<player.mediaItemCount&&player.getMediaItemAt(i).mediaId==item.mediaId){player.seekTo(i,0);player.play()}}};if(i==c.currentMediaItemIndex){surface(itemView,14);itemView.isSelected=true;itemView.background=MobileSignatureDesign.panel(accent,dp(14).toFloat(),true)};queue.addView(itemView)
  }
 }
 override fun onDestroy(){uiAlive=false;themeAnimator?.cancel();ambient.setArtwork(null);navGlyphs.clear();surfaceThemes.clear();controlThemes.clear();rowCovers.clear();artworkWorker.shutdownNow();rowArtworkWorker.shutdownNow();artworkLoader.clear();downloadCancel?.set(true);offlineGeneration++;downloadWorker.shutdownNow();libraryGeneration++;serverGeneration++;jamendoGeneration++;engineGeneration++;worker.shutdownNow();super.onDestroy()}
}

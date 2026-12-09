package com.auralith.mobile.preview
import android.app.Activity
import android.content.ComponentName
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import com.google.common.util.concurrent.ListenableFuture
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import android.widget.*
import android.view.Gravity
import android.view.View
import org.json.JSONObject
import org.json.JSONArray
import java.net.URI
import android.net.Uri
import java.security.MessageDigest
import java.net.URL
import javax.net.ssl.HttpsURLConnection
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec
import java.util.concurrent.Executors

class ConnectActivity : Activity() {
 data class Config(val base:String,val deviceId:String,val token:String)
 private val worker=Executors.newSingleThreadExecutor()
 private val handler=Handler(Looper.getMainLooper())
 private var cfg:Config?=null
 private var selected:String?=null
 private var preferred:String?=null
 private lateinit var preferenceButton:Button
 private lateinit var tasteLabel:TextView
 private var state:JSONObject?=null
 private var requested:String?=null
 private var active=false
 private var allowRemote=false
 private var fingerprintId:String?=null
 private var fingerprintValue:String?=null
 private var verifiedId:String?=null
 private var verifiedKey:String?=null
 private lateinit var handoffButton:Button
 private lateinit var prepareButton:Button
 private var preparingHandoff=false
 private fun prepareMatchingFile(){
  val c=cfg?:return;val p=controller?:return;val target=selected?:return;val expected=state?.optString("mediaKey")?:return;if(MobilePrivacy.active||!allowRemote||p.isPlaying||p.playWhenReady||preparingHandoff||!Regex("local-sha256:[a-f0-9]{64}").matches(expected)||state?.optBoolean("playing")!=true)return
  val current=p.currentMediaItem?.mediaId;val candidates=(0 until minOf(p.mediaItemCount,50)).map{p.getMediaItemAt(it).mediaId}.filter{it.startsWith("content:")}.distinct();if(candidates.isEmpty()){status.text="Importa prima il file originale nel player";return}
  preparingHandoff=true;prepareButton.isEnabled=false;status.text="Ricerca del file identico…"
  worker.execute{var found:String?=null;var remaining=536870912L;val deadline=android.os.SystemClock.elapsedRealtime()+20000L;try{for(id in candidates){if(remaining<=0||android.os.SystemClock.elapsedRealtime()>=deadline||Thread.currentThread().isInterrupted)break;try{val stream=contentResolver.openInputStream(Uri.parse(id))?:continue;val digest=MessageDigest.getInstance("SHA-256");var total=0L;var complete=true;stream.use{input->val buf=ByteArray(262144);while(true){if(remaining<=0||android.os.SystemClock.elapsedRealtime()>=deadline||Thread.currentThread().isInterrupted){complete=false;break};val n=input.read(buf,0,minOf(buf.size.toLong(),remaining).toInt());if(n<0)break;remaining-=n;total+=n;digest.update(buf,0,n)}};if(complete&&total>0&&"local-sha256:"+digest.digest().joinToString(""){b->"%02x".format(b.toInt() and 255)}==expected){found=id;break}}catch(_:Exception){}};val fresh=api(c.base,"devices",null,c.token).optJSONArray("devices")?:JSONArray();val remote=(0 until fresh.length()).map{fresh.getJSONObject(it)}.firstOrNull{it.optString("id")==target&&it.optBoolean("online")}?.optJSONObject("state");runOnUiThread{if(!active||cfg!=c||!allowRemote||MobilePrivacy.active||selected!=target||controller!==p||p.isPlaying||p.playWhenReady||p.currentMediaItem?.mediaId!=current||remote?.optString("mediaKey")!=expected||remote.optBoolean("playing")!=true){status.text="Preparazione annullata: stato cambiato";return@runOnUiThread};val index=(0 until p.mediaItemCount).firstOrNull{p.getMediaItemAt(it).mediaId==found};if(index==null){status.text="File identico non trovato entro il limite di ricerca. Importalo nel player.";return@runOnUiThread};p.pause();p.seekTo(index,0);p.prepare();status.text="File identico preparato in pausa. Avvia il trasferimento dal dispositivo di origine.";poll()}}catch(e:Exception){runOnUiThread{if(active&&cfg==c)status.text=e.message?:"Ricerca non riuscita"}}finally{runOnUiThread{preparingHandoff=false;if(::prepareButton.isInitialized)prepareButton.isEnabled=true}}}
 }
 private fun fingerprint(id:String?):String?{if(id==null)return null;if(fingerprintId==id)return fingerprintValue;fingerprintId=id;fingerprintValue=null;try{val uri=Uri.parse(id);if(uri.scheme!="content")return null;val digest=MessageDigest.getInstance("SHA-256");var total=0L;val input=contentResolver.openInputStream(uri)?:return null;input.use{val buffer=ByteArray(262144);while(true){if(Thread.currentThread().isInterrupted)return null;val n=it.read(buffer);if(n<0)break;total+=n;if(total>536870912L)return null;digest.update(buffer,0,n)}};if(total>0)fingerprintValue="local-sha256:"+digest.digest().joinToString(""){b->"%02x".format(b.toInt() and 255)}}catch(_:Exception){};return fingerprintValue}
 private fun localKey():String?=if(allowRemote&&!MobilePrivacy.active&&controller?.currentMediaItem?.mediaId==verifiedId)verifiedKey else null
 private var controller:MediaController?=null
 private var controllerFuture:ListenableFuture<MediaController>?=null
 private val received=LinkedHashMap<String,String>()
 private fun publishState():JSONObject{val p=controller;if(MobilePrivacy.active||!allowRemote||p==null||p.currentMediaItem==null)return JSONObject().put("unavailable",true);val duration=(p.duration.coerceIn(0L,86400000L)/1000.0);return JSONObject().put("title",p.mediaMetadata.title?.toString()?:"Brano locale").put("artist",p.mediaMetadata.artist?.toString()?:"").put("source","Auralith Android").put("playing",p.isPlaying).put("position",(p.currentPosition.coerceIn(0L,86400000L)/1000.0).coerceAtMost(duration)).put("duration",duration).put("volume",p.volume.toDouble().coerceIn(0.0,1.0))}
 private fun executeRemote(cmd:JSONObject):String{val id=cmd.optString("id");received[id]?.let{return it};val p=controller;var result="rejected";if(active&&allowRemote&&!MobilePrivacy.active&&p!=null&&p.currentMediaItem!=null){try{val expected=cmd.optString("expectedKey","");if(expected.isNotEmpty()&&(expected!=localKey()||cmd.optString("action")=="seek"&&p.isPlaying))throw IllegalStateException();when(cmd.optString("action")){"play"->p.play();"pause"->p.pause();"next"->{if(!p.hasNextMediaItem())throw IllegalStateException();p.seekToNextMediaItem()};"previous"->{if(!p.hasPreviousMediaItem())throw IllegalStateException();p.seekToPreviousMediaItem()};"seek"->p.seekTo((cmd.getDouble("value").coerceIn(0.0,p.duration.coerceAtLeast(0L)/1000.0)*1000).toLong());"volume"->p.volume=cmd.getDouble("value").coerceIn(0.0,1.0).toFloat();else->throw IllegalStateException()};result="forwarded"}catch(_:Exception){}};received[id]=result;if(received.size>256)received.remove(received.keys.first());return result}
 private var busy=false
 private var dragging=false
 private var volumeDragging=false
 private lateinit var root:LinearLayout
 private lateinit var status:TextView
 private lateinit var deviceRows:LinearLayout
 private lateinit var titleView:TextView
 private lateinit var artist:TextView
 private lateinit var play:Button
 private lateinit var seek:SeekBar
 private lateinit var volume:SeekBar
 private lateinit var player:LinearLayout
 private lateinit var libraryRows:LinearLayout
 private var libraryBusy=false
 private var libraryEpoch=0L
 private var librarySnapshot:JSONObject?=null
 private val tick=object:Runnable{override fun run(){if(active){poll();handler.postDelayed(this,2500)}}}
 private fun dp(v:Int)=(v*resources.displayMetrics.density).toInt()
 private fun text(s:String,size:Float,bold:Boolean=false)=TextView(this).apply{this.text=s;textSize=size;setTextColor(Color.WHITE);if(bold)setTypeface(null,Typeface.BOLD)}
 private fun button(s:String,fn:()->Unit)=Button(this).apply{this.text=s;isAllCaps=false;setOnClickListener{fn()}}
 private fun field(hint:String,value:String="")=EditText(this).apply{this.hint=hint;setText(value);setSingleLine(true);setTextColor(Color.WHITE);setHintTextColor(Color.LTGRAY)}
 private fun panel()=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;setPadding(dp(16),dp(16),dp(16),dp(16));background=GradientDrawable().apply{setColor(Color.rgb(38,36,55));cornerRadius=dp(22).toFloat();setStroke(dp(1),Color.rgb(80,73,109))}}
 private val prefs get()=getSharedPreferences("connect-secure",MODE_PRIVATE)
 private fun key():SecretKey{
  val store=KeyStore.getInstance("AndroidKeyStore").apply{load(null)}
  (store.getKey("auralith-connect-v1",null) as? SecretKey)?.let{return it}
  return KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore").run{init(KeyGenParameterSpec.Builder("auralith-connect-v1",KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());generateKey()}
 }
 private fun save(c:Config){val cipher=Cipher.getInstance("AES/GCM/NoPadding");cipher.init(Cipher.ENCRYPT_MODE,key());val raw=JSONObject().put("base",c.base).put("deviceId",c.deviceId).put("token",c.token).toString().toByteArray(Charsets.UTF_8);val data=cipher.doFinal(raw);if(!prefs.edit().putString("iv",Base64.encodeToString(cipher.iv,Base64.NO_WRAP)).putString("data",Base64.encodeToString(data,Base64.NO_WRAP)).commit())throw IllegalStateException("Salvataggio associazione non riuscito")}
 private fun load():Config?{return try{val iv=prefs.getString("iv",null)?:return null;val raw=prefs.getString("data",null)?:return null;val cipher=Cipher.getInstance("AES/GCM/NoPadding");cipher.init(Cipher.DECRYPT_MODE,key(),GCMParameterSpec(128,Base64.decode(iv,Base64.NO_WRAP)));val j=JSONObject(String(cipher.doFinal(Base64.decode(raw,Base64.NO_WRAP)),Charsets.UTF_8));Config(j.getString("base"),j.getString("deviceId"),j.getString("token"))}catch(e:Exception){null}}
 private fun base(value:String):String{val u=URI(value.trim());require(u.scheme.equals("https",true)&&!u.host.isNullOrBlank()&&u.rawUserInfo==null&&u.rawQuery==null&&u.rawFragment==null&&(u.rawPath.isNullOrEmpty()||u.rawPath=="/")){"Inserisci un indirizzo HTTPS valido"};return URI("https",null,u.host,u.port,null,null,null).toASCIIString()}
 private class RelayHttpError(val code:Int,message:String):Exception(message)
 private fun api(origin:String,route:String,body:JSONObject?=null,token:String?=null):JSONObject{
  val connection=URL(origin+"/api/"+route).openConnection() as HttpsURLConnection
  try{connection.connectTimeout=6000;connection.readTimeout=6000;connection.instanceFollowRedirects=false;connection.requestMethod=if(body==null)"GET" else "POST";connection.setRequestProperty("Accept","application/json");if(token!=null)connection.setRequestProperty("Authorization","Bearer "+token);if(body!=null){connection.doOutput=true;connection.setRequestProperty("Content-Type","application/json");connection.outputStream.use{it.write(body.toString().toByteArray(Charsets.UTF_8))}}
   val status=connection.responseCode;val stream=if(status in 200..299)connection.inputStream else connection.errorStream;val raw=stream?.bufferedReader()?.use{reader->val out=StringBuilder();val buf=CharArray(4096);while(true){val n=reader.read(buf);if(n<0)break;if(out.length+n>524288)throw IllegalStateException("Risposta troppo grande");out.append(buf,0,n)};out.toString()}?:"{}";val json=JSONObject(raw);if(status !in 200..299)throw RelayHttpError(status,json.optString("error","HTTP "+status));return json
  }finally{connection.disconnect()}
 }
 private fun runJob(task:()->Unit){if(!active)return;worker.execute{try{task()}catch(e:Exception){runOnUiThread{if(active)status.text=e.message?:"Connessione non riuscita"}}}}
 override fun onCreate(savedInstanceState:Bundle?){super.onCreate(savedInstanceState);cfg=load();val scroll=ScrollView(this).apply{setBackgroundColor(Color.rgb(18,18,29));isFillViewport=true};root=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;setPadding(dp(20),dp(28),dp(20),dp(32))};scroll.addView(root);setContentView(scroll);render()}
 override fun onStart(){super.onStart();active=true;render();val f=MediaController.Builder(this,SessionToken(this,ComponentName(this,PlaybackService::class.java))).buildAsync();controllerFuture=f;f.addListener({if(controllerFuture===f&&active){try{controller=f.get()}catch(_:Exception){}}},mainExecutor);handler.post(tick)}
 override fun onStop(){active=false;allowRemote=false;handler.removeCallbacks(tick);controllerFuture?.let{MediaController.releaseFuture(it)};controllerFuture=null;controller=null;val c=cfg;if(c!=null)worker.execute{try{api(c.base,"state",JSONObject().put("unavailable",true),c.token)}catch(_:Exception){}};super.onStop()}
 override fun onDestroy(){worker.shutdownNow();super.onDestroy()}
 private fun render(){
  libraryEpoch++;libraryBusy=false;librarySnapshot=null;root.removeAllViews();root.addView(button("‹ Player locale"){finish()});root.addView(text("Auralith Connect",28f,true));root.addView(text("Controllo remoto · Anteprima nativa",14f));status=text("",13f);root.addView(status)
  val c=cfg;if(c==null){val card=panel();val url=field("Indirizzo HTTPS del relay");val name=field("Nome dispositivo","Android");val code=field("Codice associazione");card.addView(text("Associa questo telefono",20f,true));card.addView(text("Genera un codice dal PC. Scade dopo due minuti.",13f));card.addView(url);card.addView(name);card.addView(code);val invite=field("Incolla link di invito HTTPS");card.addView(invite);card.addView(button("Usa link di invito"){try{val u=URI(invite.text.toString().trim());val fragment=u.rawFragment?:"";require(Regex("pair=[A-F0-9]{16}").matches(fragment)&&u.rawQuery==null&&u.rawUserInfo==null&&(u.rawPath.isNullOrEmpty()||u.rawPath=="/")&&u.scheme.equals("https",true)&&!u.host.isNullOrBlank());url.setText(base(URI("https",null,u.host,u.port,null,null,null).toASCIIString()));code.setText(fragment.substring(5));invite.setText("");status.text="Invito ricevuto: conferma Collega"}catch(_:Exception){status.text="Invito non valido"}});val join=button("Collega"){val raw=url.text.toString();val deviceName=name.text.toString();val pair=code.text.toString();runJob{val origin=base(raw);val d=api(origin,"pair",JSONObject().put("name",deviceName).put("code",pair));val next=Config(origin,d.getString("deviceId"),d.getString("token"));save(next);runOnUiThread{if(!isFinishing){cfg=next;render();poll()}}}};card.addView(join);root.addView(card);return}
  root.addView(text(c.base,12f));root.addView(Switch(this).apply{text="Consenti controllo del player Android (schermata aperta)";isChecked=allowRemote&&!MobilePrivacy.active;isEnabled=!MobilePrivacy.active;setOnCheckedChangeListener{_,checked->allowRemote=checked;poll()}});deviceRows=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL};root.addView(deviceRows)
  preferenceButton=button("Preferisci dispositivo"){val id=selected?:return@button;val target=if(preferred==id)null else id;runJob{val result=api(c.base,"device-priority",JSONObject().put("id",target?:JSONObject.NULL),c.token);runOnUiThread{if(active&&cfg==c){preferred=result.optString("preferredDevice").takeUnless{it.isBlank()||it=="null"};poll()}}}};preferenceButton.isEnabled=false;root.addView(preferenceButton)
  player=panel();titleView=text("Nessun dispositivo",22f,true);artist=text("",14f);player.addView(titleView);player.addView(artist);seek=SeekBar(this);player.addView(seek)
  val controls=LinearLayout(this).apply{gravity=Gravity.CENTER};controls.addView(button("◀◀"){command("previous")});play=button("Play"){command(if(state?.optBoolean("playing")==true)"pause" else "play")};controls.addView(play);controls.addView(button("▶▶"){command("next")});player.addView(controls)
  player.addView(text("Volume",14f));volume=SeekBar(this).apply{max=100};player.addView(volume);handoffButton=button("Trasferisci al dispositivo selezionato"){val c=cfg?:return@button;val target=selected?:return@button;android.app.AlertDialog.Builder(this).setMessage("Trasferire la riproduzione al dispositivo selezionato?").setNegativeButton("Annulla",null).setPositiveButton("Trasferisci"){_,_->runJob{api(c.base,"handoff",JSONObject().put("target",target),c.token);runOnUiThread{status.text="Trasferimento in corso…"}}}.show()};handoffButton.visibility=View.GONE;player.addView(handoffButton);prepareButton=button("Prepara lo stesso file su Android"){android.app.AlertDialog.Builder(this).setMessage("Cercare il file identico nei primi 50 brani della coda locale (massimo 512 MiB letti)? Nessun audio verrà caricato online.").setNegativeButton("Annulla",null).setPositiveButton("Cerca"){_,_->prepareMatchingFile()}.show()};prepareButton.visibility=View.GONE;player.addView(prepareButton);root.addView(player);player.visibility=View.GONE
  seek.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{override fun onProgressChanged(s:SeekBar?,p:Int,u:Boolean){};override fun onStartTrackingTouch(s:SeekBar?){dragging=true};override fun onStopTrackingTouch(s:SeekBar?){dragging=false;command("seek",(s?.progress?:0).toDouble())}})
  volume.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{override fun onProgressChanged(s:SeekBar?,p:Int,u:Boolean){};override fun onStartTrackingTouch(s:SeekBar?){volumeDragging=true};override fun onStopTrackingTouch(s:SeekBar?){volumeDragging=false;command("volume",(s?.progress?:0)/100.0)}})
  val library=panel();library.addView(text("Libreria condivisa",20f,true));library.addView(text("Playlist cloud modificabili. Solo metadati; nessuna modifica diretta ai provider.",13f));library.addView(button("Aggiorna libreria"){loadLibrary()});libraryRows=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL};library.addView(libraryRows);root.addView(library)
  val taste=panel();taste.addView(text("Cloud Taste DNA",20f,true));taste.addView(text("Artisti condivisi volontariamente. Nessuna cronologia trasferita.",13f));tasteLabel=text("Profilo non caricato",14f);taste.addView(tasteLabel);taste.addView(button("Carica profilo condiviso"){runJob{val d=api(c.base,"taste",null,c.token);val artists=d.optJSONArray("artists")?:JSONArray();val values=(0 until artists.length()).map{artists.optString(it)};runOnUiThread{if(active&&cfg==c)tasteLabel.text=if(values.isEmpty())"Nessun artista condiviso" else values.joinToString(" · ")}}});root.addView(taste)
  root.addView(button("Revoca associazione"){runJob{api(c.base,"revoke",JSONObject().put("id",c.deviceId),c.token);prefs.edit().clear().commit();runOnUiThread{cfg=null;selected=null;preferred=null;state=null;requested=null;allowRemote=false;received.clear();render()}}})
  root.addView(text("L’audio resta sul dispositivo remoto. Il player locale funziona indipendentemente.",12f))
 }
 private fun loadLibrary(){libraryRequest(null)}
 private fun libraryRequest(operation:JSONObject?){
  val c=cfg?:return;if(!active||libraryBusy)return
  libraryBusy=true;val epoch=++libraryEpoch
  worker.execute{
   var result:JSONObject?=null;var message="Libreria aggiornata"
   try{result=api(c.base,if(operation==null)"library" else "library/edit",operation,c.token);if(operation!=null)message="Modifica salvata nel cloud"}
   catch(e:Exception){message=e.message?:"Libreria non disponibile";if(e is RelayHttpError&&e.code==409){try{result=api(c.base,"library",null,c.token);message="Modifica non applicata: libreria aggiornata. Controlla e riprova."}catch(_:Exception){}}}
   runOnUiThread{if(epoch==libraryEpoch){libraryBusy=false;if(active&&cfg==c&&::libraryRows.isInitialized){result?.let{librarySnapshot=it};drawLibrary();android.widget.Toast.makeText(this,message,android.widget.Toast.LENGTH_LONG).show()}}}
  }
 }
 private fun editLibrary(revision:Long,action:String,id:String?=null,extra:JSONObject=JSONObject()){
  if(libraryBusy||!active||librarySnapshot?.optLong("revision",-1)!=revision)return
  extra.put("revision",revision).put("action",action);if(id!=null)extra.put("id",id);libraryRequest(extra)
 }
 private fun playlistName(initial:String,submit:(String)->Unit){
  val input=EditText(this).apply{setSingleLine(true);setText(initial);filters=arrayOf(android.text.InputFilter.LengthFilter(100))}
  android.app.AlertDialog.Builder(this).setTitle("Nome playlist cloud").setView(input).setNegativeButton("Annulla",null).setPositiveButton("Salva"){_,_->val name=input.text.toString().trim();if(name.isNotEmpty())submit(name)}.show()
 }
 private fun drawLibrary(){
  val lib=librarySnapshot?:return;val revision=lib.optLong("revision",-1);if(revision<0)return
  val rawItems=lib.optJSONArray("items")?:JSONArray();val rawPlaylists=lib.optJSONArray("playlists")?:JSONArray()
  val items=(0 until rawItems.length()).map{rawItems.getJSONObject(it)}
  val index=items.associateBy{it.optString("provider")+":"+it.optString("id")}
  fun label(x:JSONObject)=x.optString("title")+" · "+x.optString("artist")
  libraryRows.removeAllViews();libraryRows.addView(text("${items.size} brani · ${rawPlaylists.length()} playlist · rev. $revision",13f))
  libraryRows.addView(button("Crea playlist"){playlistName(""){name->editLibrary(revision,"create",extra=JSONObject().put("name",name))}})
  for(i in 0 until rawPlaylists.length()){
   val p=rawPlaylists.getJSONObject(i);val id=p.getString("id");val name=p.getString("name");val rawKeys=p.optJSONArray("tracks")?:JSONArray();val keys=(0 until rawKeys.length()).map{rawKeys.getString(it)}
   val content=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;visibility=View.GONE}
   libraryRows.addView(button("$name (${keys.size})"){content.visibility=if(content.visibility==View.VISIBLE)View.GONE else View.VISIBLE})
   content.addView(button("Rinomina"){playlistName(name){next->editLibrary(revision,"rename",id,JSONObject().put("name",next))}})
   content.addView(button("Elimina playlist"){android.app.AlertDialog.Builder(this).setMessage("Eliminare questa playlist cloud? I brani restano nella libreria.").setNegativeButton("Annulla",null).setPositiveButton("Elimina"){_,_->editLibrary(revision,"delete",id)}.show()})
   val choices=items.filter{(it.optString("provider")+":"+it.optString("id")) !in keys}
   content.addView(button("Aggiungi brano"){if(choices.isNotEmpty()){android.app.AlertDialog.Builder(this).setTitle("Scegli brano condiviso").setItems(choices.map{label(it)}.toTypedArray()){_,n->val x=choices[n];editLibrary(revision,"add",id,JSONObject().put("track",x.optString("provider")+":"+x.optString("id")))}.show()}}.apply{isEnabled=choices.isNotEmpty()})
   keys.forEachIndexed{k,key->val x=index[key]?:return@forEachIndexed
    content.addView(text(label(x),14f))
    content.addView(button("Gestisci brano"){val actions=mutableListOf("Rimuovi dalla playlist");if(k>0)actions.add("Sposta su");if(k<keys.lastIndex)actions.add("Sposta giù");android.app.AlertDialog.Builder(this).setTitle(label(x)).setItems(actions.toTypedArray()){_,n->val extra=JSONObject().put("index",k).put("track",key);when(actions[n]){"Sposta su"->editLibrary(revision,"move",id,extra.put("to",k-1));"Sposta giù"->editLibrary(revision,"move",id,extra.put("to",k+1));else->editLibrary(revision,"remove",id,extra)}}.show()})
   }
   libraryRows.addView(content)
  }
  for(x in items)libraryRows.addView(text(label(x),14f))
 }
 private fun poll(){val c=cfg?:return;if(busy||!active||preparingHandoff)return;busy=true;val local=publishState();val localId=if(allowRemote&&!MobilePrivacy.active)controller?.currentMediaItem?.mediaId else null;worker.execute{try{val key=fingerprint(localId);if(key!=null)local.put("mediaKey",key);api(c.base,"state",if(MobilePrivacy.active)JSONObject().put("unavailable",true) else local,c.token);val batch=api(c.base,"commands",null,c.token).optJSONArray("commands")?:JSONArray();val d=api(c.base,"devices",null,c.token);runOnUiThread{if(active&&cfg==c){verifiedId=localId;verifiedKey=key;for(i in 0 until batch.length()){val command=batch.getJSONObject(i);val outcome=executeRemote(command);worker.execute{try{api(c.base,"ack",JSONObject().put("id",command.getString("id")).put("status",outcome),c.token)}catch(_:Exception){}}};draw(d);val r=d.optJSONArray("results")?:JSONArray();var confirmed=false;for(i in 0 until r.length()){val result=r.getJSONObject(i);if(result.optString("id")==requested){status.text=if(result.optString("status")=="forwarded")"Comando inoltrato al player" else "Comando rifiutato";requested=null;confirmed=true;break}};val transfer=d.optJSONObject("handoff");if(transfer!=null&&(transfer.optString("source")==c.deviceId||transfer.optString("target")==c.deviceId)){status.text=when(transfer.optString("status")){"complete"->"Trasferimento confermato";"failed"->"Trasferimento non completato: "+transfer.optString("reason");else->"Trasferimento in corso…"}}else if(!confirmed&&requested==null)status.text="Connesso"}}}catch(e:Exception){runOnUiThread{if(active&&cfg==c)status.text=e.message?:"Relay non raggiungibile"}}finally{runOnUiThread{busy=false}}}}
 private fun draw(data:JSONObject){if(!::deviceRows.isInitialized)return;val devices=data.optJSONArray("devices")?:JSONArray();val list=(0 until devices.length()).map{devices.getJSONObject(it)}.filter{it.optString("id")!=cfg?.deviceId};preferred=data.optString("preferredDevice").takeUnless{it.isBlank()||it=="null"};val online=list.filter{it.optBoolean("online")&&it.optJSONObject("state")!=null};if(online.none{it.optString("id")==selected})selected=(online.firstOrNull{it.optString("id")==preferred}?:online.firstOrNull())?.optString("id");preferenceButton.isEnabled=selected!=null;preferenceButton.text=if(selected!=null&&selected==preferred)"Rimuovi priorità" else "Preferisci dispositivo";deviceRows.removeAllViews();for(d in list.sortedByDescending{it.optString("id")==preferred}){val id=d.optString("id");val b=button((if(id==selected)"● " else "")+d.optString("name")+(if(id==preferred)" · Preferito" else "")+" · "+if(d.optBoolean("online"))"Online" else "Offline"){selected=id;draw(data)};b.isEnabled=online.any{it.optString("id")==id};deviceRows.addView(b)};state=online.firstOrNull{it.optString("id")==selected}?.optJSONObject("state");val s=state;player.visibility=if(s==null)View.GONE else View.VISIBLE;if(s==null)return;titleView.text=s.optString("title","Nessun brano");artist.text=s.optString("artist");play.text=if(s.optBoolean("playing"))"Pausa" else "Play";seek.max=s.optDouble("duration",0.0).coerceIn(0.0,86400.0).toInt();if(!dragging)seek.progress=s.optDouble("position",0.0).toInt().coerceIn(0,seek.max);volume.isEnabled=!s.isNull("volume");if(!volumeDragging&&volume.isEnabled)volume.progress=(s.optDouble("volume",0.0)*100).toInt().coerceIn(0,100);handoffButton.visibility=if(controller?.isPlaying==true&&localKey()!=null&&localKey()==s.optString("mediaKey")&&!s.optBoolean("playing"))View.VISIBLE else View.GONE;prepareButton.visibility=if(allowRemote&&controller?.isPlaying==false&&controller?.playWhenReady==false&&s.optBoolean("playing")&&Regex("local-sha256:[a-f0-9]{64}").matches(s.optString("mediaKey"))&&localKey()!=s.optString("mediaKey"))View.VISIBLE else View.GONE;prepareButton.isEnabled=!preparingHandoff}
 private fun command(action:String,value:Double?=null){val c=cfg?:return;val target=selected?:return;runJob{val b=JSONObject().put("target",target).put("action",action);if(value!=null)b.put("value",value);val result=api(c.base,"command",b,c.token);runOnUiThread{if(active&&cfg==c){requested=result.getString("id");status.text="In attesa di conferma…"}}}}
}

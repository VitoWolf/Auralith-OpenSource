'use strict';
function validSource(raw){if(typeof raw!=="string"||raw.length>4096)return null;try{const u=new URL(raw.trim());return u.protocol==="https:"&&u.hostname&&!u.username&&!u.password&&!u.hash?u.href:null}catch{return null}}
function parseCatalog(raw,validate=validSource){
 if(typeof raw!=="string"||new TextEncoder().encode(raw).length>1048576)throw Error("Catalogo troppo grande");
 const root=JSON.parse(raw);
 if(!root||root.format!=="auralith-authorized-catalog-v1"||!Array.isArray(root.tracks)||root.tracks.length<1||root.tracks.length>500)throw Error("Formato catalogo non valido");
 const ids=new Set();
 function text(v,max,required=true){if(v===undefined&&!required)return "";if(typeof v!=="string")throw Error("Metadati non validi");const s=v.trim();if(s.length>max||/[\u0000-\u001f\u007f-\u009f]/.test(s)||(required&&!s))throw Error("Metadati non validi");return s}
 return root.tracks.map(t=>{if(!t||typeof t!=="object"||Array.isArray(t))throw Error("Brano non valido");const id=text(t.id,80);if(!/^[A-Za-z0-9._-]{1,80}$/.test(id)||ids.has(id))throw Error("ID non valido o duplicato");ids.add(id);const url=validate(text(t.url,4096));if(!url)throw Error("URL HTTPS non valido");return {catalogId:id,title:text(t.title,200),artist:text(t.artist,200),album:text(t.album,200,false),url,kind:"catalog"}})
}
function searchCatalog(items,query){const terms=String(query).toLowerCase().trim().split(/\s+/).filter(Boolean);return items.filter(t=>{const label=(t.title+" "+t.artist+" "+t.album).toLowerCase();return terms.every(term=>label.includes(term))})}
class SleepTimer{
 constructor(now=Date.now){this.now=now;this.deadline=null}
 set(minutes){if(![15,30,45,60,90].includes(minutes))return false;this.deadline=this.now()+minutes*60000;return true}
 cancel(){this.deadline=null}
 remaining(){return this.deadline===null?null:Math.max(0,Math.ceil((this.deadline-this.now())/1000))}
 consume(){if(this.remaining()!==0)return false;this.cancel();return true}
}
class Queue{
 constructor(limit=200,random=Math.random){this.limit=limit;this.random=random;this.items=[];this.index=-1;this.sequence=0;this.repeat="off";this.shuffle=false;this.visited=new Set();this.history=[]}
 get current(){return this.items[this.index]||null}
 add(item){if(this.items.length>=this.limit)return null;const t={...item,id:++this.sequence};this.items.push(t);return t}
 select(id){const i=this.items.findIndex(t=>t.id===id);if(i<0)return null;if(this.current&&this.current.id!==id){this.history.push(this.current.id);if(this.history.length>this.limit)this.history.shift()}this.index=i;this.visited.add(id);return this.current}
 next(auto=false){if(!this.items.length)return null;if(!this.current)return this.select(this.items[0].id);if(auto&&this.repeat==="one")return this.current;if(this.shuffle&&this.items.length>1){let available=this.items.filter(t=>!this.visited.has(t.id));if(!available.length){if(this.repeat!=="all")return null;this.visited=new Set([this.current.id]);available=this.items.filter(t=>!this.visited.has(t.id))}return this.select(available[Math.floor(this.random()*available.length)].id)}if(this.index+1<this.items.length)return this.select(this.items[this.index+1].id);return this.repeat==="all"?this.select(this.items[0].id):null}
 previous(){if(this.shuffle){while(this.history.length){const id=this.history.pop();const i=this.items.findIndex(t=>t.id===id);if(i>=0&&i!==this.index){this.index=i;return this.current}}return null}if(this.index<=0)return null;return this.items[--this.index]}
 remove(id){const i=this.items.findIndex(t=>t.id===id);if(i<0)return null;const current=i===this.index;const [track]=this.items.splice(i,1);if(current)this.index=-1;else if(i<this.index)this.index--;this.visited.delete(id);this.history=this.history.filter(x=>x!==id);return {track,current}}
 clear(){const old=this.items;this.items=[];this.index=-1;this.visited.clear();this.history=[];return old}
}
const OFFLINE_LIMIT=64*1024*1024,OFFLINE_TOTAL=256*1024*1024,OFFLINE_COUNT=50;
function audioType(raw){const mime=String(raw||"").toLowerCase().split(";")[0].trim();return /^(audio\/(mpeg|mp3|mp4|x-m4a|aac|aacp|flac|x-flac|wav|x-wav|wave|ogg|opus|aiff|x-aiff|alac|caf)|application\/ogg)$/.test(mime)?mime:null}
async function boundedAudio(response,progress=()=>{}){
 if(!response.ok||response.redirected)throw Error("Sorgente non disponibile");
 const mime=audioType(response.headers.get("content-type"));
 if(!mime||!response.body)throw Error("La sorgente non offre un file audio");
 const raw=response.headers.get("content-length"),expected=raw===null?null:Number(raw);
 if(expected!==null&&(!Number.isSafeInteger(expected)||expected<1||expected>OFFLINE_LIMIT))throw Error("File troppo grande o non valido");
 const reader=response.body.getReader(),chunks=[];let total=0;
 try{for(;;){const {done,value}=await reader.read();if(done)break;total+=value.byteLength;if(total>OFFLINE_LIMIT)throw Error("File troppo grande");chunks.push(value);progress(total,expected)}}
 catch(e){await reader.cancel().catch(()=>{});throw e}finally{reader.releaseLock()}
 if(!total||(expected!==null&&total!==expected))throw Error("Download incompleto");
 return new Blob(chunks,{type:mime});
}
function offlineCapacity(entries,size){return Number.isSafeInteger(size)&&size>0&&size<=OFFLINE_LIMIT&&entries.length<OFFLINE_COUNT&&entries.reduce((sum,t)=>sum+t.size,0)+size<=OFFLINE_TOTAL}
function openOffline(){
 return new Promise((resolve,reject)=>{
  const request=indexedDB.open("auralith-offline-v1",1);
  request.onupgradeneeded=()=>{request.result.createObjectStore("meta",{keyPath:"id"});request.result.createObjectStore("audio")};
  request.onsuccess=()=>{request.result.onversionchange=()=>request.result.close();resolve(request.result)};
  request.onerror=()=>reject(Error("Archivio offline non disponibile"));
  request.onblocked=()=>reject(Error("Chiudi le altre finestre di Auralith"));
 });
}
function idbRead(db,store,key){return new Promise((resolve,reject)=>{const s=db.transaction(store,"readonly").objectStore(store),r=key===undefined?s.getAll():s.get(key);r.onsuccess=()=>resolve(r.result);r.onerror=()=>reject(Error("Lettura archivio non riuscita"))})}
function storeOffline(db,metadata,blob){
 return new Promise((resolve,reject)=>{
  const tx=db.transaction(["meta","audio"],"readwrite"),meta=tx.objectStore("meta"),r=meta.getAll();let failure="Salvataggio offline non riuscito";
  tx.oncomplete=()=>resolve();tx.onabort=()=>reject(Error(failure));tx.onerror=()=>{};
  r.onsuccess=()=>{if(!offlineCapacity(r.result,blob.size)){failure="Archivio pieno: massimo 50 brani e 256 MiB";tx.abort();return}
   meta.add({id:metadata.id,title:metadata.title,artist:metadata.artist||"",album:metadata.album||"",size:blob.size,added:Date.now()});tx.objectStore("audio").add(blob,metadata.id)};
 });
}
function removeOffline(db,id){return new Promise((resolve,reject)=>{const tx=db.transaction(["meta","audio"],"readwrite");tx.oncomplete=resolve;tx.onabort=()=>reject(Error("Rimozione non riuscita"));tx.objectStore("meta").delete(id);tx.objectStore("audio").delete(id)})}
function probeAudio(blob){
 return new Promise((resolve,reject)=>{
  const audio=new Audio(),url=URL.createObjectURL(blob);let finished=false;
  const finish=ok=>{if(finished)return;finished=true;clearTimeout(timer);audio.onloadedmetadata=audio.onerror=null;audio.removeAttribute("src");audio.load();URL.revokeObjectURL(url);ok?resolve():reject(Error("Formato audio non riproducibile con questo player"))};
  const timer=setTimeout(()=>finish(false),15000);audio.preload="metadata";audio.onloadedmetadata=()=>finish(Number.isFinite(audio.duration)&&audio.duration>0);audio.onerror=()=>finish(false);audio.src=url;
 });
}
function browser(){
 const $=id=>document.getElementById(id),a=$("audio"),q=new Queue();let generation=0,metadataId=null,catalog=[],catalogGeneration=0;const sleep=new SleepTimer();
 const say=s=>$("local-status").textContent=s;
 const release=t=>{if(t.kind==="file"||t.kind==="offline")URL.revokeObjectURL(t.url)};
 let offlineDb=null,offlineBusy=false,offlineAbort=null;
 const offlineSay=s=> $("offline-status").textContent=s;
 async function renderOffline(){
  if(!offlineDb)return;
  try{
   const entries=(await idbRead(offlineDb,"meta")).sort((a,b)=>b.added-a.added),root=$("offline-list");root.replaceChildren();
   $("offline-size").textContent=entries.length+" / "+OFFLINE_COUNT+" brani · "+(entries.reduce((n,t)=>n+t.size,0)/1048576).toFixed(1)+" / 256 MiB";
   for(const t of entries){
    const row=document.createElement("li"),pick=document.createElement("button"),del=document.createElement("button");
    pick.className="track";pick.textContent=t.title+(t.artist?" · "+t.artist:"");
    pick.onclick=async()=>{try{if(q.items.length>=q.limit)throw Error("Coda piena");const blob=await idbRead(offlineDb,"audio",t.id);if(!(blob instanceof Blob)||blob.size!==t.size)throw Error("File offline non disponibile");const url=URL.createObjectURL(blob),added=q.add({kind:"offline",title:t.title,artist:t.artist,album:t.album,url});if(!added){URL.revokeObjectURL(url);throw Error("Coda piena")}load(q.select(added.id),true)}catch(e){offlineSay(e.message)}};
    del.className="remove";del.textContent="×";del.setAttribute("aria-label","Elimina file offline "+t.title);
    del.onclick=async()=>{if(!window.confirm("Rimuovere il file dall'archivio offline?"))return;try{await removeOffline(offlineDb,t.id);await renderOffline();offlineSay("File rimosso; eventuali copie già in coda restano fino alla chiusura")}catch(e){offlineSay(e.message)}};
    row.append(pick,del);root.append(row);
   }
  }catch{offlineSay("Archivio offline non leggibile")}
 }
 async function saveOffline(t,file){
  if(!offlineDb||offlineBusy)return;
  if(!file&&!window.confirm("Scarica il file originale soltanto se sei autorizzato a conservarne una copia. Continuare?"))return;
  offlineBusy=true;const abort=new AbortController();offlineAbort=abort;$("offline-cancel").disabled=false;$("offline-import").disabled=true;
  try{
   offlineSay("Preparazione file offline…");
   const blob=file||await boundedAudio(await fetch(t.url,{signal:abort.signal,credentials:"omit",redirect:"error",cache:"no-store",referrerPolicy:"no-referrer"}),(n,total)=>offlineSay((n/1048576).toFixed(1)+" MiB"+(total?" / "+(total/1048576).toFixed(1)+" MiB":"")));
   if(blob.size<1||blob.size>OFFLINE_LIMIT)throw Error("File oltre il limite di 64 MiB");
   await probeAudio(blob);
   if(abort.signal.aborted)throw Error("Download annullato");
   const id=typeof crypto.randomUUID==="function"?crypto.randomUUID():Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,"0")).join("");
   await storeOffline(offlineDb,{id,title:t.title,artist:t.artist,album:t.album},blob);
   await renderOffline();offlineSay("Brano disponibile offline");
  }catch(e){offlineSay(abort.signal.aborted?"Operazione annullata":e instanceof TypeError?"Download non consentito dalla sorgente (CORS, HTTPS o rete)":e.message)}
  finally{offlineBusy=false;offlineAbort=null;$("offline-cancel").disabled=true;$("offline-import").disabled=false}
 }
 $("offline-cancel").onclick=()=>offlineAbort?.abort();
 $("offline-import").onchange=e=>{const file=e.target.files?.[0];e.target.value="";if(file)void saveOffline({title:file.name.slice(0,200)},file)};
 openOffline().then(db=>{offlineDb=db;$("offline-import").disabled=false;offlineSay("Archivio su questo dispositivo");void renderOffline();catalogResults()}).catch(()=>offlineSay("Archivio offline non disponibile in questo browser"));

 function media(){try{const m=navigator.mediaSession;if(!m)return;const t=q.current;if((t?.id??null)!==metadataId){metadataId=t?.id??null;m.metadata=t&&typeof MediaMetadata!=="undefined"?new MediaMetadata({title:t.title,artist:t.artist||(t.kind==="file"?"File locale":"Sorgente autorizzata"),album:t.album||""}):null}m.playbackState=!t?"none":a.paused?"paused":"playing";if(t&&Number.isFinite(a.duration)&&a.duration>0&&Number.isFinite(a.currentTime))m.setPositionState({duration:a.duration,playbackRate:a.playbackRate,position:Math.max(0,Math.min(a.currentTime,a.duration))});else m.setPositionState?.()}catch{}}
 function controls(){$("current").textContent=q.current?.title||"Nessun brano selezionato";$("current-artist").textContent=q.current?.artist||"";$("toggle").textContent=a.paused?"Riproduci":"Pausa";$("toggle").disabled=!q.items.length;$("previous").disabled=!q.current;$("next").disabled=!q.current;media()}
 function stop(){generation++;a.pause();a.removeAttribute("src");a.load()}
 async function play(){if(!q.current)return;const g=generation;try{await a.play();if(g===generation)say("In riproduzione")}catch(e){if(g===generation)say(e.name==="NotAllowedError"?"Premi Riproduci per avviare l’audio.":"Audio non disponibile: verifica formato e connessione.")}finally{if(g===generation)controls()}}
 function load(t,auto=false){if(!t)return;generation++;a.pause();a.src=t.url;a.load();say("Pronto");render();if(auto)void play()}
 function toggle(){if(!q.current){load(q.next(),true);return}if(a.paused)void play();else a.pause()}
 function next(auto=false){const t=q.next(auto);if(t)load(t,true);else{say("Fine della coda");controls()}}
 function previous(){if(a.currentTime>3){a.currentTime=0;return}const t=q.previous();if(t)load(t,true);else if(q.current)a.currentTime=0}
 function render(){const root=$("queue");root.replaceChildren();for(const t of q.items){const row=document.createElement("li"),pick=document.createElement("button"),del=document.createElement("button");pick.textContent=t.title+(t.artist?" · "+t.artist:"");pick.className="track";pick.classList.toggle("active",t.id===q.current?.id);if(t.id===q.current?.id)pick.setAttribute("aria-current","true");pick.onclick=()=>load(q.select(t.id),true);del.textContent="×";del.className="remove";del.setAttribute("aria-label","Rimuovi "+t.title);del.onclick=()=>{const r=q.remove(t.id);if(!r)return;if(r.current)stop();release(r.track);render()};row.append(pick,del);root.append(row)}$("count").textContent=q.items.length+" / "+q.limit;$("catalog-add").disabled=!catalog.length||!searchCatalog(catalog,$("catalog-query").value).length||q.items.length+searchCatalog(catalog,$("catalog-query").value).length>q.limit;$("shuffle").setAttribute("aria-pressed",String(q.shuffle));$("repeat").textContent="Ripeti: "+({off:"No",one:"Uno",all:"Tutti"}[q.repeat]);$("repeat").setAttribute("aria-pressed",String(q.repeat!=="off"));controls()}
 $("files").onchange=e=>{let n=0;for(const f of e.target.files||[]){if(q.items.length>=q.limit)break;if(!f.size||!(f.type.startsWith("audio/")||/\.(mp3|m4a|aac|wav|flac|ogg|opus|aiff|alac|wma)$/i.test(f.name)))continue;const url=URL.createObjectURL(f);if(q.add({kind:"file",title:f.name,url}))n++;else URL.revokeObjectURL(url)}e.target.value="";if(!q.current&&q.items.length)load(q.next());say(n?n+" file aggiunti":"Nessun file aggiunto (formato o limite coda)");render()};
 $("stream-form").onsubmit=e=>{e.preventDefault();const url=validSource($("stream-url").value);if(!url){say("Inserisci un URL HTTPS diretto, senza credenziali o frammenti.");return}if(!q.add({kind:"stream",title:$("stream-title").value.trim().slice(0,160)||"Sorgente audio",url})){say("Coda piena");return}$("stream-url").value=$("stream-title").value="";if(!q.current)load(q.next());say("Sorgente aggiunta");render()};
 function catalogResults(){const matches=searchCatalog(catalog,$("catalog-query").value);const root=$("catalog-results");root.replaceChildren();$("catalog-count").textContent=matches.length+" / "+catalog.length+" brani";$("catalog-add").disabled=!matches.length||q.items.length+matches.length>q.limit;for(const t of matches){const row=document.createElement("li"),button=document.createElement("button");button.className="track";button.textContent=t.title+" · "+t.artist+(t.album?" · "+t.album:"");button.onclick=()=>{const added=q.add(t);if(!added){say("Coda piena");return}load(q.select(added.id),true);catalogResults()};const save=document.createElement("button");save.className="remove";save.textContent="↓";save.disabled=!offlineDb;save.setAttribute("aria-label","Salva offline "+t.title);save.onclick=()=>void saveOffline(t,null);row.append(button,save);root.append(row)}}
 $("catalog-file").onchange=async e=>{const f=e.target.files?.[0],token=++catalogGeneration;e.target.value="";if(!f)return;try{if(f.size>1048576)throw Error("Catalogo troppo grande");const next=parseCatalog(await f.text());if(token!==catalogGeneration)return;catalog=next;$("catalog-query").value="";catalogResults();say("Catalogo importato: "+catalog.length+" brani")}catch(err){if(token===catalogGeneration)say("Importazione non riuscita: "+(err instanceof SyntaxError?"JSON non valido":err.message))}};
 $("catalog-query").oninput=catalogResults;
 $("catalog-add").onclick=()=>{const matches=searchCatalog(catalog,$("catalog-query").value);if(!matches.length||q.items.length+matches.length>q.limit){say("Riduci la selezione: coda massima "+q.limit+" brani");return}for(const t of matches)q.add(t);if(!q.current)load(q.next());render();say(matches.length+" brani aggiunti alla coda")};
 $("catalog-clear").onclick=()=>{catalogGeneration++;catalog=[];$("catalog-query").value="";catalogResults();say("Catalogo rimosso; i brani già accodati restano nella coda")};
 function tickSleep(){if(sleep.consume()){a.pause();say("Timer scaduto: riproduzione in pausa")}const seconds=sleep.remaining();$("sleep-status").textContent=seconds===null?"Timer disattivato":Math.floor(seconds/60)+":"+String(seconds%60).padStart(2,"0");$("sleep-cancel").disabled=seconds===null}
 $("sleep-start").onclick=()=>{if(sleep.set(Number($("sleep-minutes").value))){tickSleep();say("Timer di spegnimento attivo")}};
 $("sleep-cancel").onclick=()=>{sleep.cancel();tickSleep();say("Timer annullato")};
 setInterval(tickSleep,1000);document.addEventListener("visibilitychange",tickSleep);a.addEventListener("timeupdate",tickSleep);a.addEventListener("play",tickSleep);tickSleep();catalogResults();
 $("toggle").onclick=toggle;$("next").onclick=()=>next();$("previous").onclick=previous;
 $("shuffle").onclick=()=>{q.shuffle=!q.shuffle;q.visited=new Set(q.current?[q.current.id]:[]);q.history=[];render()};
 $("repeat").onclick=()=>{q.repeat={off:"all",all:"one",one:"off"}[q.repeat];render()};
 $("clear").onclick=()=>{stop();for(const t of q.clear())release(t);say("Coda svuotata");render()};
 a.addEventListener("ended",()=>{if(q.current)next(true)});a.addEventListener("error",()=>{if(q.current&&a.error)say("Audio non riproducibile con questo browser o sorgente.")});
 for(const type of ["play","pause","loadedmetadata","durationchange","seeked"])a.addEventListener(type,controls);
 a.addEventListener("timeupdate",media);
 try{const m=navigator.mediaSession;if(m)for(const [action,handler] of Object.entries({play:()=>{if(q.current)void play();else load(q.next(),true)},pause:()=>a.pause(),previoustrack:previous,nexttrack:()=>next(),seekto:d=>{if(Number.isFinite(d.seekTime)&&Number.isFinite(a.duration))a.currentTime=Math.max(0,Math.min(d.seekTime,a.duration))}})){try{m.setActionHandler(action,handler)}catch{}}}catch{}
 window.addEventListener("pagehide",e=>{if(e.persisted)return;offlineAbort?.abort();stop();sleep.cancel();catalogGeneration++;catalog=[];for(const t of q.clear())release(t);media()});
 if(document.documentElement.dataset.desktop!=="true"&&"serviceWorker"in navigator)navigator.serviceWorker.register("/sw.js").catch(()=>{});
 render();
}
if(typeof module!=='undefined'&&module.exports)module.exports={Queue,validSource,parseCatalog,searchCatalog,SleepTimer,audioType,boundedAudio,offlineCapacity,OFFLINE_LIMIT,OFFLINE_TOTAL,OFFLINE_COUNT};
if(typeof document!=='undefined')browser();

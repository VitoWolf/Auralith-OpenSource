/* Signature intelligence: rank genuine catalog tracks without fabricated metadata. */
(function(global){
'use strict';
const normalize=s=>String(s||'').normalize('NFKC').trim().toLowerCase();
const key=x=>normalize(x.artist||x.subtitle)+'|'+normalize(x.title);
const id=x=>x.id||x.videoId;
const hash=s=>{let h=2166136261;for(const c of String(s)){h^=c.charCodeAt(0);h=Math.imul(h,16777619)}return h>>>0};
function listeningDNA(history,now=Date.now()){
 const counts=new Map();let total=0;
 for(const h of (Array.isArray(history)?history:[])){const artist=String(h.artist||'').trim();if(!artist||['unknown artist','artista sconosciuto','auralith · opentune'].includes(normalize(artist)))continue;const count=Math.min(1000,Math.max(1,Number(h.count)||1));const age=Math.max(0,(now-(Date.parse(h.at)||now))/86400000);const weight=count*(.35+.65*Math.exp(-age/60));const k=normalize(artist);const r=counts.get(k)||{artist,count:0,weight:0};r.count+=count;r.weight+=weight;total+=weight;counts.set(k,r)}
 return [...counts.values()].sort((a,b)=>b.weight-a.weight).map(x=>({...x,share:total?x.weight/total:0}));
}
function mix(shelves,history,seed,limit=24,options={}){
 const seen=new Set(),heard=new Set((history||[]).map(key)),blocked=new Set(options.blocked||[]),favorites=listeningDNA(history),weights=new Map(favorites.map(a=>[normalize(a.artist),a.share]));
 const candidates=(shelves||[]).flatMap(s=>s.items||[]).filter(x=>{if(!x||!id(x)||x.browseId||x.kind==='playlist'||!x.title||blocked.has(id(x))||options.newOnly&&heard.has(key(x)))return false;const k=id(x);if(seen.has(k))return false;seen.add(k);return true});
 const ranked=candidates.map(x=>({x,known:heard.has(key(x)),artist:normalize(x.artist||x.subtitle),score:(weights.get(normalize(x.artist||x.subtitle))||0)*0.45+hash(seed+'|'+id(x))/4294967296-skipPenalty(options.skips,id(x))})).sort((a,b)=>b.score-a.score);
 const familiar=ranked.filter(x=>x.known||weights.has(x.artist)),fresh=ranked.filter(x=>!x.known&&!weights.has(x.artist));const result=[];let last='';
 function choose(list){let i=list.findIndex(x=>x.artist!==last);if(i<0)i=0;const [r]=list.splice(i,1);if(r){result.push(r.x);last=r.artist}}
 while(result.length<limit&&(familiar.length||fresh.length)){const wantFresh=result.length%3===2;if((wantFresh&&fresh.length)||!familiar.length)choose(fresh);else choose(familiar)}
 return result;
}
function weekSeed(date){const day=new Date(date.getFullYear(),date.getMonth(),date.getDate(),12);day.setDate(day.getDate()-(day.getDay()+6)%7);return [day.getFullYear(),day.getMonth()+1,day.getDate()].join('-')}
function validBlocked(values){return [...new Set((Array.isArray(values)?values:[]).filter(x=>typeof x==='string'&&/^[A-Za-z0-9_-]{11}$/.test(x)))].slice(0,250)}
function cleanSkips(raw,now=Date.now()){if(!raw||typeof raw!=='object'||Array.isArray(raw))return {};return Object.fromEntries(Object.entries(raw).filter(([id,v])=>/^[A-Za-z0-9_-]{11}$/.test(id)&&v&&Number.isInteger(v.count)&&v.count>=1&&v.count<=20&&Number.isFinite(v.at)&&v.at<=now&&now-v.at<=30*86400000).sort((a,b)=>b[1].at-a[1].at).slice(0,250))}
function earlySkip(position,duration){return Number.isFinite(position)&&Number.isFinite(duration)&&duration>=45&&position>=2&&position<Math.min(25,duration*.18)}
function recordSkip(raw,id,now=Date.now()){const out=cleanSkips(raw,now);if(!/^[A-Za-z0-9_-]{11}$/.test(id))return out;out[id]={count:Math.min(20,(out[id]?.count||0)+1),at:now};return cleanSkips(out,now)}
function skipPenalty(raw,id){return Math.min(.95,Math.max(0,((raw?.[id]?.count||0)-1)*.25))}
const core={mix,listeningDNA,weekSeed,validBlocked,cleanSkips,earlySkip,recordSkip,skipPenalty};
if(typeof module!=='undefined'&&module.exports){module.exports=core;return}
let history=[],playCurrent=null,renderedTaste=null,blocked=[],skips={},pendingSkip=null,lastOnline=null;
try{skips=cleanSkips(JSON.parse(localStorage.getItem('signatureSmartSkips')||'{}'))}catch{}
function saveSkips(){try{localStorage.setItem('signatureSmartSkips',JSON.stringify(skips))}catch{}}
function resetSkips(){skips={};pendingSkip=null;lastOnline=null;saveSkips()}
function resetLearning(){history=[];resetSkips()}
function smartSkips(){return settings.signatureSmartSkip!==false&&settings.historyEnabled!==false&&!window.auralithPrivate?.active()?cleanSkips(skips):{}}
try{blocked=validBlocked(JSON.parse(localStorage.getItem('signatureDiscoveryExcluded')||'[]'))}catch{}
function saveBlocked(){try{localStorage.setItem('signatureDiscoveryExcluded',JSON.stringify(blocked))}catch{}}
function excluded(id){return blocked.includes(id)}
function exclude(id){if(!/^[A-Za-z0-9_-]{11}$/.test(String(id)))return;blocked=validBlocked([id,...blocked]);saveBlocked();global.auralithRefreshTaste?.()}
function resetExclusions(){blocked=[];saveBlocked();global.auralithRefreshTaste?.()}
function el(tag,cls='',txt){const e=document.createElement(tag);e.className=cls;if(txt!==undefined)e.textContent=txt;return e}
function launch(kind){const taste=global.auralithTaste?.state();if(!taste||!playCurrent)return false;const date=new Date(),day=[date.getFullYear(),date.getMonth()+1,date.getDate()].join('-');const items=mix(taste.shelves,history,kind==='daily'?day:kind==='weekly'?weekSeed(date):String(Date.now()),24,{blocked,newOnly:kind==='weekly',skips:smartSkips()});if(!items.length){const toast=document.getElementById('toast');if(toast){toast.textContent='Nessun brano correlato ancora disponibile. Attendi i risultati di Esplora.';toast.style.display='block';setTimeout(()=>toast.style.display='none',3500)}return false}playCurrent(items);return true}
function render(root,taste,play){playCurrent=play;renderedTaste=taste;const panel=el('section','intelligence-preview'),head=el('div','intel-head');head.append(el('div','intel-kicker','AURALITH INTELLIGENCE'),el('h3','','Il tuo sound, ogni giorno'),el('p','','Mix basati su artisti, ascolti e brani realmente trovati nel catalogo.'));panel.append(head);const actions=el('div','intel-actions');for(const [kind,label] of [['daily','▶ Daily Mix'],['weekly','▶ Discovery Weekly'],['shuffle','⤨ Smart Shuffle']]){const b=el('button','',label);b.type='button';b.disabled=!mix(taste.shelves,history,'check',1,{blocked,newOnly:kind==='weekly',skips:smartSkips()}).length;b.onclick=()=>launch(kind);actions.append(b)}panel.append(actions);const skipRow=el('label','intel-hint');const skipToggle=el('input');skipToggle.type='checkbox';skipToggle.checked=settings.signatureSmartSkip!==false;skipToggle.onchange=()=>{settings.signatureSmartSkip=skipToggle.checked;save();if(!skipToggle.checked)resetSkips();global.auralithRefreshTaste?.()};skipRow.append(skipToggle,document.createTextNode(' Smart Skip · impara dai salti espliciti'));panel.append(skipRow);if(Object.keys(skips).length){const reset=el('button','intel-reset','Azzera apprendimento dei salti');reset.type='button';reset.onclick=()=>{resetSkips();global.auralithRefreshTaste?.()};panel.append(reset)}panel.append(el('p','intel-hint','Discovery Weekly si rinnova ogni lunedì e privilegia brani assenti dalla cronologia locale. La disponibilità dipende dal catalogo.'));if(blocked.length){const reset=el('button','intel-reset','Ripristina '+blocked.length+' esclusioni');reset.type='button';reset.onclick=()=>{if(confirm('Ripristinare tutti i brani esclusi dai consigli?'))resetExclusions()};panel.append(reset)}
 const dna=listeningDNA(history);if(dna.length){const d=el('div','intel-dna');d.append(el('h4','','Taste DNA · artisti'),el('p','','Affinità stimata da frequenza e recenza degli ascolti locali. Nessun genere inventato.'));for(const a of dna.slice(0,5)){const line=el('div','intel-dna-line');const l=el('div','intel-dna-label');l.append(el('span','',a.artist),el('span','',Math.round(a.share*100)+'%'));const bar=el('div','intel-meter'),fill=el('span');fill.style.width=(a.share*100).toFixed(2)+'%';bar.append(fill);line.append(l,bar);d.append(line)}panel.append(d)}
 root.append(panel);
}
global.auralithIntelligence={render,play:launch,excluded,exclude,resetExclusions,resetLearning};
global.chrome?.webview?.addEventListener('message',({data:d})=>{if(d.type==='signatureHistoryCleared'){global.auralithTaste?.reset();resetLearning();global.auralithRefreshTaste?.()}else if(d.type==='signatureExplicitNext'){if(settings.historyEnabled!==false&&!window.auralithPrivate?.active()&&settings.signatureSmartSkip!==false&&lastOnline?.id===d.id&&lastOnline.playing&&Date.now()-lastOnline.at<5000&&earlySkip(lastOnline.position,lastOnline.duration))pendingSkip={id:d.id,at:Date.now()};else pendingSkip=null;}else if(d.type==='media'){const online=d.provider==='opentune'||String(d.source||'').startsWith('OpenTune');if(pendingSkip){if(Date.now()-pendingSkip.at>12000||!online||(settings.historyEnabled===false||window.auralithPrivate?.active())||settings.signatureSmartSkip===false)pendingSkip=null;else if(d.id&&d.id!==pendingSkip.id&&d.playing){skips=recordSkip(skips,pendingSkip.id);saveSkips();pendingSkip=null;}}lastOnline=online?{id:d.id,position:Number(d.position),duration:Number(d.duration),playing:!!d.playing,at:Date.now()}:null;}else if(d.type==='historyGrid'){history=settings.historyEnabled!==false&&!window.auralithPrivate?.active()&&Array.isArray(d.items)?d.items:[];if(mode==='hub'&&global.auralithHubTab?.()==='discover')global.auralithRefreshTaste?.()}});
send('history');
})(typeof window!=='undefined'?window:globalThis);

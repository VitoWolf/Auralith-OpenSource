/* Personal discovery: pure taste model, real catalog queries, no hardcoded artists. */
(function(global){
'use strict';
const norm=v=>String(v||'').normalize('NFKC').trim().toLowerCase();
const trim=v=>String(v||'').trim().slice(0,100);
const uniq=(items,key)=>{const seen=new Set();return items.filter(x=>{const k=key(x);if(!k||seen.has(k))return false;seen.add(k);return true})};
const artistMatch=(artist,label)=>{const a=norm(artist),b=norm(label);if(!a||!b)return false;if(a===b)return true;return a.split(/\s*(?:,|;| & | feat\.? | ft\.? | featuring | con | × )\s*/i).some(x=>x===b)};
function profile(history,searches,now=Date.now()){
 const map=new Map();
 for(const h of (Array.isArray(history)?history:[]).slice(0,180)){
  const label=trim(h.artist);if(!label||norm(label)==='unknown artist'||norm(label)==='artista sconosciuto'||norm(label)==='auralith · opentune')continue;
  const age=Math.max(0,(now-(Date.parse(h.at)||now))/86400000);
  const score=Math.min(20,Math.max(1,Number(h.count)||1))*(.2+.8*Math.exp(-age/35));
  const k=norm(label),old=map.get(k)||{label,score:0,kind:'artist'};old.score+=score;map.set(k,old);
 }
 const artists=[...map.values()].sort((a,b)=>b.score-a.score).slice(0,3);
 const repeated=(Array.isArray(searches)?searches:[]).filter(x=>x&&x.count>=2&&trim(x.label)&&now-x.at<90*86400000&&!artists.some(a=>norm(a.label)===norm(x.label))).sort((a,b)=>(b.count*Math.exp(-(now-b.at)/2592000000))-(a.count*Math.exp(-(now-a.at)/2592000000)));
 return artists.concat(repeated.slice(0,artists.length?1:3).map(x=>({label:trim(x.label),kind:'query',score:x.count})));
}
function artistTracks(items,label){return uniq((items||[]).filter(x=>x&&(x.id||x.videoId)&&artistMatch(x.artist,label)),x=>x.id||x.videoId).slice(0,12)}
function matchingMixes(items,label){const key=norm(label);return uniq((items||[]).filter(x=>x&&x.kind==='playlist'&&x.browseId&&key&&norm(x.title).includes(key)),x=>x.browseId).slice(0,3)}
function collectionTracks(items,seen){return uniq((items||[]).filter(x=>x&&(x.id||x.videoId)&&!seen.has(x.id||x.videoId)),x=>x.id||x.videoId).slice(0,18)}
function releaseAlbums(items,label,year=new Date().getFullYear()){return uniq((items||[]).filter(x=>{if(!x||x.kind!=='album'||!x.browseId||!x.title)return false;const meta=String(x.subtitle||x.artist||'').split(/\s*[·•]\s*/).map(s=>s.trim());return meta.some(s=>artistMatch(s,label))&&meta.some(s=>/^\d{4}$/.test(s)&&Number(s)>=year-1&&Number(s)<=year)}),x=>x.browseId).slice(0,6)}
function relatedArtists(items,seed){const counts=new Map();for(const x of uniq(items||[],x=>x.id||x.videoId)){const name=trim(x.artist);if(!name||artistMatch(name,seed)||!x.artistId||!/^UC[A-Za-z0-9_-]{10,60}$/.test(x.artistId))continue;const prior=counts.get(x.artistId)||{browseId:x.artistId,id:x.artistId,title:name,subtitle:'Presente nel mix di '+seed,kind:'artist',count:0};prior.count++;counts.set(x.artistId,prior)}return [...counts.values()].sort((a,b)=>b.count-a.count).slice(0,6)}
const pure={profile,artistTracks,matchingMixes,collectionTracks,releaseAlbums,relatedArtists};
if(typeof module!=='undefined'&&module.exports){module.exports=pure;return;}
const key='auralithTasteSearchesV1';let searches=[];try{const raw=JSON.parse(localStorage.getItem(key)||'[]');if(Array.isArray(raw))searches=raw.slice(0,40)}catch{}
let sharedArtists=[];let history=[],ready=false,seeds=[],signature='',shelves=[],pending=new Map(),collections=new Map(),jobs=[],lastFetch=0,timer=0,active=false;
const enabled=()=>settings.historyEnabled!==false&&!global.auralithPrivate?.active();
const notify=()=>{global.auralithRefreshTaste?.();global.auralithTasteHome?.()};
function saveSearch(){try{localStorage.setItem(key,JSON.stringify(searches.slice(0,40)))}catch{}}
function recordSearch(value){if(!enabled())return;const label=trim(value);if(label.length<2)return;const now=Date.now(),id=norm(label);const old=searches.find(x=>norm(x.label)===id);if(old&&now-old.at<30000)return;searches=searches.filter(x=>norm(x.label)!==id);searches.unshift({label,count:Math.min(20,(old?.count||0)+1),at:now});searches=searches.slice(0,40);saveSearch();}
function cancel(){clearTimeout(timer);timer=0;pending.clear();collections.clear();jobs=[];active=false}
function reset(){cancel();sharedArtists=[];history=[];searches=[];saveSearch();seeds=[];signature='';shelves=[];lastFetch=0;notify()}
function isDiscover(){return mode==='hub'&&global.auralithHubTab?.()==='discover'}
function effectiveProfile(){if(!enabled())return [];const local=profile(history,searches);return uniq([...sharedArtists.map(label=>({label,kind:'artist',score:1})),...local],x=>x.kind+':'+norm(x.label)).slice(0,4)}
function state(){const p=effectiveProfile();return {ready,personal:p.length>0,seeds:p,shelves:enabled()?shelves:[],loading:active||jobs.length>0||pending.size>0||collections.size>0}}
function addShelf(title,items){if(!items.length)return;const already=new Set(shelves.flatMap(s=>s.items.map(x=>x.browseId||x.id||x.videoId)));const clean=uniq(items.filter(x=>!already.has(x.browseId||x.id||x.videoId)),x=>x.browseId||x.id||x.videoId);if(clean.length)shelves.push({title,items:clean});notify()}
function pump(){if(!active)return;if(!isDiscover()){cancel();return;}if(pending.size||collections.size)return;const job=jobs.shift();if(!job){active=false;notify();return;}if(job.type==='collection'){collections.set(job.item.browseId,job);send('opentune',{action:'open',browseId:job.item.browseId,title:job.item.title,kind:job.item.kind,art:job.item.art||'',subtitle:job.item.subtitle||''})}else{pending.set(norm(job.query),job);send('opentune',{action:'search',query:job.query})}clearTimeout(timer);timer=setTimeout(()=>{pending.clear();collections.clear();pump();notify()},12000);}
function activate(force=false){if(!isDiscover())return;if(!ready){send('history');return;}const next=effectiveProfile();const sig=next.map(s=>s.kind+':'+norm(s.label)).join('|');if(!sig){cancel();seeds=[];signature='';shelves=[];notify();return;}if(!force&&sig===signature&&(active||(Date.now()-lastFetch<20*60000&&shelves.length)))return;cancel();seeds=next;signature=sig;shelves=[];lastFetch=Date.now();jobs=seeds.flatMap(seed=>seed.kind==='artist'?[{type:'artist',query:seed.label,seed},{type:'releases',query:(seed.label+' album '+new Date().getFullYear()).slice(0,120),seed},{type:'mix',query:(seed.label+' mix').slice(0,120),seed}]:[{type:'query',query:seed.label,seed}]);active=true;notify();pump()}
function searchResult(d){const k=norm(d.query),job=pending.get(k);if(!job)return false;pending.delete(k);clearTimeout(timer);if(job.type==='artist')addShelf('Perché ascolti '+job.seed.label,artistTracks(d.tracks,job.seed.label));else if(job.type==='releases'){addShelf('Album recenti · '+job.seed.label+' (anno indicato dal catalogo)',releaseAlbums(d.browse,job.seed.label))}else if(job.type==='mix'){const mixes=matchingMixes(d.browse,job.seed.label);addShelf('Mix e playlist · '+job.seed.label,mixes);if(mixes[0])jobs.unshift({type:'collection',item:mixes[0],seed:job.seed})}else if(job.type==='query'){addShelf('Dalle tue ricerche · '+job.seed.label,uniq(d.tracks||[],x=>x.id||x.videoId).slice(0,15));const mixes=matchingMixes(d.browse,job.seed.label);addShelf('Playlist · '+job.seed.label,mixes);if(mixes[0])jobs.unshift({type:'collection',item:mixes[0],seed:job.seed})}pump();notify();return true}
function collectionResult(d){const job=collections.get(d.browseId);if(!job)return false;collections.delete(d.browseId);clearTimeout(timer);const seen=new Set(shelves.flatMap(s=>s.items.map(x=>x.id||x.videoId)));addShelf('Scopri altri brani · '+job.seed.label,collectionTracks(d.tracks,seen));addShelf('Artisti presenti nel mix · '+job.seed.label,relatedArtists(d.tracks,job.seed.label));pump();notify();return true}
global.auralithTaste={state,activate,recordSearch,searchResult,collectionResult,reset,localArtists:()=>enabled()?profile(history,[]).filter(x=>x.kind==='artist').map(x=>x.label):[],useSharedArtists(values){sharedArtists=enabled()?uniq((Array.isArray(values)?values:[]).filter(x=>typeof x==='string'&&x.trim()&&x.length<=100),norm).slice(0,3):[];cancel();shelves=[];signature='';activate(true);notify()},suspend(){sharedArtists=[];cancel();notify()}};
global.chrome?.webview?.addEventListener('message',({data:d})=>{if(d.type==='historyGrid'){history=Array.isArray(d.items)?d.items:[];ready=true;const sig=effectiveProfile().map(s=>s.kind+':'+norm(s.label)).join('|');if(sig!==signature){cancel();shelves=[];signature='';}if(isDiscover())activate();notify()}else if(d.type==='openTuneDisconnected'){cancel();notify()}});
const before=setMode;setMode=function(m){if(m!=='hub')cancel();before(m);if(isDiscover())activate()};
send('history');
})(typeof window!=='undefined'?window:globalThis);

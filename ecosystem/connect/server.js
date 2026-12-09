'use strict';
const http=require('node:http'),fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const {randomBytes,randomUUID,createHash,timingSafeEqual}=crypto;
const token=()=>randomBytes(32).toString('base64url'),hash=s=>createHash('sha256').update(s).digest('hex');
const str=(v,max=120)=>typeof v==='string'?v.trim().slice(0,max):'';
const finite=(v,min,max)=>typeof v==='number'&&Number.isFinite(v)&&v>=min&&v<=max;
const {createHandoff,validMediaKey}=require('./handoff');
const {createListening}=require('./listening');
const actions=new Set(['play','pause','next','previous','seek','volume']);
function createRelay({now=Date.now,maxAccounts=100,dataFile=null,signupKey=null,instanceId=null}={}){
 if(signupKey!==null&&(typeof signupKey!=='string'||!(/^[a-fA-F0-9]{64}$/).test(signupKey)))throw Error('Signup key must be 32 random bytes in hexadecimal');
 const signupDigest=signupKey===null?null:Buffer.from(hash(signupKey.toLowerCase()),'hex');
 function signupAllowed(key){return signupDigest===null||(typeof key==='string'&&/^[a-fA-F0-9]{64}$/.test(key)&&timingSafeEqual(signupDigest,Buffer.from(hash(key.toLowerCase()),'hex')))}
 const accounts=new Map(),credentials=new Map(),pairs=new Map(),rate=new Map(),recoveryRate=new Map();
 const handoffs=createHandoff(now),listening=createListening(now,validMediaKey),queueSnapshots=new WeakMap();
 const blankLibrary=()=>({revision:0,items:[],playlists:[]});
 const blankTaste=()=>({revision:0,artists:[],updatedAt:null});
 function cleanTaste(b){if(!b||!Array.isArray(b.artists)||b.artists.length>3)return null;const artists=[],seen=new Set();for(const x of b.artists){if(typeof x!=='string'||x.length>100||!x.trim()||/[\x00-\x1f\x7f]/.test(x))return null;const label=x.trim(),key=label.normalize('NFKC').toLowerCase();if(seen.has(key))return null;seen.add(key);artists.push(label)}return artists}
 function restore(snapshot){accounts.clear();credentials.clear();for(const raw of snapshot.accounts){const account={id:raw.id,devices:new Map(),library:raw.library||blankLibrary(),taste:raw.taste||blankTaste(),preferredDevice:raw.preferredDevice||null,recoveryHash:raw.recoveryHash||null};accounts.set(account.id,account);for(const d of raw.devices){const device={id:d.id,name:d.name,state:null,stateAt:0,stateSeq:0,seen:now()-12001,commands:[],results:[]};account.devices.set(device.id,device);credentials.set(d.hash,{account,device})}}}
 function snapshot(){return {version:1,accounts:[...accounts.values()].map(a=>({id:a.id,library:a.library||blankLibrary(),taste:a.taste||blankTaste(),preferredDevice:a.devices.has(a.preferredDevice)?a.preferredDevice:null,recoveryHash:a.recoveryHash||null,devices:[...credentials.entries()].filter(([,v])=>v.account===a).map(([hash,{device:d}])=>({id:d.id,name:d.name,hash}))}))}}
 if(dataFile&&fs.existsSync(dataFile)){const stored=JSON.parse(fs.readFileSync(dataFile,'utf8'));if(stored.version!==1||!Array.isArray(stored.accounts)||stored.accounts.length>maxAccounts)throw Error('Invalid relay data');restore(stored)}
 function save(){if(!dataFile)return;const dir=path.dirname(dataFile);fs.mkdirSync(dir,{recursive:true,mode:0o700});const tmp=dataFile+'.'+randomUUID()+'.tmp';let fd;try{fd=fs.openSync(tmp,'wx',0o600);fs.writeFileSync(fd,JSON.stringify(snapshot()));fs.fsyncSync(fd);fs.closeSync(fd);fd=undefined;fs.renameSync(tmp,dataFile)}catch(e){if(fd!==undefined)fs.closeSync(fd);try{fs.unlinkSync(tmp)}catch{}throw e}}
 function durable(change,undo){const result=change();try{save();return result}catch(e){undo(result);const failure=Error('storage unavailable');failure.storage=true;throw failure}}
 function cleanLibrary(b){
  if(!Array.isArray(b.items)||!Array.isArray(b.playlists)||b.items.length>500||b.playlists.length>50)return null;
  const items=[],ids=new Set();for(const x of b.items){if(!x||!['opentune','local','authorized'].includes(x.provider)||!str(x.id,200)||!str(x.title,200))return null;const item={provider:x.provider,id:str(x.id,200),title:str(x.title,200),artist:str(x.artist,200)};const k=item.provider+':'+item.id;if(ids.has(k))return null;ids.add(k);items.push(item)}
  const playlists=[],pids=new Set();for(const p of b.playlists){if(!p||!str(p.id,100)||!str(p.name,100)||!Array.isArray(p.tracks)||p.tracks.length>500)return null;const id=str(p.id,100);if(pids.has(id)||p.tracks.some(k=>typeof k!=='string'||!ids.has(k)))return null;pids.add(id);playlists.push({id,name:str(p.name,100),tracks:[...p.tracks]})}
  return {items,playlists};
 }
 function recoverySecret(){return randomBytes(32).toString('hex').toUpperCase()}
 function recoveryAllowed(req){const ip=req.socket.remoteAddress||'unknown',t=now(),old=recoveryRate.get(ip);if(!old||t-old.at>=60000){if(recoveryRate.size>=1000)recoveryRate.clear();recoveryRate.set(ip,{at:t,n:1});return true}return ++old.n<=10}
 function json(res,status,body){res.writeHead(status,{'Content-Type':'application/json; charset=utf-8','Cache-Control':'no-store','X-Content-Type-Options':'nosniff'});res.end(JSON.stringify(body))}
 function issue(account,name){const secret=token(),id=randomUUID();const device={id,name:str(name,60)||'Auralith',state:null,stateAt:0,stateSeq:0,seen:now(),commands:[],results:[]};account.devices.set(id,device);credentials.set(hash(secret),{account,device});return {deviceId:id,token:secret}}
 function auth(req){const h=req.headers.authorization||'';return h.startsWith('Bearer ')?credentials.get(hash(h.slice(7))):undefined}
 function list(account){return [...account.devices.values()].map(({id,name,state,stateAt,seen})=>({id,name,state:now()-stateAt<12000?state:null,online:now()-seen<12000}))}
 function sanitizeState(s){if(!s||typeof s!=='object'||!finite(s.position,0,86400)||!finite(s.duration,0,86400)||typeof s.playing!=='boolean')return null;return {title:str(s.title,200),artist:str(s.artist,200),source:str(s.source,100),playing:s.playing,position:Math.min(s.position,s.duration||s.position),duration:s.duration,volume:finite(s.volume,0,1)?s.volume:null,mediaKey:validMediaKey(s.mediaKey)?s.mediaKey:null,rate:finite(s.rate,.75,1.5)?s.rate:null}}
 async function body(req){let size=0,chunks=[];for await(const chunk of req){size+=chunk.length;if(size>262144)throw Error('body too large');chunks.push(chunk)}return JSON.parse(Buffer.concat(chunks).toString()||'{}')}
 function limit(req){const id=req.socket.remoteAddress||'unknown',t=now(),old=rate.get(id);if(!old||t-old.at>=60000){if(rate.size>1000)rate.clear();rate.set(id,{at:t,n:1});return true}return ++old.n<=600}
 function purge(){for(const [k,v] of pairs)if(v.expires<=now())pairs.delete(k);for(const a of accounts.values())for(const d of a.devices.values()){d.commands=d.commands.filter(c=>c.expires>now());d.results=d.results.filter(c=>c.expires>now()).slice(-40)}}
 const server=http.createServer(async(req,res)=>{
  const origin=req.headers.origin;if(origin==='https://wolf.local'){res.setHeader('Access-Control-Allow-Origin',origin);res.setHeader('Vary','Origin');res.setHeader('Access-Control-Allow-Headers','Authorization, Content-Type');res.setHeader('Access-Control-Allow-Methods','GET, POST, OPTIONS')}
  if(req.method==='OPTIONS'){res.writeHead(origin==='https://wolf.local'?204:403);return res.end()}
  const u=new URL(req.url,'http://localhost'),route=u.pathname;
  if(req.method==='GET'&&route==='/healthz')return json(res,200,{ok:true,protocol:1,...(instanceId?{instance:instanceId}:{})});
  if(req.method==='GET'&&!route.startsWith('/api/')){const files={'/':'index.html','/player':'player.html','/player.js':'player.js','/player.css':'player.css','/app.js':'app.js','/style.css':'style.css','/manifest.webmanifest':'manifest.webmanifest','/sw.js':'sw.js','/icon.svg':'icon.svg'};const file=files[route];if(!file)return json(res,404,{error:'not found'});const ext=path.extname(file),types={'.html':'text/html','.js':'text/javascript','.css':'text/css','.webmanifest':'application/manifest+json','.svg':'image/svg+xml'};res.writeHead(200,{'Content-Type':types[ext]||'text/plain','Cache-Control':'no-cache','Content-Security-Policy':"default-src 'self'; connect-src "+(route==='/player'?"'self' https:":"'self'")+"; script-src 'self'; style-src 'self'; img-src 'self'; object-src 'none'; frame-ancestors 'none'"+(route==='/player'?"; media-src 'self' blob: https:":""),'X-Content-Type-Options':'nosniff','Referrer-Policy':'no-referrer'});return fs.createReadStream(path.join(__dirname,'web',file)).pipe(res)}
  if(!limit(req))return json(res,429,{error:'rate limit'});purge();
  try{
   if(req.method==='POST'&&route==='/api/new'){if(!recoveryAllowed(req))return json(res,429,{error:'signup rate limit'});const b=await body(req);if(!signupAllowed(b?.signupKey))return json(res,403,{error:'private signup key required'});if(accounts.size>=maxAccounts)return json(res,503,{error:'capacity'});const account={id:randomUUID(),devices:new Map(),library:blankLibrary(),taste:blankTaste()};const created=durable(()=>{accounts.set(account.id,account);return issue(account,b.name)},result=>{credentials.delete(hash(result.token));accounts.delete(account.id)});return json(res,201,created)}
   if(req.method==='POST'&&route==='/api/pair'){const b=await body(req),key=str(b.code,64).toUpperCase(),p=pairs.get(hash(key));if(!p||p.expires<=now())return json(res,403,{error:'invalid or expired pairing code'});if(p.account.devices.size>=12)return json(res,409,{error:'device limit'});const created=durable(()=>issue(p.account,b.name),result=>{credentials.delete(hash(result.token));p.account.devices.delete(result.deviceId)});pairs.delete(hash(key));return json(res,201,created)}
   if(req.method==='POST'&&route==='/api/recover'){if(!recoveryAllowed(req))return json(res,429,{error:'recovery rate limit'});const b=await body(req),code=String(b.code||'').trim().toUpperCase();if(!/^[A-F0-9]{64}$/.test(code))return json(res,403,{error:'invalid recovery key'});const digest=hash(code),account=[...accounts.values()].find(a=>a.recoveryHash===digest);if(!account)return json(res,403,{error:'invalid recovery key'});handoffs.reset(account);listening.reset(account);queueSnapshots.delete(account);const next=recoverySecret(),previous=account.recoveryHash,oldDevices=account.devices,oldCredentials=[...credentials].filter(([,v])=>v.account===account);const result=durable(()=>{for(const [k] of oldCredentials)credentials.delete(k);account.devices=new Map();account.recoveryHash=hash(next);return issue(account,b.name)},created=>{credentials.delete(hash(created.token));account.devices=oldDevices;account.recoveryHash=previous;for(const [k,v] of oldCredentials)credentials.set(k,v)});for(const [k,v] of pairs)if(v.account===account)pairs.delete(k);return json(res,201,{...result,recoveryKey:next})}
   const session=auth(req);if(!session)return json(res,401,{error:'authentication required'});const {account,device}=session;device.seen=now();handoffs.advance(account);
   if(req.method==='POST'&&route==='/api/recovery-key'){const code=recoverySecret(),previous=account.recoveryHash;durable(()=>{account.recoveryHash=hash(code)},()=>{account.recoveryHash=previous});return json(res,200,{recoveryKey:code})}
   if(req.method==='GET'&&route==='/api/devices')return json(res,200,{devices:list(account),results:device.results.map(({id,status})=>({id,status})),handoff:handoffs.view(account),preferredDevice:account.devices.has(account.preferredDevice)?account.preferredDevice:null,listening:listening.view(account)});
   if(req.method==='POST'&&route==='/api/pair-code'){for(const [k,p] of pairs)if(p.deviceId===device.id)pairs.delete(k);const code=randomBytes(8).toString('hex').toUpperCase();pairs.set(hash(code),{account,deviceId:device.id,expires:now()+120000});return json(res,200,{code,expiresIn:120})}
   if(req.method==='POST'&&route==='/api/state'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(b?.unavailable===true){device.state=null;device.stateAt=0;device.stateSeq++;if(queueSnapshots.get(account)?.source===device.id)queueSnapshots.delete(account);listening.leave(account,device.id);handoffs.advance(account);for(const c of device.commands)account.devices.get(c.sender)?.results.push({id:c.id,status:'rejected',expires:now()+60000});device.commands=[];return json(res,200,{ok:true})}const state=sanitizeState(b);if(!state)return json(res,400,{error:'invalid state'});device.state=state;device.stateAt=now();device.stateSeq++;handoffs.advance(account);return json(res,200,{ok:true})}
   if(req.method==='GET'&&route==='/api/commands')return json(res,200,{commands:device.commands.map(({id,action,value,expectedKey,handoffId})=>({id,action,value,expectedKey,handoffId}))});
   if(req.method==='POST'&&route==='/api/command'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});const target=account.devices.get(b.target);if(!target||target.id===device.id||now()-target.seen>=12000||!target.state||now()-target.stateAt>=12000)return json(res,409,{error:'device unavailable'});if(handoffs.involves(account,target.id)||listening.involves(account,target.id))return json(res,409,{error:'handoff or listening session in progress'});if(!actions.has(b.action)||b.action==='volume'&&!finite(b.value,0,1)||b.action==='seek'&&!finite(b.value,0,86400))return json(res,400,{error:'invalid command'});if(target.commands.length>=30)return json(res,429,{error:'queue full'});const id=randomUUID();target.commands.push({id,action:b.action,value:b.value,sender:device.id,expires:now()+15000});return json(res,202,{id})}
   if(req.method==='POST'&&route==='/api/ack'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});const c=device.commands.find(x=>x.id===b.id);if(!c)return json(res,404,{error:'unknown command'});if(!['forwarded','rejected'].includes(b.status))return json(res,400,{error:'invalid status'});device.commands=device.commands.filter(x=>x.id!==c.id);handoffs.ack(account,c,b.status);account.devices.get(c.sender)?.results.push({id:c.id,status:b.status,expires:now()+60000});return json(res,200,{ok:true})}
   if(req.method==='POST'&&route==='/api/handoff'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(listening.involves(account,device.id)||listening.involves(account,b?.target))return json(res,409,{error:'listening session in progress'});const result=handoffs.start(account,device,b?.target);return json(res,result.ok?202:409,result.ok?result.handoff:{error:result.error})}
   if(req.method==='POST'&&route==='/api/handoff/cancel'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(!handoffs.cancel(account,device.id,b?.id))return json(res,409,{error:'handoff not active'});return json(res,200,{ok:true})}
   if(req.method==='POST'&&route==='/api/listening'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(b.action==='leave'){listening.leave(account,device.id);return json(res,200,{session:listening.view(account)})}if(handoffs.involves(account,device.id))return json(res,409,{error:'handoff in progress'});const result=b.action==='start'?listening.start(account,device):b.action==='join'?listening.join(account,device,b.id):null;return json(res,result?.ok?200:409,result?.ok?{session:result.session}:{error:result?.error||'invalid action'})}
   if(req.method==='POST'&&route==='/api/library/merge'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});const incoming=cleanLibrary(b);if(!incoming)return json(res,400,{error:'invalid library'});const old=account.library;const tracks=new Map(old.items.map(x=>[x.provider+':'+x.id,x]));for(const x of incoming.items){const k=x.provider+':'+x.id;if(!tracks.has(k))tracks.set(k,x)}const playlists=new Map(old.playlists.map(x=>[x.id,x]));for(const p of incoming.playlists){const prior=playlists.get(p.id);playlists.set(p.id,prior?{...prior,tracks:[...new Set([...prior.tracks,...p.tracks])]}:p)}const clean=cleanLibrary({items:[...tracks.values()],playlists:[...playlists.values()]});if(!clean)return json(res,409,{error:'library capacity exceeded'});if(JSON.stringify(clean)===JSON.stringify({items:old.items,playlists:old.playlists}))return json(res,200,old);durable(()=>{account.library={revision:old.revision+1,...clean}},()=>{account.library=old});return json(res,200,account.library)}
   if(req.method==='GET'&&route==='/api/queue-snapshot'){const q=queueSnapshots.get(account);if(!q||q.expires<=now()){queueSnapshots.delete(account);return json(res,200,{snapshot:null})}return json(res,200,{snapshot:q})}
   if(req.method==='POST'&&route==='/api/queue-snapshot'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(b?.clear===true){queueSnapshots.delete(account);return json(res,200,{snapshot:null})}if(!Array.isArray(b?.tracks)||b.tracks.length<1||b.tracks.length>50||!Number.isInteger(b.index)||b.index<0||b.index>=b.tracks.length)return json(res,400,{error:'invalid queue'});const tracks=[];for(const t of b.tracks){if(!t||typeof t.id!=='string'||!/^[A-Za-z0-9_-]{11}$/.test(t.id)||!str(t.title,200))return json(res,400,{error:'invalid track identity'});tracks.push({id:t.id,title:str(t.title,200),artist:str(t.artist,200)})}const q={id:randomUUID(),source:device.id,tracks,index:b.index,expires:now()+900000};queueSnapshots.set(account,q);return json(res,200,{snapshot:q})}
   if(req.method==='POST'&&route==='/api/device-priority'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(b.id!==null&&(typeof b.id!=='string'||!account.devices.has(b.id)))return json(res,404,{error:'unknown device'});const old=account.preferredDevice;durable(()=>{account.preferredDevice=b.id},()=>{account.preferredDevice=old});return json(res,200,{preferredDevice:account.preferredDevice})}
   if(req.method==='GET'&&route==='/api/taste')return json(res,200,account.taste||blankTaste());
   if(req.method==='POST'&&route==='/api/taste'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});const old=account.taste||blankTaste(),artists=cleanTaste(b);if(!artists||!Number.isSafeInteger(b.revision)||b.revision<0)return json(res,400,{error:'invalid taste profile'});if(b.revision!==old.revision)return json(res,409,{error:'revision conflict',current:old});if(JSON.stringify(artists)===JSON.stringify(old.artists))return json(res,200,old);durable(()=>{account.taste={revision:old.revision+1,artists,updatedAt:now()}},()=>{account.taste=old});return json(res,200,account.taste)}
   if(req.method==='POST'&&route==='/api/library/edit'){
    const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});
    const old=account.library;
    if(!Number.isSafeInteger(b?.revision)||b.revision<0)return json(res,400,{error:'invalid revision'});
    if(b.revision!==old.revision)return json(res,409,{error:'revision conflict',current:old});
    const playlists=old.playlists.map(p=>({...p,tracks:[...p.tracks]}));
    const validName=x=>typeof x==='string'&&x.trim().length>0&&x.trim().length<=100&&!/[\x00-\x1f\x7f]/.test(x);
    if(b.action==='create'){
     if(!validName(b.name))return json(res,400,{error:'invalid playlist name'});
     if(playlists.length>=50)return json(res,409,{error:'playlist capacity'});
     playlists.push({id:randomUUID(),name:b.name.trim(),tracks:[]});
    }else{
     if(!['rename','delete','add','remove','move'].includes(b.action)||typeof b.id!=='string')return json(res,400,{error:'invalid playlist operation'});
     const index=playlists.findIndex(p=>p.id===b.id);if(index<0)return json(res,404,{error:'playlist not found'});
     const p=playlists[index];
     if(b.action==='delete')playlists.splice(index,1);
     if(b.action==='rename'){if(!validName(b.name))return json(res,400,{error:'invalid playlist name'});p.name=b.name.trim()}
     if(b.action==='add'){
      if(typeof b.track!=='string'||!old.items.some(x=>x.provider+':'+x.id===b.track))return json(res,400,{error:'unknown track'});
      if(!p.tracks.includes(b.track)){if(p.tracks.length>=500)return json(res,409,{error:'track capacity'});p.tracks.push(b.track)}
     }
     if(b.action==='remove'||b.action==='move'){
      if(!Number.isInteger(b.index)||b.index<0||b.index>=p.tracks.length||p.tracks[b.index]!==b.track)return json(res,409,{error:'playlist entry changed'});
      if(b.action==='remove')p.tracks.splice(b.index,1);
      else{if(!Number.isInteger(b.to)||b.to<0||b.to>=p.tracks.length)return json(res,400,{error:'invalid destination'});const [track]=p.tracks.splice(b.index,1);p.tracks.splice(b.to,0,track)}
     }
    }
    const clean=cleanLibrary({items:old.items,playlists});if(!clean)return json(res,400,{error:'invalid library'});
    if(JSON.stringify(clean.playlists)===JSON.stringify(old.playlists))return json(res,200,old);
    durable(()=>{account.library={revision:old.revision+1,...clean}},()=>{account.library=old});return json(res,200,account.library)
   }
   if(req.method==='GET'&&route==='/api/library')return json(res,200,account.library);
   if(req.method==='POST'&&route==='/api/library'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});if(!Number.isSafeInteger(b.revision)||b.revision<0)return json(res,400,{error:'invalid revision'});if(b.revision!==account.library.revision)return json(res,409,{error:'revision conflict',current:account.library});const clean=cleanLibrary(b);if(!clean)return json(res,400,{error:'invalid library'});const old=account.library;durable(()=>{account.library={revision:old.revision+1,...clean}},()=>{account.library=old});return json(res,200,account.library)}
   if(req.method==='POST'&&route==='/api/revoke'){const b=await body(req);if(auth(req)!==session)return json(res,401,{error:'authentication required'});const target=account.devices.get(b.id);if(!target)return json(res,404,{error:'unknown device'});if(handoffs.involves(account,target.id))handoffs.reset(account);listening.leave(account,target.id);if(queueSnapshots.get(account)?.source===target.id)queueSnapshots.delete(account);const removed=[...credentials].filter(([,v])=>v.device===target);durable(()=>{for(const [k] of removed)credentials.delete(k);account.devices.delete(target.id);if(!account.devices.size&&!account.recoveryHash)accounts.delete(account.id)},()=>{accounts.set(account.id,account);account.devices.set(target.id,target);for(const [k,v] of removed)credentials.set(k,v)});for(const [k,v] of pairs)if(v.deviceId===target.id)pairs.delete(k);return json(res,200,{ok:true})}
   return json(res,404,{error:'not found'});
  }catch(e){return json(res,e.storage?503:400,{error:e.storage?'storage unavailable':'invalid request'})}
 });
 return server;
}
module.exports={createRelay};
if(require.main===module){
 const host=process.env.AURALITH_BIND||'127.0.0.1',port=Number(process.env.PORT||8787),loopback=['127.0.0.1','::1'].includes(host);
 if(!loopback&&process.env.AURALITH_TLS_PROXY!=='1')throw Error('Non-loopback requires a trusted HTTPS reverse proxy.');
 const signupKey=process.env.AURALITH_SIGNUP_KEY||null;if(!loopback&&!signupKey)throw Error('Non-loopback requires AURALITH_SIGNUP_KEY.');
 const parent=process.env.AURALITH_PARENT_PID,instance=process.env.AURALITH_INSTANCE_ID;
 if(parent||instance){
  if(!loopback||!/^\d+$/.test(parent||'')||!Number.isSafeInteger(Number(parent))||Number(parent)<=0||!(/^[a-f0-9]{32}$/).test(instance||''))throw Error('Invalid managed relay configuration');
  const alive=()=>{try{process.kill(Number(parent),0);return true}catch{return false}};
  if(!alive())throw Error('Parent process unavailable');
  setInterval(()=>{if(!alive())process.exit(0)},2000).unref();
 }
 const relay=createRelay({signupKey,instanceId:instance||null,dataFile:process.env.AURALITH_DATA_FILE||path.join(__dirname,'auralith-connect-data','relay.json')});
 relay.once('error',error=>{console.error('AURALITH_BIND_ERROR:'+(['EADDRINUSE','EACCES'].includes(error.code)?error.code:'OTHER'));process.exit(1)});
 relay.listen(port,host,()=>console.log('Connect preview listening on '+host+':'+port));
}

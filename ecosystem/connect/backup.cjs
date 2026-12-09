'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const MAX=128*1024*1024,sha=/^[a-f0-9]{64}$/,uuid=/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i;
function requireValid(ok){if(!ok)throw Error('Invalid relay snapshot')}
function text(v,n,required=true){return typeof v==='string'&&v.length<=n&&(!required||!!v.trim())}
function unique(set,v){if(set.has(v))return false;set.add(v);return true}
function revision(v){return Number.isSafeInteger(v)&&v>=0}
function validate(raw){
 requireValid(Buffer.isBuffer(raw)&&raw.length>0&&raw.length<=MAX);
 const data=JSON.parse(raw.toString('utf8'));
 requireValid(data?.version===1&&Array.isArray(data.accounts)&&data.accounts.length<=100);
 const accountIds=new Set(),deviceIds=new Set(),hashes=new Set(),recoveries=new Set();
 for(const a of data.accounts){
  requireValid(a&&uuid.test(a.id)&&unique(accountIds,a.id)&&Array.isArray(a.devices)&&a.devices.length<=12);
  const local=new Set();
  for(const d of a.devices)requireValid(d&&uuid.test(d.id)&&unique(deviceIds,d.id)&&unique(local,d.id)&&text(d.name,60)&&typeof d.hash==='string'&&sha.test(d.hash)&&unique(hashes,d.hash));
  requireValid(a.preferredDevice==null||local.has(a.preferredDevice));
  requireValid(a.recoveryHash==null||(typeof a.recoveryHash==='string'&&sha.test(a.recoveryHash)&&unique(recoveries,a.recoveryHash)));
  const lib=a.library??{revision:0,items:[],playlists:[]},items=new Set(),playlists=new Set();
  requireValid(revision(lib.revision)&&Array.isArray(lib.items)&&lib.items.length<=500&&Array.isArray(lib.playlists)&&lib.playlists.length<=50);
  for(const t of lib.items)requireValid(t&&['opentune','local','authorized'].includes(t.provider)&&text(t.id,200)&&text(t.title,200)&&text(t.artist,200,false)&&unique(items,t.provider+':'+t.id));
  for(const p of lib.playlists)requireValid(p&&text(p.id,100)&&unique(playlists,p.id)&&text(p.name,100)&&Array.isArray(p.tracks)&&p.tracks.length<=500&&p.tracks.every(k=>typeof k==='string'&&items.has(k)));
  const taste=a.taste??{revision:0,artists:[],updatedAt:null};
  requireValid(revision(taste.revision)&&Array.isArray(taste.artists)&&taste.artists.length<=3&&taste.artists.every(t=>text(t,100)&&!/[\x00-\x1f\x7f]/.test(t))&&(taste.updatedAt==null||revision(taste.updatedAt)));
 }
 return {accounts:data.accounts.length,devices:deviceIds.size};
}
function read(file){const fd=fs.openSync(file,'r');try{const stat=fs.fstatSync(fd);if(!stat.isFile()||stat.size<1||stat.size>MAX)throw Error('Invalid snapshot file size');return fs.readFileSync(fd)}finally{fs.closeSync(fd)}}
function digest(raw){return crypto.createHash('sha256').update(raw).digest('hex')}
function exclusiveWrite(file,raw){
 const temp=path.join(path.dirname(path.resolve(file)),'.auralith-'+crypto.randomUUID()+'.tmp');
 let fd;
 try{fd=fs.openSync(temp,'wx',0o600);fs.writeFileSync(fd,raw);fs.fsyncSync(fd);fs.closeSync(fd);fd=undefined;fs.linkSync(temp,file)}finally{if(fd!==undefined)fs.closeSync(fd);try{fs.unlinkSync(temp)}catch{}}
}
function backup(source,destination){const raw=read(source);const counts=validate(raw);exclusiveWrite(destination,raw);return {...counts,sha256:digest(raw),bytes:raw.length}}
function restore(source,destination,expected){const raw=read(source);const counts=validate(raw);if(typeof expected!=='string'||!sha.test(expected)||digest(raw)!==expected)throw Error('Snapshot checksum mismatch');exclusiveWrite(destination,raw);return {...counts,sha256:expected,bytes:raw.length}}
if(require.main===module){
 try{const [action,source,destination,checksum,flag]=process.argv.slice(2);let result;
 if(action==='backup'&&source&&destination&&!checksum)result=backup(source,destination);
 else if(action==='verify'&&source&&!destination){const raw=read(source);result={...validate(raw),sha256:digest(raw),bytes:raw.length}}
 else if(action==='restore'&&source&&destination&&checksum&&flag==='--relay-stopped')result=restore(source,destination,checksum);
 else throw Error('Usage: backup <data> <new-backup> | verify <backup> | restore <backup> <new-data> <sha256> --relay-stopped');
 console.log(JSON.stringify(result));
 }catch(e){console.error(e.message);process.exitCode=1}
}
module.exports={backup,restore,validate,digest};

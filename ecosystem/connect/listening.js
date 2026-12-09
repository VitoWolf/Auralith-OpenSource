'use strict';const {randomUUID}=require('node:crypto');
function createListening(now,validKey){
 const rooms=new WeakMap();
 const fresh=d=>!!d?.state&&now()-d.seen<12000&&now()-d.stateAt<12000;
 const eligible=d=>fresh(d)&&validKey(d.state.mediaKey)&&d.state.duration>0&&d.state.rate===1;
 function room(a){const r=rooms.get(a);if(!r)return null;const host=a.devices.get(r.host);if(!eligible(host)||host.state.mediaKey!==r.key||now()-r.started>2*3600000){rooms.delete(a);return null}for(const id of r.members){if(id===r.host)continue;const d=a.devices.get(id);if(!eligible(d)||d.state.mediaKey!==r.key||Math.abs(d.state.duration-host.state.duration)>3)r.members.delete(id)}return r}
 function view(a){const r=room(a);if(!r)return null;const h=a.devices.get(r.host),s=h.state;return {id:r.id,host:r.host,members:[...r.members],key:r.key,duration:s.duration,playing:s.playing,position:Math.min(s.duration,s.position+(s.playing?Math.max(0,Math.min(3,(now()-h.stateAt)/1000)):0))}}
 function start(a,d){if(room(a)||!eligible(d)||d.commands.length)return {ok:false,error:'room already active or compatible recording unavailable'};const r={id:randomUUID(),host:d.id,key:d.state.mediaKey,members:new Set([d.id]),started:now()};rooms.set(a,r);return {ok:true,session:view(a)}}
 function join(a,d,id){const r=room(a),h=r&&a.devices.get(r.host);if(!r||r.id!==id||!eligible(d)||d.state.mediaKey!==r.key||Math.abs(d.state.duration-h.state.duration)>3||d.commands.length)return {ok:false,error:'matching loaded recording required'};r.members.add(d.id);return {ok:true,session:view(a)}}
 function leave(a,id){const r=rooms.get(a);if(!r)return;if(r.host===id)rooms.delete(a);else r.members.delete(id)}
 return {view,start,join,leave,reset:a=>rooms.delete(a),involves:(a,id)=>!!room(a)?.members.has(id)};
}module.exports={createListening};
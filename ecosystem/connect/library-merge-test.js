'use strict';
const assert=require('node:assert/strict'),{createRelay}=require('./server');
(async()=>{const server=createRelay();await new Promise(r=>server.listen(0,'127.0.0.1',r));const base='http://127.0.0.1:'+server.address().port;
async function api(route,body,token,status=200){const r=await fetch(base+'/api/'+route,{method:body===undefined?'GET':'POST',headers:{...(token?{Authorization:'Bearer '+token}:{}),...(body===undefined?{}:{'Content-Type':'application/json'})},body:body===undefined?undefined:JSON.stringify(body)});assert.equal(r.status,status,route);return r.json()}
try{const pc=await api('new',{name:'PC'},null,201),code=await api('pair-code',{},pc.token),phone=await api('pair',{code:code.code,name:'Phone'},null,201),other=await api('new',{name:'Other'},null,201);
const song=(id,title)=>({provider:'opentune',id,title,artist:'Artist'});
const a={items:[song('a','A')],playlists:[{id:'p',name:'Original',tracks:['opentune:a']}]},b={items:[song('b','B')],playlists:[{id:'p',name:'Different',tracks:['opentune:b']}]};
assert.equal((await api('library/merge',a,pc.token)).revision,1);assert.equal((await api('library/merge',a,pc.token)).revision,1);
const result=await api('library/merge',b,phone.token);assert.equal(result.revision,2);assert.equal(result.items.length,2);assert.equal(result.playlists[0].name,'Original');assert.deepEqual(result.playlists[0].tracks,['opentune:a','opentune:b']);
assert.deepEqual(await api('library',undefined,pc.token),result);assert.equal((await api('library',undefined,other.token)).items.length,0);await api('library/merge',{items:[song('c','C')],playlists:[{id:'bad',name:'Bad',tracks:['missing']}]},pc.token,400);assert.equal((await api('library',undefined,pc.token)).revision,2);console.log('PASS additive merge, idempotency, playlist union, isolation and atomic rejection')}finally{await new Promise(r=>server.close(r))}})().catch(e=>{console.error(e);process.exitCode=1});

'use strict';
const assert=require('node:assert/strict'),{spawn}=require('node:child_process'),fs=require('node:fs'),os=require('node:os'),path=require('node:path'),net=require('node:net');
(async()=>{const dir=fs.mkdtempSync(path.join(os.tmpdir(),'auralith-managed-')),instance='0123456789abcdef0123456789abcdef';let child;
try{const probe=net.createServer();await new Promise(r=>probe.listen(0,'127.0.0.1',r));const port=probe.address().port;await new Promise(r=>probe.close(r));const data=path.join(dir,'relay.json');
child=spawn(process.execPath,[path.join(__dirname,'server.js')],{env:{...process.env,AURALITH_BIND:'127.0.0.1',PORT:String(port),AURALITH_DATA_FILE:data,AURALITH_PARENT_PID:String(process.pid),AURALITH_INSTANCE_ID:instance,AURALITH_SIGNUP_KEY:''},stdio:'ignore'});
let result;for(let i=0;i<50;i++){try{result=await (await fetch('http://127.0.0.1:'+port+'/healthz')).json();break}catch{await new Promise(r=>setTimeout(r,100))}}
assert.deepEqual(result,{ok:true,protocol:1,instance});assert.equal(child.exitCode,null);console.log('PASS managed loopback relay identity');
}finally{if(child&&child.exitCode===null){child.kill();await new Promise(r=>child.once('exit',r))}fs.rmSync(dir,{recursive:true,force:true})}})().catch(e=>{console.error(e);process.exitCode=1});

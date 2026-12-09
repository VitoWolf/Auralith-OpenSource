const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm');
const source=fs.readFileSync('Auralith/ui/performance.js','utf8');
let raf=0,timers=0,writes=0;
const ctx={requestAnimationFrame:()=>raf++,setTimeout:()=>timers++};
vm.createContext(ctx);
vm.runInContext(source+';globalThis.perf=AuralithPerf',ctx);
const p=ctx.perf,props=new Map(),el={textContent:'a',style:{getPropertyValue:k=>props.get(k)||'',setProperty:(k,v)=>{writes++;props.set(k,v)}}};
assert(p.scale(3840,300,2)*p.scale(3840,300,2)*3840*300<=300001);
assert.equal(p.scale(200,100,1),1);
p.next(()=>{},true);p.next(()=>{},false);assert.equal(raf,1);assert.equal(timers,1);
p.glow(el,.51,true);p.glow(el,.51,true);assert.equal(writes,1);assert.equal(props.get('--beat-opacity'),'0.35');p.glow(el,1,false);assert.equal(props.get('--beat-opacity'),'0');
p.text(el,'b');assert.equal(el.textContent,'b');
for(const name of ['app','auralith','chromatic','pro','foundation','palette'])new vm.Script(fs.readFileSync('Auralith/ui/'+name+'.js','utf8'));
console.log('PASS rendering helpers: bounded canvas, idle scheduling, no-op writes, beat glow and JS syntax');

const scratch={width:3840,height:2160};p.releaseCanvas(scratch);assert.deepEqual(scratch,{width:1,height:1});p.next(()=>{},true,250,30);assert.equal(timers,2);assert.equal(raf,1);console.log('PASS canvas backing-store release and throttled frame scheduling');

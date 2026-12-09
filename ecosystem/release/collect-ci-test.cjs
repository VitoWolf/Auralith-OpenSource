'use strict';
const assert=require('node:assert/strict'),{collect,targets}=require('./collect-ci.cjs'),sha='a'.repeat(40);
const groups=Object.fromEntries([...new Set(Object.values(targets).map(x=>x.workflow))].map((w,i)=>[w,{id:i+1,head_sha:sha,status:'completed',conclusion:'success'}]));
const jobs=Object.fromEntries(Object.entries(groups).map(([w,r])=>[r.id,[...new Set(Object.values(targets).filter(t=>t.workflow===w).flatMap(t=>t.jobs))].map(name=>({name,status:'completed',conclusion:'success'}))]));
function api(url){const w=Object.keys(groups).find(w=>url.includes('/workflows/'+w+'/'));if(w)return {workflow_runs:[{...groups[w],id:99,head_sha:'b'.repeat(40)},groups[w]]};const match=url.match(/\/runs\/(\d+)\/jobs/);return {jobs:jobs[Number(match[1])]}}
assert(collect(sha,'owner/repo',api).allCiPassed);
const mobile=groups['signature-mobile.yml'];mobile.status='in_progress';mobile.conclusion=null;jobs[mobile.id].find(j=>j.name==='ios').status='queued';jobs[mobile.id].find(j=>j.name==='ios').conclusion=null;
let result=collect(sha,'owner/repo',api);assert(result.ci.android);assert.equal(result.ci.ios,null);assert(!result.allCiPassed);
groups['signature-android-engine.yml'].conclusion='failure';result=collect(sha,'owner/repo',api);assert.equal(result.ci.androidIntegrated,null);assert(!result.allCiPassed);
groups['signature-foundation.yml'].conclusion='failure';result=collect(sha,'owner/repo',api);assert.equal(result.ci.foundation,null);
assert.throws(()=>collect('main','owner/repo',api));console.log('PASS exact commit CI evidence, independent matrix jobs and fail-closed missing results');

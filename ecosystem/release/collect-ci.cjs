'use strict';
const {execFileSync}=require('node:child_process');
const targets={
 foundation:{workflow:'signature-foundation.yml',jobs:['connect','container','desktop','archive'],whole:true},
 windows:{workflow:'signature-portable.yml',jobs:['portable'],whole:true},
 android:{workflow:'signature-mobile.yml',jobs:['android']},
 androidIntegrated:{workflow:'signature-android-engine.yml',jobs:['engine'],whole:true},
 ios:{workflow:'signature-mobile.yml',jobs:['ios']},
 macos:{workflow:'signature-desktop.yml',jobs:['desktop-macos']},
 linux:{workflow:'signature-desktop.yml',jobs:['desktop-linux']}
};
function evaluateJob(run,jobs,commit,target){
 if(!run||run.head_sha!==commit||!Number.isSafeInteger(run.id)||run.id<=0||!Array.isArray(jobs))return null;
 if(target.whole&&(run.status!=='completed'||run.conclusion!=='success'))return null;
 if(!target.jobs.every(name=>jobs.some(j=>j.name===name&&j.status==='completed'&&j.conclusion==='success')))return null;
 return {commit,conclusion:'success',runId:run.id};
}
function collect(commit,repo,api){
 if(!/^[a-f0-9]{40}$/.test(commit)||!/^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/.test(repo))throw Error('Expected exact commit and owner/repo');
 const runs=new Map(),jobs=new Map(),ci={},details={};
 for(const [key,target] of Object.entries(targets)){
  if(!runs.has(target.workflow)){
   const result=api('repos/'+repo+'/actions/workflows/'+target.workflow+'/runs?head_sha='+commit+'&per_page=100');
   const exact=(result.workflow_runs||[]).filter(r=>r.head_sha===commit).sort((a,b)=>b.id-a.id);
   runs.set(target.workflow,exact[0]||null);
  }
  const run=runs.get(target.workflow);
  if(run&&!jobs.has(run.id)){const result=api('repos/'+repo+'/actions/runs/'+run.id+'/jobs?filter=latest&per_page=100');jobs.set(run.id,result.jobs||[])}
  const list=run?jobs.get(run.id):[];
  ci[key]=evaluateJob(run,list,commit,target);
  details[key]={runId:run?.id??null,runStatus:run?.status??'missing',runConclusion:run?.conclusion??null,jobs:target.jobs.map(name=>{const job=list.find(j=>j.name===name);return {name,status:job?.status??'missing',conclusion:job?.conclusion??null}})};
 }
 return {commit,ci,details,allCiPassed:Object.values(ci).every(Boolean)};
}
if(require.main===module){
 try{const [commit,repo=process.env.GITHUB_REPOSITORY||'']=process.argv.slice(2);const api=endpoint=>JSON.parse(execFileSync('gh',['api',endpoint],{encoding:'utf8',maxBuffer:16*1024*1024}));const result=collect(commit,repo,api);console.log(JSON.stringify(result,null,2));if(!result.allCiPassed)process.exitCode=1}catch(e){console.error(e.message);process.exitCode=1}
}
module.exports={collect,evaluateJob,targets};

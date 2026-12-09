'use strict';
const fs=require('node:fs'),path=require('node:path');
const root=__dirname;
const ids=["windows-physical","desktop-physical","android-physical","apple-physical","cloud-live","mobile-catalog","handoff","update-channel","performance","security","engine-archive","release-approval"];
function evaluate(roadmap,evidence,expectedCommit){
 const issues=[];
 if(!Array.isArray(roadmap)||roadmap.length!==65||new Set(roadmap.map(x=>x.id)).size!==65||!Array.from({length:65},(_,i)=>i+1).every(id=>roadmap.some(x=>x.id===id)))issues.push('Invalid 65-feature roadmap');
 else for(const item of roadmap)if(item.status!=='accepted'||typeof item.acceptanceEvidence!=='string'||!item.acceptanceEvidence.trim())issues.push('Feature '+item.id+' '+item.name+': not accepted');
 if(!evidence||evidence.format!=='auralith-release-evidence-v1'||!(/^[a-f0-9]{40}$/).test(expectedCommit||'')||evidence.commit!==expectedCommit)issues.push('No exact candidate commit recorded');
 for(const name of ['foundation','windows','android','androidIntegrated','ios','macos','linux']){const c=evidence?.ci?.[name];if(!c||c.commit!==expectedCommit||c.conclusion!=='success'||!Number.isSafeInteger(c.runId)||c.runId<=0)issues.push('Missing same-commit CI: '+name)}
 for(const id of ids){const g=evidence?.gates?.find(x=>x.id===id);if(!g||g.status!=='accepted'||typeof g.evidence!=='string'||!g.evidence.trim())issues.push('Missing acceptance: '+id)}
 return {ready:issues.length===0,issues};
}
if(require.main===module){
 const supplied=process.argv.find(x=>x.startsWith('--evidence='))?.slice(11);const evidence=JSON.parse(fs.readFileSync(supplied||path.join(root,'evidence.json'),'utf8')),roadmap=JSON.parse(fs.readFileSync(path.join(root,'../roadmap.json'),'utf8'));
 const expected=process.argv.find(x=>/^--commit=/.test(x))?.slice(9)||process.env.GITHUB_SHA||'';
 const r=evaluate(roadmap,evidence,expected);
 console.log(JSON.stringify({candidate:expected||null,releaseReady:r.ready,blockers:r.issues},null,2));
 if(!r.ready&&!process.argv.includes('--report'))process.exitCode=1;
}
module.exports={evaluate,ids};

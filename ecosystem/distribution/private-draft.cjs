'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),{execFileSync}=require('node:child_process');
const REPO='VitoWolf/Auralith',STABLE='6ce88949f13cbd6adaf8af6a3d7bb63a5b4a3e97';
const names={
 android:['Auralith-Android-Integrated.apk','APK-SHA256.txt','COMMIT.txt','instrumentation.txt','network-report.txt','phone-layout.txt'],
 windows:['AuralithSignaturePreviewSetup.exe','INSTALLER-SHA256.txt','COMMIT.txt'],
 vivi:['Auralith-ViVi.apk','APK-SHA256.txt','COMMIT.txt','launch-report.txt','phone.png','tablet.png','Auralith-ViVi-Source.tar.gz']
};
function tagFor(platform,sha,run){
 if(!Object.hasOwn(names,platform)||!/^[a-f0-9]{40}$/.test(sha)||!/^[1-9][0-9]{0,19}$/.test(run))throw Error('Invalid validation archive identity');
 return 'internal-signature-'+platform+'-'+sha.slice(0,12)+'-'+run;
}
function assertDraft(r,tag,sha){
 if(!r||r.draft!==true||r.tag_name!==tag||r.target_commitish!==sha||!Number.isSafeInteger(r.id)||r.id<=0)throw Error('Refusing to edit a nonmatching or published release');
}
async function hash(file){const h=crypto.createHash('sha256');for await(const chunk of fs.createReadStream(file))h.update(chunk);return h.digest('hex')}
async function inventory(platform,dir,sha){
 const expected=names[platform];if(!expected)throw Error('Unknown platform');
 const files=[];
 for(const name of expected){
  const file=path.join(dir,name),s=fs.lstatSync(file);
  if(!s.isFile()||s.size<1||s.size>600000000||(name.endsWith('.txt')&&s.size>1048576))throw Error('Invalid asset: '+name);
  files.push({name,file,size:s.size,digest:'sha256:'+await hash(file)});
 }
 if(fs.readFileSync(path.join(dir,'COMMIT.txt'),'utf8').trim()!==sha)throw Error('Commit mismatch');
 if(platform==='android'){
  const local=fs.readFileSync(path.join(dir,'instrumentation.txt'),'utf8'),network=fs.readFileSync(path.join(dir,'network-report.txt'),'utf8'),phone=fs.readFileSync(path.join(dir,'phone-layout.txt'),'utf8');
  if(!/^OK \([0-9]+ tests?\)\r?$/m.test(local)||!/^OK \(3 tests\)\r?$/m.test(network)||!/^OK \(1 test\)\r?$/m.test(phone)||/FAILURES!!!|INSTRUMENTATION_FAILED|Process crashed|shortMsg=/.test(local+network+phone))throw Error('Missing passing Android test reports');
 }
 if(platform==='vivi'){
  const report=fs.readFileSync(path.join(dir,'launch-report.txt'),'utf8');
  if(!/^PASS phone launch\r?$/m.test(report)||!/^PASS tablet launch\r?$/m.test(report))throw Error('Missing ViVi phone/tablet launch evidence');
  for(const image of ['phone.png','tablet.png'])if(!fs.readFileSync(path.join(dir,image)).subarray(0,8).equals(Buffer.from('89504e470d0a1a0a','hex')))throw Error('Invalid screenshot');
 }
 const sum=fs.readFileSync(path.join(dir,expected[1]),'utf8').trim().match(/^([a-fA-F0-9]{64})\s+\*?([A-Za-z0-9._-]+)$/);
 if(!sum||sum[2]!==expected[0]||'sha256:'+sum[1].toLowerCase()!==files[0].digest)throw Error('Installer checksum mismatch');
 return files;
}
function gh(endpoint,method='GET',body){
 const args=['api','--method',method,'-H','X-GitHub-Api-Version: 2022-11-28',endpoint];
 if(body!==undefined)args.push('--input','-');
 return JSON.parse(execFileSync('gh',args,{encoding:'utf8',input:body===undefined?undefined:JSON.stringify(body),maxBuffer:20*1024*1024,stdio:['pipe','pipe','pipe']}));
}
function assetMatches(asset,file){return asset?.name===file.name&&asset.state==='uploaded'&&asset.size===file.size&&asset.digest===file.digest}
async function publish(platform,dir){
 const sha=process.env.GITHUB_SHA||'',run=process.env.GITHUB_RUN_ID||'',tag=tagFor(platform,sha,run);
 if(process.env.GITHUB_REPOSITORY!==REPO||process.env.GITHUB_REF!=='refs/heads/development/0.2.0'||!process.env.GH_TOKEN)throw Error('Not the authorized private development workflow');
 const base='repos/'+REPO;
 if(gh(base).private!==true)throw Error('Distribution requires private repository');
 if(gh(base+'/git/ref/heads/stable/0.1.9').object.sha!==STABLE)throw Error('Stable branch changed');
 const files=await inventory(platform,dir,sha);
 const matches=gh(base+'/releases?per_page=100').filter(r=>r.tag_name===tag);
 if(matches.length>1)throw Error('Ambiguous archive');
 let release=matches[0];
 if(!release){
  release=gh(base+'/releases','POST',{tag_name:tag,target_commitish:sha,name:'Internal validation only - '+platform+' - '+sha.slice(0,12),body:'Private test archive. Not a final release, not an update channel. Exact commit '+sha+'. Android/Windows physical acceptance and commercial catalog validation remain pending. Do not publish this draft.',draft:true,prerelease:true,make_latest:'false'});
 }
 assertDraft(release,tag,sha);
 // No upload URL supplied by the workflow or by repository content is trusted.
 const id=release.id;
 for(const file of files){
  release=gh(base+'/releases/'+id);assertDraft(release,tag,sha);
  const old=release.assets.find(x=>x.name===file.name);
  if(old){if(!assetMatches(old,file))throw Error('Existing asset differs; refusing overwrite: '+file.name);continue}
  const upload=new URL('https://uploads.github.com/repos/'+REPO+'/releases/'+id+'/assets');
  upload.searchParams.set('name',file.name);
  const result=await fetch(upload,{method:'POST',headers:{Authorization:'Bearer '+process.env.GH_TOKEN,Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28','Content-Type':'application/octet-stream','Content-Length':String(file.size)},body:fs.createReadStream(file.file),duplex:'half',redirect:'error',signal:AbortSignal.timeout(600000)});
  if(!result.ok)throw Error('Private draft asset upload failed: HTTP '+result.status);
  const asset=await result.json();if(!assetMatches(asset,file))throw Error('Uploaded asset digest mismatch: '+file.name);
 }
 release=gh(base+'/releases/'+id);assertDraft(release,tag,sha);
 if(!files.every(file=>release.assets.some(asset=>assetMatches(asset,file))))throw Error('Incomplete private archive');
 if(gh(base+'/git/ref/heads/stable/0.1.9').object.sha!==STABLE)throw Error('Stable branch changed');
 const url='https://github.com/'+REPO+'/releases/edit/'+encodeURIComponent(tag);
 const message='Verified private draft '+id+' (not published): '+url;
 console.log(message);
 if(process.env.GITHUB_STEP_SUMMARY)fs.appendFileSync(process.env.GITHUB_STEP_SUMMARY,'\n'+message+'\n');
}
if(require.main===module)publish(process.argv[2],process.argv[3]).catch(e=>{console.error(e.message);process.exitCode=1});
module.exports={tagFor,assertDraft,inventory,assetMatches};

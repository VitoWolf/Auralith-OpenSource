'use strict';
const assert=require('node:assert/strict'),fs=require('node:fs'),os=require('node:os'),path=require('node:path'),crypto=require('node:crypto'),{tagFor,assertDraft,inventory,assetMatches}=require('./private-draft.cjs');
(async()=>{
 const sha='a'.repeat(40),tag=tagFor('android',sha,'123');
 assert.equal(tag,'internal-signature-android-aaaaaaaaaaaa-123');
 assert.throws(()=>tagFor('stable',sha,'123'));
 assert.throws(()=>tagFor('android','main','123'));
 assert.throws(()=>assertDraft({draft:false,tag_name:tag,target_commitish:sha,id:1},tag,sha));
 assert.throws(()=>assertDraft({draft:true,tag_name:tag,target_commitish:'main',id:1},tag,sha));
 assertDraft({draft:true,tag_name:tag,target_commitish:sha,id:1},tag,sha);
 const dir=fs.mkdtempSync(path.join(os.tmpdir(),'auralith-draft-'));
 try{
  const name='Auralith-Android-Integrated.apk',data=Buffer.from('synthetic test only'),digest=crypto.createHash('sha256').update(data).digest('hex');
  fs.writeFileSync(path.join(dir,name),data);fs.writeFileSync(path.join(dir,'APK-SHA256.txt'),digest+'  '+name+'\n');fs.writeFileSync(path.join(dir,'COMMIT.txt'),sha+'\n');fs.writeFileSync(path.join(dir,'instrumentation.txt'),'OK (8 tests)\n');fs.writeFileSync(path.join(dir,'network-report.txt'),'OK (3 tests)\n');
  fs.writeFileSync(path.join(dir,'phone-layout.txt'),'OK (1 test)\n');
  const files=await inventory('android',dir,sha);assert.equal(files.length,6);assert(assetMatches({name,state:'uploaded',size:data.length,digest:'sha256:'+digest},files[0]));assert(!assetMatches({name,state:'uploaded',size:data.length,digest:'sha256:'+'b'.repeat(64)},files[0]));
  fs.writeFileSync(path.join(dir,'network-report.txt'),'FAILURES!!!\n');await assert.rejects(inventory('android',dir,sha));fs.writeFileSync(path.join(dir,'network-report.txt'),'OK (3 tests)\n');fs.writeFileSync(path.join(dir,name),'changed');await assert.rejects(inventory('android',dir,sha));
  const windows='AuralithSignaturePreviewSetup.exe';
  fs.writeFileSync(path.join(dir,windows),data);
  fs.writeFileSync(path.join(dir,'INSTALLER-SHA256.txt'),digest+'  '+windows+'\r\n');
  fs.writeFileSync(path.join(dir,'COMMIT.txt'),sha+'\r\n');
  const win=await inventory('windows',dir,sha);
  assert.equal(win.length,3);assert.equal(win[0].digest,'sha256:'+digest);
  assert.equal(tagFor('windows',sha,'123'),'internal-signature-windows-aaaaaaaaaaaa-123');
  fs.writeFileSync(path.join(dir,'COMMIT.txt'),'b'.repeat(40));await assert.rejects(inventory('windows',dir,sha));
  const vivi='Auralith-ViVi.apk';fs.writeFileSync(path.join(dir,vivi),data);fs.writeFileSync(path.join(dir,'APK-SHA256.txt'),digest+'  '+vivi+'\n');fs.writeFileSync(path.join(dir,'COMMIT.txt'),sha+'\n');fs.writeFileSync(path.join(dir,'launch-report.txt'),'PASS phone launch\nPASS tablet launch\n');for(const image of ['phone.png','tablet.png'])fs.writeFileSync(path.join(dir,image),Buffer.from('89504e470d0a1a0a','hex'));fs.writeFileSync(path.join(dir,'Auralith-ViVi-Source.tar.gz'),data);assert.equal((await inventory('vivi',dir,sha)).length,7);fs.writeFileSync(path.join(dir,'launch-report.txt'),'PASS phone launch\n');await assert.rejects(inventory('vivi',dir,sha));

 }finally{fs.rmSync(dir,{recursive:true,force:true})}
 console.log('PASS private draft identity, test evidence, checksum and no-overwrite guards');
})().catch(e=>{console.error(e);process.exitCode=1});

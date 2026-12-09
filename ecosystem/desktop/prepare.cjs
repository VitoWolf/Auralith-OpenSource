'use strict';
const fs=require('node:fs'),path=require('node:path');
const root=__dirname,web=path.join(root,'../connect/web'),dist=path.join(root,'dist');
function once(text,old,replacement){if(text.split(old).length!==2)throw Error('Desktop template changed: '+old);return text.replace(old,replacement)}
function prepare(){
 fs.mkdirSync(dist,{recursive:true});
 let html=fs.readFileSync(path.join(web,'player.html'),'utf8');
 html=once(html,'<html lang="it">','<html lang="it" data-desktop="true">');
 html=once(html,'<link rel="manifest" href="/manifest.webmanifest">','<meta name="referrer" content="no-referrer">');
 html=once(html,'<title>Auralith · Player Web</title>','<title>Auralith Signature Desktop</title>');
 html=once(html,'Signature · Player Web','Signature · Desktop');
 html=once(html,'<a href="/">Connect ↗</a>','<span class="desktop-tag">Locale · Offline</span>');
 html=once(html,'Player indipendente, senza account.','Applicazione desktop indipendente, senza account o server.');
 html=html.replace(/(href|src)="\/(style\.css|player\.css|player\.js|icon\.svg)"/g,'$1="$2"');
 if(/(?:src|href)="(?:https?:|\/)/.test(html))throw Error('Unexpected non-bundled asset');
 const assets=['style.css','player.css','player.js','icon.svg'];
 // Dedicated output: remove stale files, never write back into the Web source.
 for(const name of fs.readdirSync(dist))fs.rmSync(path.join(dist,name),{recursive:true,force:true});
 fs.writeFileSync(path.join(dist,'index.html'),html);
 for(const name of assets)fs.copyFileSync(path.join(web,name),path.join(dist,name));
 const iconDir=path.join(root,'src-tauri/icons');fs.mkdirSync(iconDir,{recursive:true});
 fs.copyFileSync(path.join(root,'../../Auralith/ui/auralith.png'),path.join(iconDir,'icon.png'));
 return {dist,html,assets};
}
if(require.main===module)prepare();
module.exports={prepare};

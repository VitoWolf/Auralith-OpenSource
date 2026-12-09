'use strict';
const cacheName='auralith-local-shell-v3',shell=['/player','/player.js','/player.css','/style.css','/icon.svg'];
self.addEventListener('install',e=>e.waitUntil(caches.open(cacheName).then(c=>c.addAll(shell)).then(()=>self.skipWaiting())));
self.addEventListener('activate',e=>e.waitUntil(caches.keys().then(keys=>Promise.all(keys.filter(k=>k.startsWith('auralith-local-shell-')&&k!==cacheName).map(k=>caches.delete(k)))).then(()=>self.clients.claim())));
self.addEventListener('fetch',e=>{const u=new URL(e.request.url);if(e.request.method!=='GET'||u.origin!==self.location.origin||u.search||!shell.includes(u.pathname))return;e.respondWith(fetch(e.request).catch(async()=>await caches.match(e.request,{cacheName})||Response.error()))});

/* Invisible resize hit targets over WebView2's edge-to-edge child window. */
(function(global){
'use strict';
const edges=['left','right','top','top-left','top-right','bottom','bottom-left','bottom-right'];
const valid=key=>edges.includes(key);
if(typeof module!=='undefined'&&module.exports){module.exports={edges,valid};return;}
let enabled=true;const handles=[];
const layer=document.createElement('div');layer.id='full-resize-layer';layer.setAttribute('aria-hidden','true');
for(const edge of edges){
 const el=document.createElement('div');el.className='full-resize-target resize-'+edge;el.dataset.resizeEdge=edge;
 el.addEventListener('pointerdown',e=>{if(!enabled||e.button!==0||!e.isPrimary||document.body.classList.contains('cinema')||document.body.classList.contains('island'))return;e.preventDefault();e.stopImmediatePropagation();send('resizeEdge',{edge})},{capture:true});
 handles.push(el);layer.append(el);
}
document.body.append(layer);
function state(on){enabled=!!on;layer.hidden=!enabled;}
global.chrome?.webview?.addEventListener('message',({data:d})=>{if(d.type==='fullResizeState')state(d.enabled)});
global.auralithResizeQA=()=>{const was=enabled;try{state(true);const w=innerWidth,h=innerHeight;const points=[[2,h/2],[w-2,h/2],[w/2,2],[5,5],[w-5,5],[w/2,h-2],[5,h-5],[w-5,h-5]];return handles.length===8&&handles.every((el,i)=>el.dataset.resizeEdge===edges[i]&&getComputedStyle(el).cursor.includes('resize')&&document.elementFromPoint(...points[i])===el)&&(()=>{state(false);return getComputedStyle(layer).display==='none'})()}finally{state(was)}};
})(typeof window!=='undefined'?window:globalThis);

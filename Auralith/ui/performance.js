/* Shared, allocation-light rendering helpers. No native dependency. */
const AuralithPerf=(()=>{
 const states=new WeakMap();let cachedSource=null,cachedImage=null;
 function text(el,value){if(el&&el.textContent!==String(value??''))el.textContent=String(value??'')}
 function css(el,key,value){if(el&&el.style.getPropertyValue(key)!==value)el.style.setProperty(key,value)}
 function scale(w,h,dpr,cap=300000){return Math.max(.25,Math.min(dpr||1,Math.sqrt(cap/Math.max(1,w*h))))}
 function next(fn,active=true,delay=250,maxFps=0){if(!active)setTimeout(()=>requestAnimationFrame(fn),delay);else if(maxFps>0)setTimeout(()=>requestAnimationFrame(fn),Math.max(0,1000/maxFps-4));else requestAnimationFrame(fn)}
 function releaseCanvas(c){if(c.width!==1||c.height!==1){c.width=1;c.height=1}}
 function quote(src){return src?'url("'+src.replace(/["\\]/g,'')+'")':''}
 function preblur(src){if(src===cachedSource)return cachedImage;cachedSource=src;cachedImage=new Promise(resolve=>{if(!src){resolve('');return}const im=new Image();if(/^https:\/\//i.test(src))im.crossOrigin='anonymous';im.onload=()=>{try{const c=document.createElement('canvas');c.width=c.height=96;const x=c.getContext('2d',{alpha:false});x.fillStyle='#101226';x.fillRect(0,0,96,96);const ratio=120/Math.min(im.naturalWidth,im.naturalHeight),w=im.naturalWidth*ratio,h=im.naturalHeight*ratio;x.filter='blur(8px)';x.drawImage(im,(96-w)/2,(96-h)/2,w,h);const data=c.toDataURL('image/jpeg',.72);releaseCanvas(c);resolve(data)}catch{resolve('')}};im.onerror=()=>resolve('');im.src=src});return cachedImage}
 function backdrop(el,src){if(!el)return;src=typeof src==='string'?src:'';if(states.get(el)===src)return;states.set(el,src);el.dataset.preblurred='false';el.style.backgroundImage=(el.id==='back'||el.classList?.contains('cin-bg'))?'':quote(src);if(el.id==='back')css(el,'--original-art',quote(src)||'none');if(!src)return;preblur(src).then(result=>{if(states.get(el)!==src||!result)return;el.style.backgroundImage=quote(result);el.dataset.preblurred='true'})}
 function glow(el,level,enabled){if(!el)return;const value=enabled?Math.round(Math.max(0,Math.min(1,Number(level)||0))*20)/20:0;css(el,'--beat-opacity',String(value*.7));}
 return {text,css,scale,next,backdrop,glow,prefilter:preblur,releaseCanvas};
})();

// Every interactive surface, including hover, uses exactly one logical rectangle.
// Neither DPR rounding nor browser letterboxing is allowed to move the hit target.
let stage={},boxes={},cinema=false,hover='',pressed='',focusKey='',lastInput=0;
let toast='',toastUntil=0, lastSize='';
const isNative=()=>!!(document.fullscreenElement||document.webkitFullscreenElement);
const expanded=()=>cinema||isNative();
function tip(message){
 toast=message;toastUntil=now()+3.4;announce(message);refresh()
}
function toggleCinema(on){
 cinema=on;resize();tip(on?'Window mode · F11 for browser fullscreen':'Standard view')
}
function syncScreen(){
 if(isNative())cinema=false;
 resize();refresh()
}
async function full(){
 if(cinema){toggleCinema(false);return}
 const root=document.documentElement;
 if(isNative()){
   const exit=document.fullscreenElement?document.exitFullscreen:document.webkitExitFullscreen;
   try{await exit.call(document)}
   catch{tip('Press Esc to exit fullscreen.')}
   syncScreen();return
 }
 const fn=root.requestFullscreen||root.webkitRequestFullscreen;
 if(typeof fn!=='function'||document.fullscreenEnabled===false){toggleCinema(true);return}
 try{
   // Request immediately on the trusted key/click event, without awaiting audio.
   const op=fn.call(root);
   if(op?.then)await op;
   if(!isNative()&&op?.then){toggleCinema(true);return}
   syncScreen()
 }catch{if(!isNative())toggleCinema(true)}
}
function orbitHit(id,x,y,w,h,r=12){
 const el=$(id),{k,ox,oy}=stage;
 boxes[id]={x,y,w,h,r};
 Object.assign(el.style,{left:(ox+x*k)+'px',top:(oy+y*k)+'px',width:w*k+'px',height:h*k+'px',borderRadius:r*k+'px'})
}
function placeOrbit(){
 const vw=hud.clientWidth||innerWidth,vh=hud.clientHeight||innerHeight;
 if(!vw||!vh)return;
 const ar=vw/vh,big=expanded();
 mobile=ar<1.13;
 let w=mobile?860:clamp(ar*850,1370,1640),h=mobile?1510:850;
 if(setup){w=mobile?860:1600;h=mobile?1360:900}
 else if(closed){w=mobile?860:1440;h=mobile?1120:850}
 else if(filmStart!=null&&!replaying&&!showing777){w=1600;h=900}
 const k=Math.min(vw/w,vh/h),ox=(vw-w*k)/2,oy=(vh-h*k)/2;
 stage={vw,vh,k,ox,oy,w,h,big,ar};boxes={};
 if(setup){layoutSetup();return}
 if(filmStart!=null){
    if(replaying)stage.field=[0,mobile?243:42,w,h-(mobile?520:81)];
    if(showing777)stage.field=[0,mobile?243:38,w,h-(mobile?520:89)];
    if(mobile&&(replaying||showing777))orbitHit('back',604,44,208,72,36);
    else orbitHit('back',w-209,29,174,52,26);
    return
 }
 if(closed){
   const cx=w/2,cy=h/2,u=mobile?1.36:1;
   for(const [id,y,d]of [['resume',-34,69],['restart',50,58],['motion',121,58]])
     orbitHit(id,cx-192*u,cy+y*u,384*u,d*u,16*u);
   return
 }
 const gap=big?16:48,top=big?14:24;
 if(mobile){
   orbitHit('vol',579,21,72,72,36);orbitHit('full',665,21,72,72,36);orbitHit('out',751,21,72,72,36);
   orbitHit('settings',34,114,215,70,23);orbitHit('soundSettings',259,114,225,70,23);
   orbitHit('music',494,114,73,70,23);orbitHit('play',577,114,73,70,23);orbitHit('replay',660,114,166,70,23);
   const y=big?872:882;
   stage.field=[0,big?184:190,860,650];
   stage.card=[23,y,814,1490-y];
   quantities.forEach((n,i)=>orbitHit('balls'+n,58+151*i,y+95,139,78,19));
   orbitHit('less',60,y+209,81,76,19);orbitHit('more',345,y+209,81,76,19);
   orbitHit('drop',57,y+322,746,104,26);
 }else{
   const right=w-gap,bar=big?67:93;
   let a=right;
   for(const [id,b]of [['out',48],['full',149],['vol',48],['soundSettings',156],['settings',168]]){
     a-=b;orbitHit(id,a,top,b,48,16);a-=11
   }
   stage.wallet=a-18;
   orbitHit('play',gap+239,top+4,68,40,14);
   orbitHit('music',gap+317,top+4,103,40,14);
   const x=gap,y=big?88:119,d=big?741:695;
   stage.card=[x,y,360,d];
   stage.field=[x+374,bar+5,w-gap*2-374,850-bar-(big?8:23)];
   const lift=big?14:0;
   quantities.forEach((n,i)=>orbitHit('balls'+n,x+26+63*i,y+165+lift,56,54,15));
   orbitHit('less',x+26,y+280+lift,54,54,15);orbitHit('more',x+280,y+280+lift,54,54,15);
   orbitHit('drop',x+26,y+417+lift,308,69,19);
   orbitHit('replay',x+206,y+d-161,128,37,12)
 }
 const name=big?'Exit fullscreen (F)':'Fullscreen (F)';
 $('full').title=name;$('full').setAttribute('aria-label',name);
 $('full').setAttribute('aria-pressed',String(big))
}
function resize(){
 const w=hud.clientWidth||innerWidth,h=hud.clientHeight||innerHeight;
 if(!w||!h)return;
 const d=Math.min(2.5,Math.max(1,devicePixelRatio||1),Math.sqrt(8400000/(w*h)));
 const size=[w,h,d].join('/');
 if(size!==lastSize){
    lastSize=size;view.width=Math.round(w*d);view.height=Math.round(h*d)
 }
 scale=d;placeOrbit();refresh()
}
function bindOrbit(){
 const changed=()=>{lastInput=now();refresh()};
 const target=e=>{
   const id=e.target?.id;
   return boxes[id]&&!$(id).disabled&&!$(id).hidden?id:''
 };
 addEventListener('pointerover',e=>{hover=e.pointerType==='touch'?'':target(e);changed()});
 addEventListener('pointerout',e=>{if(e.target?.id===hover){hover='';changed()}});
 addEventListener('pointerdown',e=>{
   if(e.isPrimary!==false&&e.button===0&&e.target?.tagName==='BUTTON'&&!e.target.disabled)unmute();
   pressed=target(e);focusKey='';changed()
 },{capture:true,passive:true});
 addEventListener('pointerup',e=>{pressed='';hover=e.pointerType==='touch'?'':target(e);changed()});
 for(const type of ['pointercancel','blur'])addEventListener(type,()=>{pressed='';hover='';changed()});
 addEventListener('focusin',e=>{focusKey=e.target?.matches?.(':focus-visible')?target(e):'';changed()});
 addEventListener('focusout',()=>{focusKey='';changed()});
 for(const event of ['fullscreenchange','webkitfullscreenchange'])document.addEventListener(event,syncScreen);
 for(const event of ['fullscreenerror','webkitfullscreenerror'])document.addEventListener(event,()=>{if(!isNative()&&!cinema)toggleCinema(true)});
 window.visualViewport?.addEventListener('resize',resize);
 if(typeof ResizeObserver==='function')new ResizeObserver(resize).observe(hud)
}
function paintFeedback(t){
 const id=pressed||hover||focusKey,box=boxes[id];
 if(box&&!$(id).hidden&&!$(id).disabled&&id!=='oddsPct'){
   const {x,y,w,h,r}=box;
   const u=state.lite?1:ease((t-lastInput)/.12);
   c.save();
   const ink=id==='drop'?'#fff1bc':'#d8d1ff';
   rr(x+1,y+1,w-2,h-2,Math.max(0,r-1),pressed?'#0805204d':'#dcd3ff15',ink,mobile?3:1.85);
   if(!pressed&&u<1){
     c.clip();rr(x,y,w,h,0,horiz(x-w+u*w*2,w,'#ffffff00','#ffffff25','#ffffff00'))
   }
   c.restore();
   if(u<1)refresh()
 }
 if(toast&&t<toastUntil&&stage.card){
   const cx=mobile?boxes.replay.x+boxes.replay.w/2:boxes.full.x+boxes.full.w/2;
   const cy=mobile?boxes.replay.y+boxes.replay.h/2:boxes.full.y+boxes.full.h+26;
   const label=cinema?(mobile?'Window':'F11 for fullscreen'):isNative()?'Esc':'Standard';
   if(!mobile||$('replay').hidden){
     const r=mobile?78:94,hh=mobile?54:36;
     rr(cx-r,cy-hh/2,r*2,hh,hh/2,'#171431fa','#a89de8');
     text(label,cx,cy,mobile?23:15,'#ffffff','center',600);
   }
   refresh()
 }
}
function refresh(){if(!queue)queue=requestAnimationFrame(draw)}
function draw(){
 queue=0;const t=now();
 if(!stage.w)return;
 if(locked||duringTail()&&!closed&&!setup&&filmStart==null){
    state.p=started.read(t)/state.batch.duration;
    if(state.p>=1&&locked)settle()
 }
 const elapsed=filmStart?.read(t);
 if(filmStart!=null&&elapsed>=(showing777?hoonDuration:replaying?2*state.last.duration+orbitTail(state.last):15)){
    quiet();filmStart=null;replaying=false;showing777=false;controls()
 }
 const {vw,vh,k,ox,oy,w,h}=stage;
 drawTo(view,1);c.setTransform(view.width/vw,0,0,view.height/vh,0,0);
 c.save();
 orbitSky(vw,vh,t,state.lite);
 if(closed)rr(0,0,vw,vh,0,'#07071945');
 c.translate(ox,oy);c.scale(k,k);
 if(setup)paintSetup(t);
 else if(closed)orbitMenu(t);
 else if(showing777)hoonTheatre(elapsed);
 else if(replaying)orbitReplay(elapsed);
 else if(filmStart!=null){
    if(imgs.every(img=>img.naturalWidth>0))movie(imgs[0],imgs[1],elapsed);
    orbitControl('back','Close','close',17)
 }else orbitCabinet(t);
 paintFeedback(t);
 c.restore();
 if(document.hidden)return;
 if(locked||filmStart!=null||!setup&&!closed&&(duringTail()||!state.lite))refresh()
}

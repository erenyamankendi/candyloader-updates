const view=document.getElementById('view'),hud=document.getElementById('hud'),liveText=document.getElementById('state');
const state={cash:1250,bet:50,count:1,batch:null,path:'',p:0,vol:2,last:null,lite:matchMedia('(prefers-reduced-motion: reduce)').matches};
const choices=[10,20,50,100,200,500,1000];
let queue=0,scale=1,mobile=false,layer,round=0,started=0,filmStart=null,closed=false,replaying=false;
let locked=false;
const imgs=[new Image(),new Image()];
const $=id=>document.getElementById(id);
const now=()=>performance.now()/1000;
function announce(msg){liveText.textContent=msg}
function volume(){
 unmute();state.vol=(state.vol+2)%3;
 if(master)master.gain.setTargetAtTime(level(),audio.currentTime,.012);
 announce(['Ses kapalı','Ses kısık','Ses açık'][state.vol]);
 if(filmStart==null)cue('click');controls();refresh()
}
function selectBalls(n){
 if(setup||locked||closed||filmStart!=null||!quantities.includes(n))return;
 unmute();state.count=n;quote()
}
function quote(){
 state.error='';cue('click');
 announce(state.count+' top, top başına '+money(state.bet)+', toplam '+money(orderTotal())+'. '+estimateError(state.bet,state.count,state.cash));
 controls();refresh()
}
function change(dir){
 if(setup||locked||closed||filmStart!=null)return;
 unmute();state.bet=choices[clamp(choices.indexOf(state.bet)+dir,0,choices.length-1)];
 quote()
}
function drop(){
 if(setup||locked||closed||filmStart!=null)return;
 unmute();state.error=estimateError(state.bet,state.count,state.cash);
 if(state.error){announce(state.error);refresh();return}
 const batch=makeBatch(state.bet,state.count,state.cash);
 state.batch=batch;state.path=batch.balls[0].path;state.cash+=batch.win-batch.bet;
 state.p=0;locked=true;round++;started=startClock();
 roundAudio(batch,1,started.origin);
 announce(batch.count+' top düşüyor. Toplam '+money(batch.bet));controls();refresh()
}
function roundAudio(batch,slow,origin){
 // One representative contact per beat. Never stack ten copies of a single sound.
 cue('launch',0,0,1,origin);
 const variation=[1,2,4,3,2,1,4,2,3,1,2,4],contacts=[];
 for(const [index,b] of batch.balls.entries()){
   let pos=0;
   for(let j=0;j<12;j++){
     contacts.push({t:index*spacing+(j+1)*3/13,pan:pos/36,name:'peg'+variation[(j+index+3*(round-1))%12]});
     pos+=b.path[j]==='R'?1:-1
   }
   contacts.push({name:'land',pan:pos/36,t:index*spacing+3})
 }
 let lastTime=-1;
 for(const h of contacts.sort((a,b)=>a.t-b.t)){
   if(h.name==='land'){cue(h.name,h.pan,h.t*slow,batch.count===1?1:.57,origin);continue}
   if(h.t-lastTime<.121)continue;
   if(h.t>2.91&&Math.abs(h.t-3-Math.round((h.t-3)/spacing)*spacing)<.063)continue;
   cue(h.name,h.pan,h.t*slow,batch.count===1?1:.68,origin);lastTime=h.t
 }
 if(batch.win>batch.bet)cue('lift',0,batch.duration*slow,1,origin)
}
function settle(){
 if(!locked)return;
 locked=false;state.p=Math.max(1,state.p);state.last=state.batch;
 announce('Ödeme '+money(state.last.win)+'. Net '+money(state.last.win-state.last.bet)+'. Nakit '+money(state.cash));
 controls()
}
function film(replay=false){
 if(setup||locked||closed||(replay&&!state.last))return;
 unmute();quiet();
 if(filmStart==null){
    replaying=replay;filmStart=startClock();
    if(replaying){
      roundAudio(state.last,2,filmStart.origin);
      announce('Son turun yavaş çekimi. Bakiye değişmez. Çıkış için Esc.')
    }else{cue('trailer',0,0,1,filmStart.origin);announce('Nocturne. Çıkış için Esc.')}
 }else {filmStart=null;replaying=false}
 controls();refresh()
}
function close(){
 if(filmStart!=null){film();return}
 unmute();quiet();
 closed=!closed;if(closed){settle();state.p=2}else cue('open');
 controls();refresh()
}
function reset(){if(!closed)return;Object.assign(state,{cash:1250,bet:50,count:1,batch:null,path:'',p:0,last:null,error:''});round=0;close()}
function motion(){
 if(!closed)return;
 state.lite=!state.lite;
 announce(state.lite?'Sade efektler':'Canlı efektler');
 cue('click');controls();refresh()
}
function full(){
 if(document.fullscreenElement)document.exitFullscreen().catch(()=>{});
 else if(document.documentElement.requestFullscreen)document.documentElement.requestFullscreen().catch(()=>{})
}
function controls(){
 const playing=filmStart!=null;
 for(const id of ['less','more','drop','vol','out','play','replay','full','resume','restart','back']){
    let b=$(id);
    b.hidden=playing?id!=='back':closed?!['resume','restart'].includes(id):['resume','restart','back'].includes(id);
    b.disabled=locked&&['play','drop','less','more'].includes(id)||id==='less'&&state.bet===10||id==='more'&&state.bet===1000;
 }
 $('replay').hidden=playing||closed||locked||!state.last;
 for(const n of quantities){
   const b=$('balls'+n);b.hidden=playing||closed;b.disabled=locked;
   b.setAttribute('aria-pressed',String(n===state.count));
 }
 $('motion').hidden=!closed||playing;
 $('motion').setAttribute('aria-pressed',String(!state.lite));
 $('motion').title=state.lite?'Canlı efektleri aç':'Efektleri sadeleştir';
 backPlacement();
 $('vol').title=['Ses aç','Sesi kapat','Sesi kıs'][state.vol];
 $('drop').setAttribute('aria-label',state.count+' top bırak, toplam '+money(orderTotal()));
 if(playing&&!replaying)$('back').classList.add('fade');else $('back').classList.remove('fade')
 setupControls()
}
function backPlacement(){
 const [x,y,w,h]=replaying?(mobile?[548,31,273,75]:[1345,38,213,55]):(mobile?[270,828,320,78]:[674,815,252,58]);
 const F=mobile?860:W,G=mobile?1360:H;
 Object.assign($('back').style,{top:y/G*100+'%',left:x/F*100+'%',width:w/F*100+'%',height:h/G*100+'%'})
}
function resize(){
 mobile=innerHeight>innerWidth*1.12;
 const F=mobile?860:W,G=mobile?1360:H,k=Math.min(innerWidth/F,innerHeight/G);
 hud.style.width=F*k+'px';hud.style.height=G*k+'px';
 scale=clamp(Math.max(1.05,k*devicePixelRatio),1,2.4);
 view.width=Math.round(F*scale);view.height=Math.round(G*scale);layer=mobile?surface(W,H,scale):null;
 const hit={less:[240,398,55,59],more:[458,398,55,59],drop:[235,483,283,71],vol:[1262,96,55,55],out:[1324,96,55,55],play:[761,102,147,43],full:[923,101,47,46],resume:[621,518,358,68],restart:[621,604,358,58],back:[674,815,252,58]};
 if(mobile)Object.assign(hit,{less:[51,887,68,74],more:[323,887,68,74],drop:[43,986,356,93],vol:[675,18,78,76],out:[765,18,78,76],play:[320,20,200,67],full:[550,18,77,76],resume:[185,652,490,91],restart:[185,768,490,78],back:[270,828,320,78]});
 Object.assign(hit,mobile?{less:[34,1004,70,73],more:[327,1004,70,73],drop:[33,1141,365,82],resume:[185,737,490,91],restart:[185,853,490,78]}:{less:[235,409,56,56],more:[462,409,56,56],drop:[235,516,283,63]});
 countBoxes(mobile).forEach((box,i)=>hit['balls'+quantities[i]]=box);
 hit.replay=mobile?[406,1256,418,80]:[606,102,142,43];
 if(mobile)hit.play=[36,1256,339,80];
 hit.motion=mobile?[185,950,490,77]:[621,677,358,56];
 for(const [id,[x,y,w,h]]of Object.entries(hit))Object.assign($(id).style,{top:y/G*100+'%',left:x/F*100+'%',width:w/F*100+'%',height:h/G*100+'%'});
 backPlacement();layoutSetup();refresh()
}
function refresh(){if(!queue)queue=requestAnimationFrame(draw)}
function replayMark(x,y,z){
 c.save();c.translate(x,y);c.scale(z,z);
 c.beginPath();c.arc(0,0,7,-pi*.81,pi*.92);paint(null,foam,1.8);
 stroke('M-6 -10 L-6 -4 L0 -4',foam,1.8);
 c.restore()
}
function extras(){
 rr(761,102,147,43,23,'#132e31','#68827b9b',1.1);stroke('M779 116 L779 131 L791 123.5 Z',null,0,gold);
 text('Filmi izle',846,123,16,cream,'center',600);
 stroke('M936 120 V114 H943 M955 120 V114 H948 M936 128 V134 H943 M955 128 V134 H948',cream,2);
 if(!mobile)setupEntry();
 if(!mobile&&!$('replay').hidden){
   rr(606,102,142,43,22,'#153735','#49867f',1.1);
   replayMark(630,123,1);text('Tekrar izle',689,123,16,foam,'center',600)
 }
}
// The replay samples the completed path. Never generate a new path, settle a round or mutate the wallet here.
function replayFrame(elapsed){
 const final=state.last,span=2*final.duration,p=elapsed/span;
 const snapshot={...state,p,error:'',bet:final.unit,count:final.count,batch:final,profile:final.profile,last:p>=1?final:null};
 const [x,y]=position(snapshot.path,p);
 const multi=final.count>1,follow=state.lite?0:ease(elapsed/.85)*ease((span+.88-elapsed)/1.1);
 const w=mobile?860:W,h=mobile?1360:H,z=multi?(mobile?1:1+.32*follow):mobile?1+follow*.95:1+follow*1.17;
 const cx=clamp(mix(mobile?X:W/2,multi?X:x,follow*.76),w/(2*z),W-w/(2*z));
 const cy=mix(mobile?476:450,multi?470:clamp(y+40,260,635),follow*.86);
 drawTo(view,scale);
 rr(0,0,w,h,0,'#061c20');
 c.save();c.translate(w/2,h/2);c.scale(z,z);c.translate(-cx,-cy);
 if(mobile){c.beginPath();c.rect(554,165,844,644);c.clip()}
 multiLive(imgs[0],snapshot,elapsed);c.restore();
 if(mobile)rr(0,0,w,156,0,vert(0,156,'#061c20','#061c20de','#061c2000'));
 const py=mobile?40:38,fs=mobile?23:16;
 rr(42,py,mobile?430:309,54,27,'#072427f7','#54837c');
 circ(71,py+27,5,foam);text('TEKRAR   /   0,5×',92,py+27,fs,foam,'left',700);
 text(multi?final.count+' TOP':String(Math.min(12,Math.floor(p*13))).padStart(2,'0')+' / 12',mobile?440:325,py+27,fs,gold,'right',600);
 if(mobile){
   rr(0,h-135,w,135,0,vert(h-135,135,'#061c2000','#061c20fa','#061c20'));
   text('Son tur   ·   '+money(final.bet)+'   ·   '+(p<1?'Yavaş çekim':multi?'Ödeme '+money(final.win):capText(final.slot)),430,h-69,26,cream,'center',600)
 }
 rr(42,h-27,w-84,4,2,'#294749');rr(42,h-27,(w-84)*clamp(p),4,2,foam)
}
function menu(){
 c.drawImage(imgs[1],0,0,W,H);rr(0,0,W,H,0,'#011a1bc5');
 brand(696,218,1.1);title(800,361,1.8);
 rr(621,518,358,68,14,foam);text('Devam et',800,552,24,'#042b27','center',700);
 rr(621,604,358,58,14,'#061d21','#527368');text('Önizlemeyi sıfırla',800,633,20,cream,'center');
 rr(621,677,358,56,14,'#071f22','#527368');
 text('Canlı efektler',645,705,18,cream);
 rr(894,691,58,28,14,state.lite?'#385657':foam);
 circ(state.lite?908:938,705,10,state.lite?cream:'#083a33');
 text('Bu çevrimdışı demoda yalnızca sanal oyun parası kullanılır.',800,779,17,muted,'center')
}
function draw(){
 queue=0;let t=now();if(!imgs.every(i=>i.naturalWidth>0))return;
 if(setup){paintSetup(t);return}
 if(locked||state.path&&state.p<1.31&&!closed&&filmStart==null){
    state.p=started.read(t)/state.batch.duration;
    if(state.p>=1&&locked)settle()
 }
 const elapsed=filmStart?.read(t);
 if(filmStart!=null&&elapsed>=(replaying?2*state.last.duration+1.25:15)){quiet();filmStart=null;replaying=false;controls()}
 if(replaying){replayFrame(elapsed);refresh();return}
 let dest=mobile?layer:view;
 drawTo(dest,scale);c.clearRect(0,0,W,H);
 if(filmStart!=null){movie(imgs[0],imgs[1],elapsed);refresh()}
 else if(closed)menu();
 else {multiLive(imgs[0],state,t);extras();if(locked||state.path&&state.p<1.31)refresh()}
 if(mobile){
    drawTo(view,scale);rr(0,0,860,1360,0,'#041b1d');
    const crop=(x,y,w,h,a,b,r,s)=>c.drawImage(layer,x*scale,y*scale,w*scale,h*scale,a,b,r,s);
    if(closed)crop(215,45,1170,870,-369,85,1598,1190);
    else if(filmStart!=null)crop(0,0,W,H,0,352,860,484);
    else{
      crop(202,86,1196,78,0,0,860,110);crop(217,93,245,60,10,20,265,65);
      rr(287,3,570,101,0,'#0d2426');setupEntry();crop(921,100,49,51,550,18,77,76);crop(1264,98,114,54,676,16,173,78);
      crop(552,164,846,650,0,110,860,660);
      crop(215,373,325,216,7,957,418,278);crop(215,597,325,198,435,957,418,255);
      text('Top sayısı',42,892,29,cream);countKeys(state,locked,true);
      rr(0,774,860,71,0,'#071f22');text('Nakit  '+(locked?'…':money(state.cash)),45,807,29,cream);text('Plinko',815,808,40,gold,'right','italic 700','Georgia');
      rr(36,1256,339,80,40,'#153735','#49867f',1.5);text('Filmi izle',206,1296,27,gold,'center',600);
      if($('replay').hidden)text(standardProfile(weights)?'ÖNİZLEME':'ÖZEL ORANLAR',615,1296,20,muted,'center',600,'Arial',3);
      else {rr(406,1256,418,80,40,'#153735','#49867f',1.5);replayMark(513,1296,1.75);text('Son turu izle',637,1296,27,foam,'center',600)}
    }
 }
}
for(let [i,fn] of Object.entries({drop,less:()=>change(-1),more:()=>change(1),out:close,resume:close,restart:reset,motion,vol:volume,replay:()=>film(true),play:()=>film(),back:()=>film(),full})){
 const button=$(i);
 button.onclick=e=>{if(e?.detail>0)button.blur();fn()}
}
for(const n of quantities)$('balls'+n).onclick=e=>{if(e?.detail>0)$('balls'+n).blur();selectBalls(n)};
// Start the device on the press. Only the later click commits an action.
addEventListener('pointerdown',e=>{
 if(e.isPrimary!==false&&e.button===0&&e.target?.tagName==='BUTTON'&&!e.target.disabled)unmute()
},{capture:true,passive:true});
addEventListener('keydown',e=>{
 if(e.altKey||e.ctrlKey||e.metaKey||e.repeat)return;
 if(setup){
   if(e.key==='Escape'){e.preventDefault();finishSetup(false)}
   else if(e.target!==$('oddsPct')&&(e.code==='KeyA'||e.code==='KeyS'))$(e.code==='KeyA'?'tabOdds':'tabSound').onclick()
   else if(e.code==='KeyM'&&setup.tab==='sound'){setup.notice='';volume()}
   return
 }
 if(e.key==='Escape'){close();return}
 if(closed)return;
 if(e.code==='KeyA'||e.code==='KeyS'){openSetup(e.code==='KeyS'?'sound':'odds');return}
 if(['1','2','3','5','0'].includes(e.key))selectBalls(e.key==='0'?10:Number(e.key));
 if(e.code==='KeyM')volume();if(e.code==='KeyF')full();if(e.code==='KeyV')film();
 if(e.code==='KeyR')film(true);
 if(e.key==='ArrowRight'||e.key==='+')change(1);if(e.key==='ArrowLeft'||e.key==='-')change(-1);
 if(e.code==='Space'&&document.activeElement.tagName!=='BUTTON'){e.preventDefault();drop()}
});
addEventListener('resize',resize);
document.addEventListener('visibilitychange',()=>{if(document.hidden){if(setup){quiet();setup.test=null}else if(filmStart!=null)film();else if(locked){quiet();settle();state.p=2}}refresh()});
bindSetup();
for(let i=0;i<2;i++){imgs[i].onload=refresh;imgs[i].src=ART[i]}
controls();resize()

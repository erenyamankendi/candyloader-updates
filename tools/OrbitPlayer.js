const view=document.getElementById('view'),hud=document.getElementById('hud'),liveText=document.getElementById('state');
const state={cash:1250,bet:50,count:1,batch:null,path:'',p:0,vol:2,last:null,lite:matchMedia('(prefers-reduced-motion: reduce)').matches};
const choices=[10,20,50,100,200,500,1000];
let queue=0,scale=1,mobile=false,layer,round=0,started=0,filmStart=null,closed=false,replaying=false;
let locked=false;
const imgs=ART.map(()=>new Image());
const $=id=>document.getElementById(id);
const now=()=>performance.now()/1000;
function announce(msg){liveText.textContent=msg}
function volume(){
 unmute();state.vol=(state.vol+2)%3;
 if(master)master.gain.setTargetAtTime(level(),audio.currentTime,.012);
 announce(['Sound off','Sound low','Sound on'][state.vol]);
 if(filmStart==null)cue('click');controls();refresh()
}
function selectBalls(n){
 if(setup||locked||closed||filmStart!=null||!quantities.includes(n))return;
 unmute();state.count=n;quote()
}
function quote(){
 state.error='';cue('click');
 announce(state.count+' balls, per ball '+money(state.bet)+', total '+money(orderTotal())+'. '+estimateError(state.bet,state.count,state.cash));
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
 if(gotJackpot(state.batch)&&duringTail())quiet();
 state.batch=batch;state.path=batch.balls[0].path;state.cash+=batch.win-batch.bet;
 state.p=0;locked=true;round++;started=startClock();
 roundAudio(batch,1,started.origin);
 announce(batch.count+' balls falling. Total '+money(batch.bet));controls();refresh()
}
function roundAudio(batch,slow,origin){
 // One representative contact per beat. Never stack ten copies of a single sound.
 cue('launch',0,0,1,origin);
 const variation=[1,2,4,3,2,1,4,2,3,1,2,4],contacts=[];
 for(const [index,b] of batch.balls.entries()){
   let pos=0;
   for(let j=0;j<12;j++){
     contacts.push({t:index*spacing+(j+1)*3/13,pan:pos/36,name:'peg'+variation[(j+index+3*Math.max(0,round-1))%12]});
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
 if(gotJackpot(batch))cue('jackpot',0,batch.duration*slow,1,origin);
 else if(batch.win>batch.bet)cue('lift',0,batch.duration*slow,1,origin)
}
function settle(){
 if(!locked)return;
 locked=false;state.p=Math.max(1,state.p);state.last=state.batch;
 announce((gotJackpot(state.last)?'Jackpot 777. 20× multiplier. ':'')+'Payout '+money(state.last.win)+'. Net '+money(state.last.win-state.last.bet)+'. Cash '+money(state.cash));
 controls()
}
function film(replay=false,demo=false){
 if(setup||locked||closed||(replay&&!state.last))return;
 unmute();quiet();
 if(filmStart==null){
    showing777=demo;replaying=replay;filmStart=startClock();
    if(showing777){
      roundAudio(hoonDemo,1,(filmStart.origin??audio?.currentTime??0)+hoonLead);
      announce('HOON · 20× showcase. Virtual balance unchanged. Esc to exit.')
    }else if(replaying){
      roundAudio(state.last,2,filmStart.origin);
      announce('Slow-motion replay. Balance unchanged. Esc to exit.')
    }else{cue('trailer',0,0,1,filmStart.origin);announce('Nocturne. Esc to exit.')}
 }else {filmStart=null;replaying=false;showing777=false}
 controls();refresh()
}
function close(){
 if(filmStart!=null){film();return}
 unmute();quiet();
 closed=!closed;if(closed){settle();state.p=3}else cue('open');
 controls();refresh()
}
function reset(){if(!closed)return;Object.assign(state,{cash:1250,bet:50,count:1,batch:null,path:'',p:0,last:null,error:''});round=0;close()}
function motion(){
 if(!closed)return;
 state.lite=!state.lite;
 announce(state.lite?'Reduced effects':'Visual effects');
 cue('click');controls();refresh()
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
 $('motion').title=state.lite?'Enable visual effects':'Reduce visual effects';
 $('vol').title=['Enable sound','Mute sound','Lower sound'][state.vol];
 $('drop').setAttribute('aria-label',state.count+' balls, total '+money(orderTotal()));
 if(playing&&!replaying)$('back').classList.add('fade');else $('back').classList.remove('fade')
 setupControls();cycleScore();placeOrbit()
}
for(let [i,fn] of Object.entries({drop,less:()=>change(-1),more:()=>change(1),out:close,resume:close,restart:reset,motion,vol:volume,replay:()=>film(true),play:()=>film(false,true),back:()=>film(),full})){
 const button=$(i);
 button.onclick=e=>{if(e?.detail>0)button.blur();fn()}
}
for(const n of quantities)$('balls'+n).onclick=e=>{if(e?.detail>0)$('balls'+n).blur();selectBalls(n)};
addEventListener('keydown',e=>{
 if(e.altKey||e.ctrlKey||e.metaKey||e.repeat)return;
 if(e.code==='KeyF'&&e.target!==$('oddsPct')){e.preventDefault();full();return}
 if(setup){
   if(e.key==='Escape'){e.preventDefault();finishSetup(false)}
   else if(e.target!==$('oddsPct')&&(e.code==='KeyA'||e.code==='KeyS'))$(e.code==='KeyA'?'tabOdds':'tabSound').onclick()
   else if(e.code==='KeyM'&&setup.tab==='sound'){setup.notice='';volume()}
   return
 }
 if(e.key==='Escape'){if(cinema){toggleCinema(false);return}if(isNative()&&filmStart==null){full();return}close();return}
 if(closed)return;
 if(e.code==='KeyA'||e.code==='KeyS'){openSetup(e.code==='KeyS'?'sound':'odds');return}
 if(['1','2','3','5','0'].includes(e.key))selectBalls(e.key==='0'?10:Number(e.key));
 if(e.code==='KeyM')volume();if(e.code==='KeyB')chooseMusic();if(e.code==='KeyV')film();
 if(e.code==='KeyR')film(true);
 if(e.code==='KeyJ')film(false,true);
 if(e.key==='ArrowRight'||e.key==='+')change(1);if(e.key==='ArrowLeft'||e.key==='-')change(-1);
 if(e.code==='Space'&&document.activeElement.tagName!=='BUTTON'){e.preventDefault();drop()}
});
addEventListener('resize',resize);
document.addEventListener('visibilitychange',()=>{if(document.hidden){quiet();if(setup)setup.test=null;else if(filmStart!=null)film();else if(locked||state.batch){settle();state.p=3}}cycleScore();refresh()});
addEventListener('pagehide',()=>{quiet();stopScore(true)});
$('music').onclick=e=>{if(e?.detail>0)$('music').blur();chooseMusic()};
bindSetup();
bindOrbit();
for(let i=0;i<imgs.length;i++){imgs[i].onload=refresh;imgs[i].src=ART[i]}
controls();resize()

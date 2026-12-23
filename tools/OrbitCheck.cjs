const {createCanvas,Path2D,Image}=require('@napi-rs/canvas');
const vm=require('vm'),fs=require('fs'),assert=require('assert/strict');
process.chdir(require('path').resolve(__dirname,'..'));
fs.mkdirSync('.local/hoon-en',{recursive:true});
const html=fs.readFileSync('Studio/CandyLoader-Hoon-777-EN.html','utf8');
const js=html.match(/<script>([\s\S]+?)<\/script>/)[1];
for(const mod of ['StudioMulti','StudioOdds','StudioSync','OrbitPlayer','OrbitSetup','OrbitStage','OrbitCabinet','OrbitField','OrbitSky','OrbitMusic','OrbitAudience','Hoon','HoonPyro'])assert(js.includes(fs.readFileSync('tools/'+mod+'.js','utf8').trim()), 'Stale '+mod+' in bundle');
const el={},events={},raf=[],sources=[];
for(const [_,id] of html.matchAll(/ id="([^"]+)"/g))
    el[id]=id==='view'?createCanvas(1,1):{style:{},setAttribute(k,v){this[k]=v},classList:new class extends Set{remove(x){this.delete(x)}}};
const doc={activeElement:{tagName:'BODY'},getElementById:id=>el[id],createElement:()=>createCanvas(1,1),documentElement:{requestFullscreen:async ()=>{doc.fullscreenElement=1}},exitFullscreen:async()=>{doc.fullscreenElement=null},addEventListener:(k,v)=>events[k]=v};
let clock=0,pattern='LRRLLRLLRRRL',randomCalls=0;
const beds=[];
const param=()=>({value:1,history:[],setTargetAtTime(v,t,c){this.history.push([v,t,c]);this.value=v},cancelScheduledValues(t){this.history=this.history.filter(e=>e[1]<t)}});
const node=()=>({connect(next){this.next=next},start(t,offset){this.when=t;this.offset=offset||0;(this.loop?beds:sources).push(this)},stop(){this.stopped=true},pan:{},gain:param()});
class MockAudio {
 get currentTime(){return clock}
 createBuffer(ch,n,hz){assert.equal(ch,2);assert.equal(hz,48000);const a=Array.from({length:ch},()=>new Float32Array(n));return {n,getChannelData:k=>a[k]}}
 createBiquadFilter(){return Object.assign(node(),{frequency:param(),Q:param()})}createBufferSource(){return node()}createGain(){return node()}createStereoPanner(){return node()}
}
const ctx={Path2D,Image,crypto:{getRandomValues:z=>{randomCalls++;for(let i=0;i<z.length;i++)z[i]=pattern[i%pattern.length]==='R'?1:0;return z}},innerWidth:1440,innerHeight:810,devicePixelRatio:1,atob,window:{AudioContext:MockAudio},AudioContext:MockAudio,requestAnimationFrame:fn=>raf.push(fn),document:doc,matchMedia:()=>({matches:false}),addEventListener:doc.addEventListener,performance:{now:()=>clock*1000},console};
vm.runInNewContext(js.replace(/\}\)\(\);\s*$/,'globalThis.probe=()=>({state,closed,locked,filmStart,buffers,master,imgs,position,slotOf,win,choices,drawTo,pathLights,setup,standard,weights,oddsStats,setPercent,weightedPath,validOdds,audio,fineMs,started,startClock,outputPosition,boxes,stage,cinema,full,orbitField,scoreVoice,musicLevel,showing777,hoonDuration,hoonMoment,gotJackpot,hoonDemo});})();'),ctx);
const t=ctx.probe;
function tick(delta=0){clock+=delta;for(const f of raf.splice(0))f(clock*1000)}
function save(name,n=800){const src=el.view,b=createCanvas(n,Math.round(n*src.height/src.width));b.getContext('2d').drawImage(src,0,0,b.width,b.height);fs.writeFileSync('.local/hoon-en/'+name+'.jpg',b.toBuffer('image/jpeg',94))}
function click(id,force=false){const e=el[id];if(!force){assert(!e.disabled&&!e.hidden,'cannot click '+id)}e.onclick();tick()}
function key(code,key){events.keydown({code,key,preventDefault(){}});tick()}
async function main(){
 await Promise.all(t().imgs.map(img=>img.decode()));
 if(process.argv.includes('--demo'))return recordDemo();
 if(process.argv.includes('--hoon'))return checkJackpot();
 if(process.argv.includes('--layout')){
    click('drop');tick(4.5);return checkOrbit()
 }
 const {slotOf,win,choices}=t(), position=t().orbitField.position;
 const testBoard=createCanvas(1600,900),g=testBoard.getContext('2d');
 t().drawTo(testBoard,1);
 function effects(path,at,lite=false,delta=0){
   const p=at/13;
   g.clearRect(0,0,1600,900);
   t().pathLights({path,p,lite},...position(path,p),delta);
   assert.equal(g.globalAlpha,1)
 }
 for(let row=0;row<=12;row++){
   effects(pattern,row+.08);
   for(let i=0;i<12;i++)for(const sign of [-1,1]){
     const [r,bg,b]=g.getImageData(978+sign*(78+i*29),263+i*38,1,1).data;
     assert.equal(Math.max(r,bg,b)>195,i<row,'rail pair '+(i+1)+' at contact '+row);
   }
 }
 effects('LRRLLRLLLLLL',6.42);
 const stamp=()=>g.getImageData(550,165,844,650).data;
 const prefix=stamp();effects('LRRLLRRRRRRR',6.42);
 assert.deepEqual(stamp(),prefix,'No future contacts may influence the current image');
 effects(pattern,14.4,false,-25);const loss=stamp();
 effects(pattern,14.4,false,0);assert.deepEqual(stamp(),loss);
 effects(pattern,14.4,false,25);assert(!Buffer.from(stamp()).equals(Buffer.from(loss)));
 effects(pattern,14.4,true,25);const lite=stamp();
 effects(pattern,14.4,true,-25);assert.deepEqual(stamp(),lite);
 console.log('PASS synchronized rails, no future-path leak, neutral loss, positive-only confetti, reduced effects');
 const ms=[2000,500,200,140,110,90,50,90,110,140,200,500,2000];
 for(let bits=0;bits<4096;bits++){
   const path=bits.toString(2).padStart(12,'0').replace(/0/g,'L').replace(/1/g,'R');
   let step=0;
   for(let i=0;i<12;i++){
     const [x,y]=position(path,(i+1)/13);
     assert.equal(x,978+29*step);assert.equal(y,244+i*38);
     step+=path[i]==='R'?1:-1
   }
   const [x,y]=position(path,1),slot=slotOf(path);
   assert.equal(x,978+29*step);assert.equal(y,704);assert.equal(slot,6+step/2);
   for(const stake of choices)assert.equal(win(stake,slot),Math.floor(stake*ms[slot]/100));
 }
 console.log('PASS 4096 paths, 49152 contacts, 28672 stake / outcome combinations');
 tick();save('desktop',1120);assert.equal(t().state.bet,50);
 events.pointerdown({button:0,target:{tagName:'BUTTON'}});
 assert.equal(Object.keys(t().buffers).length,12);assert.equal(sources.length,0);assert(!t().locked);
 assert.equal(t().state.cash,1250);
 assert(el.replay.hidden);key('KeyR','r');assert.equal(t().filmStart,null);
 click('more');assert.equal(t().state.bet,100);
 click('less');assert.equal(t().state.bet,50);
 click('more'); assert.equal(Object.keys(t().buffers).length,12);
 assert.equal(t().buffers.trailer.n,720000);
 click('vol');assert.equal(t().state.vol,1);assert.equal(t().master.gain.value,.32);
 click('vol');assert.equal(t().state.vol,0);assert.equal(t().master.gain.value,0);
 key('KeyM','m');assert.equal(t().state.vol,2);assert.equal(t().master.gain.value,.74);
 click('full');assert(doc.fullscreenElement);click('full');assert(!doc.fullscreenElement);
 let begin=sources.length;click('drop');assert(el.play.disabled&&el.more.disabled&&el.drop.disabled);assert.equal(t().state.cash,1200);
 click('drop',true);click('play',true);click('less',true);assert.equal(t().state.cash,1200);assert.equal(t().state.bet,100);
 assert.equal(sources.length-begin,14);for(let i=1;i<=12;i++)assert(Math.abs(sources[begin+i].when-sources[begin].when-i*3/13)<1e-9);
 tick(1.59);save('flight');tick(1.45);assert(!t().locked&&t().state.last.win===50);assert.equal(t().state.cash,1200);
 tick(1);const old=JSON.stringify(t().state);
 assert(!el.replay.hidden);const replayFrom=sources.length,rc=randomCalls;
 click('replay');assert(el.replay.hidden&&!el.back.hidden);assert.equal(sources.length-replayFrom,14);
 for(let i=1;i<=12;i++)assert(Math.abs(sources[replayFrom+i].when-sources[replayFrom].when-i*6/13)<1e-8);
 key('Space',' ');key('ArrowRight','ArrowRight');click('drop',true);click('more',true);
 tick(2.75);save('replay',960);tick(3.4);save('slowhit',960);tick(1.2);
 assert.equal(t().filmStart,null);assert.equal(randomCalls,rc);assert.equal(JSON.stringify(t().state),old);
 pattern='RRLRRRLRRRRL';begin=sources.length;click('more');click('drop');assert.equal(sources.length-begin,16);
 tick(3.27);assert.equal(t().state.cash,1280);assert.equal(t().state.last.win,280);
 save('hit');ctx.innerWidth=390;ctx.innerHeight=844;ctx.devicePixelRatio=3;events.resize();tick();save('portrait',510);
 click('less');let credit=t().state.cash,origBet=t().state.last.bet,seen=randomCalls;
 const seq=sources.length;key('KeyR','r');assert.equal(sources.length-seq,15);
 tick(4.3);save('mobile-replay',460);tick(1.9);save('mobile-slowhit',460);
 key('Escape','Escape');assert.equal(t().filmStart,null);assert.equal(t().state.bet,100);
 assert.equal(t().state.last.bet,origBet);assert.equal(randomCalls,seen);assert.equal(credit,t().state.cash);
 click('replay');doc.hidden=true;events.visibilitychange();tick();doc.hidden=false;
 assert.equal(t().filmStart,null);assert.equal(t().state.cash,credit);click('more');
 console.log("PASS half-speed replay timing, no second random draw, wallet and stake unchanged, exit, visibility and portrait");
 click('drop');tick(.5);const before=t().state.cash;click('out');assert(t().closed&&!t().locked);save('mobile-menu',510);
 assert.equal(el.motion['aria-pressed'],'true');click('motion');assert(t().state.lite);
 assert.equal(el.motion['aria-pressed'],'false');click('motion');assert(!t().state.lite);
 click('resume');assert(!t().closed);assert.equal(t().state.cash,before);
 assert(el.motion.hidden);
 click('play');assert(t().filmStart!=null);assert(el.drop.hidden&&!el.back.hidden);tick(5.1);save('mobile-movie',510);
 click('back');assert(t().filmStart==null);assert.equal(t().state.cash,before);
 click('play');tick(15.1);assert(t().filmStart==null);assert.equal(t().state.cash,before);
 click('out');click('restart');assert.equal(t().state.cash,1250);assert.equal(t().state.bet,50);assert.equal(t().state.path,'');
 key('ArrowRight','ArrowRight');key('Space',' ');tick(.2);doc.hidden=true;events.visibilitychange();tick();assert(!t().locked);doc.hidden=false;
 click('out');click('restart');
 for(let i=0;i<4;i++)click('more');
 assert.equal(t().state.bet,1000);assert(el.more.disabled);
 pattern='LRRLLRLLRRRL';click('drop');tick(3.16);
 assert.equal(t().state.cash,750);
 const count=sources.length;click('drop');assert.equal(t().state.cash,750);assert.equal(sources.length,count);assert.equal(t().state.error,'Insufficient funds');
 click('less');assert.equal(t().state.error,'');click('drop');tick(3.41);assert.equal(t().state.cash,500);
 click('out');click('restart');assert(el.replay.hidden);
 const body=doc.activeElement;
 el.more.tagName='BUTTON';el.more.blur=()=>doc.activeElement=body;
 doc.activeElement=el.more;el.more.onclick({detail:1});tick();
 assert.equal(doc.activeElement,body);key('Space',' ');assert(t().locked);
 tick(4);doc.activeElement=el.more;key('Space',' ');assert(!t().locked);
 console.log("PASS pointer activation releases Space, keyboard focus retains native button behavior");
 doc.activeElement=body;
 const paths=['RLRRRLRRLRRL','LLLRLRRLLRLR','LRRLLRLLRRRL','RLLLRLLLLRRL','RRLLRRLRLLRL','LLRLRRLLRRRL','RRRRRLRRLLRL','LLLRLRRLLLRR','RRRLRLLRRLRR','RLLLLLRLRLLR'];
 for(const n of [2,3,5,10]){
   click('out');click('restart');assert.equal(t().state.count,1);
   const init=t().state.cash;
   pattern=paths.slice(0,n).join('');
   click('balls'+n);assert.equal(el['balls'+n]['aria-pressed'],'true');
   const cost=50*n,gross=paths.slice(0,n).reduce((a,p)=>a+win(50,slotOf(p)),0),expected=init+gross-cost;
   const draws=randomCalls,mark=sources.length;
   click('drop');assert(t().locked);assert.equal(t().state.cash,expected);
   assert.equal(t().state.batch.bet,cost);assert.equal(t().state.batch.win,gross);
   assert.equal(t().state.batch.count,n);assert.equal(t().state.batch.balls.map(b=>b.path).join(''),pattern);
   assert(el.balls1.disabled&&el.balls10.disabled&&el.more.disabled&&el.drop.disabled);
   click('drop',true);click('balls1',true);key('Digit1','1');key('Space',' ');
   assert.equal(t().state.count,n);assert.equal(randomCalls,draws+1);assert.equal(t().state.cash,expected);
   const schedule=sources.slice(mark),events=name=>schedule.filter(s=>s.buffer===t().buffers[name]);
   assert.equal(events('land').length,n);assert.equal(events('lift').length,Number(gross>cost));
   assert(schedule.length<42);assert(schedule.every((e,i)=>!i||e.when>=schedule[i-1].when));
   const span=3+.18*(n-1);tick(2.152);
   if(n===10){save('ten-portrait',560);ctx.innerWidth=1920;ctx.innerHeight=1080;ctx.devicePixelRatio=1;eventsResize();save('ten-live',1400)}
   tick(span-2.162);assert(t().locked);assert.equal(t().state.last,null);
   tick(.04);assert(!t().locked);assert.equal(t().state.last.win,gross);assert.equal(t().state.last.bet,cost);
   tick(1.6);if(n===10)save('ten-done',1280);
   const receipt=JSON.stringify(t().state.last);
   click('more');click('balls1');click('replay');tick(3.9);
   assert.equal(t().state.cash,expected);assert.equal(randomCalls,draws+1);assert(t().filmStart!=null);
   tick(2*span-3.9+1.3);assert.equal(t().filmStart,null);assert.equal(t().state.count,1);
   assert.equal(t().state.bet,100);assert.equal(t().state.cash,expected);assert.equal(JSON.stringify(t().state.last),receipt);
 }
 function eventsResize(){events.resize();tick()}
 click('out');click('restart');key('Digit0','0');assert.equal(t().state.count,10);
 click('more');click('more');const untouched=randomCalls;click('drop');assert(!t().locked);
 assert.match(t().state.error,/Round limit/);assert.equal(t().state.cash,1250);assert.equal(randomCalls,untouched);
 click('less');pattern='LR'.repeat(6);click('drop');assert.equal(t().state.cash,750);
 tick(2.01);click('out');click('resume');assert.equal(t().state.cash,750);assert.equal(t().state.last.count,10);
 assert.equal(t().state.last.win,500);click('drop');assert.equal(t().state.error,'Insufficient funds');
 assert.equal(randomCalls,untouched+1);assert(!t().locked);
 click('less');click('drop');doc.hidden=true;events.visibilitychange();tick();doc.hidden=false;
 assert(!t().locked);assert.equal(t().state.cash,500);assert.equal(t().state.last.bet,500);
 console.log('PASS 1/2/3/5/10 balls, per-ball rounding, aggregate limit, insufficient funds, repeat input, replay, close, hidden, same-slot counts, bounded audio');
 console.log("PASS insufficient funds, numeric bounds and recovery");
 console.log("PASS desktop, portrait, 12 PCM buffers, full screen callbacks, 3-level gain, deterministic loss and win, contact times, input interlock, flight close, movie exit/replay, reset, keyboard, hidden document");
 checkSettings();
 checkMusic();
 await checkOrbit();
 checkJackpot();
 checkPreload()
}
async function checkOrbit(){
 let total=0;
 function inspect(){
   const {boxes,stage}=t(),{vw,vh,k,ox,oy}=stage,seen=[];
   for(const [id,item]of Object.entries(el)){
     if(['view','hud','state'].includes(id)||item.hidden)continue;
     const m=boxes[id];assert(m,'no geometry for '+id);
     const {x,y,w,h,r}=m;
     const [a,b,u,v,corner]=['left','top','width','height','borderRadius'].map(p=>parseFloat(item.style[p]));
     for(const e of [a-ox-x*k,b-oy-y*k,u-w*k,v-h*k,corner-r*k])assert(Math.abs(e)<.001,id+' offset '+e);
     assert(a>=-.001&&b>=-.001&&a+u<=vw+.001&&b+v<=vh+.001&&u>0&&v>0,'out of bounds '+id);
     for(const [prev,j,q,g,d]of seen)assert(a+u<=j+.001||j+g<=a+.001||b+v<=q+.001||q+d<=b+.001,prev+' overlaps '+id);
     seen.push([id,a,b,u,v]);total++
   }
 }
 const dims=[[390,844,3],[844,390,2],[1280,720,1.25],[1536,864,1.25],[1440,900,1],[1920,1080,1],[2560,1440,1.5],[3440,1440,1],[3840,2160,1]];
 for(const [w,h,d]of dims){
    ctx.innerWidth=w;ctx.innerHeight=h;ctx.devicePixelRatio=d;events.resize();inspect();
    await t().full();assert(doc.fullscreenElement);assert(t().stage.big);inspect();
    await t().full();assert(!doc.fullscreenElement);assert(!t().stage.big);inspect();
    el.settings.onclick();inspect();el.tabSound.onclick();inspect();el.cancelSetup.onclick();
    el.out.onclick();inspect();el.resume.onclick();inspect();
    el.replay.onclick();inspect();el.back.onclick();
 }
 ctx.innerWidth=1536;ctx.innerHeight=864;ctx.devicePixelRatio=1.25;events.resize();tick();
 const orig=doc.documentElement.requestFullscreen;
 doc.documentElement.requestFullscreen=async()=>{throw Error('denied')};
 await t().full();tick();assert(t().cinema&&t().stage.big);inspect();save('cinema',1210);
 key('Escape','Escape');assert(!t().cinema&&!t().closed);
 doc.fullscreenEnabled=false;await t().full();assert(t().cinema);
 await t().full();assert(!t().cinema);delete doc.fullscreenEnabled;
 delete doc.documentElement.requestFullscreen;
 doc.documentElement.webkitRequestFullscreen=async()=>{doc.webkitFullscreenElement=1};
 doc.webkitExitFullscreen=async()=>{doc.webkitFullscreenElement=null};
 await t().full();assert(t().stage.big);await t().full();assert(!t().stage.big);
 doc.documentElement.requestFullscreen=orig;tick(4);
 console.log('PASS '+total+' controls, 9 viewport/DPR combinations, no overlaps, native and prefixed fullscreen callbacks, denial, fallback and Escape');
 // Compare the painted hover edge in device pixels against the actual DOM rectangle.
 const canvas=el.view,cc=canvas.getContext('2d');
 function hoverCheck(id,shot){
   const style=el[id].style,ratio=canvas.width/ctx.innerWidth;
   const [x,y,w,h]=['left','top','width','height'].map(p=>parseFloat(style[p])*ratio);
   const left=Math.round(x),top=Math.round(y),width=Math.round(w),height=Math.round(h);
   const read=()=>cc.getImageData(left-4,top-4,width+8,height+8).data;
   const start=read();
   events.pointerover({target:{id},pointerType:'mouse'});tick();tick(.16);
   if(shot)save(shot,1240);
   const hot=read();
   for(const [i,j]of [[width>>1,1],[width>>1,height-1],[1,height>>1],[width-1,height>>1]]){
      let delta=0;
      for(let a=-2;a<=2;a++)for(let b=-2;b<=2;b++){
         const k=4*((j+4+b)*(width+8)+i+4+a);
         delta=Math.max(delta,...[0,1,2].map(p=>Math.abs(start[k+p]-hot[k+p])));
      }
      assert(delta>12,'hover not at edge of '+id+' '+[i,j]);
   }
   events.pointerout({target:{id}});tick()
 }
 for(const id of ['vol','settings','soundSettings','music','full','drop','less','more','balls5','replay'])hoverCheck(id,id==='drop'?'hover':null);
 click('settings');hoverCheck('chance9','hover-odds');hoverCheck('saveSetup');click('tabSound');hoverCheck('tryBeat');click('cancelSetup');
 console.log('PASS 52 raster hover edge comparisons across 13 controls at 125% scaling');
}
function checkSettings(){
 const {standard,setPercent,weightedPath,oddsStats,validOdds}=t();
 const distribute=(slot,amount)=>setPercent(standard,slot,amount);
 for(let i=0;i<13;i++){
   for(const q of [0,1,37,1376,5000,9999,10000]){
     const a=distribute(i,q);
     assert(validOdds(a));assert.equal(a[i],q);assert.equal(a.reduce((x,y)=>x+y),10000);
     const back=setPercent(a,i,1245);
     assert(validOdds(back)&&back[i]===1245);
   }
   const a=distribute(i,10000);
   assert.equal(oddsStats(a,50).gross,t().win(50,i)*2);
   for(const k of [0,1,4999,9999]){
    let calls=0;
    const path=weightedPath(a,n=>calls++===0?k:n-1);
    assert.equal(t().slotOf(path),i)
   }
 }
 const testWeights=distribute(3,2675),counts=new Array(13).fill(0);
 for(let k=0;k<10000;k++){
   let calls=0;
   const path=weightedPath(testWeights,n=>calls++===0?k:k%n);counts[t().slotOf(path)]++
 }
 assert.deepEqual(counts,Array.from(testWeights));
 for(let length=1;length<=11;length++){
   const pins=new Set(Array.from({length},(_,i)=>i));
   const limit=10000-testWeights.slice(0,length).reduce((x,y)=>x+y,0);
   for(const q of [0,Math.floor(limit/2),limit]){
     const a=setPercent(testWeights,12,q,pins);
     assert.equal(a.reduce((x,y)=>x+y,0),10000);assert.equal(a[12],q);assert(validOdds(a));
     for(const i of pins)assert.equal(a[i],testWeights[i]);
   }
   assert.throws(()=>setPercent(testWeights,12,limit+1,pins));
   assert.throws(()=>setPercent(testWeights,0,0,pins))
 }
 const startCash=t().state.cash;click('out');click('restart');
 ctx.innerWidth=1600;ctx.innerHeight=900;ctx.devicePixelRatio=1;events.resize();tick();
 key('KeyA','a');assert.equal(t().setup.tab,'odds');assert(el.drop.hidden);
 const changePct=value=>{el.oddsPct.value=value;el.oddsPct.oninput();tick()};
 save('odds-default',1280);click('chance9');changePct('27,50');
 assert.equal(t().setup.draft[9],2750);save('odds-edit',1280);
 click('classicOdds');click('chance0');changePct('5');click('pinOdds');assert(el.oddsPct.disabled);
 click('chance12');changePct('5');click('pinOdds');click('chance6');
 assert.equal(t().setup.draft[0],500);assert.equal(t().setup.draft[12],500);
 assert.equal(el.oddsRange.max,'9000');changePct('90,01');assert(el.saveSetup.disabled);
 changePct('18');assert.equal(t().setup.draft[6],1800);
 assert.equal(t().setup.draft[0],500);assert.equal(t().setup.draft[12],500);
 assert.equal(t().setup.draft.reduce((x,y)=>x+y,0),10000);
 save('odds-locked',1280);
 fs.writeFileSync('Studio/CandyLoader-Hoon-777-EN-Chances.png',el.view.toBuffer('image/png'));
 for(let i=1;i<11;i++){click('chance'+i);click('pinOdds')}
 click('chance11');assert(el.pinOdds.disabled&&el.oddsPct.disabled);
 click('chance0');click('pinOdds');assert(!el.oddsPct.disabled);
 click('equalOdds');assert.equal(t().setup.pins.size,0);
 changePct('100');click('pinOdds');click('chance7');assert(el.oddsRange.disabled);
 click('chance0');click('pinOdds');changePct('10');assert.equal(t().setup.draft[0],1000);
 console.log('PASS fixed percentages, redistribution, 12 locks, fully allocated budget, unpin, presets');
 changePct('110');assert(el.saveSetup.disabled);click('saveSetup',true);assert(t().setup);
 changePct('0');click('cancelSetup');assert.equal(t().weights,standard);assert(!el.drop.hidden);
 click('settings');click('chance0');changePct('2,5');click('pinOdds');click('saveSetup');
 click('settings');assert(t().setup.pins.has(0));click('classicOdds');click('cancelSetup');
 click('settings');assert(t().setup.pins.has(0)&&t().weights[0]===250);click('classicOdds');click('saveSetup');
 click('settings');click('equalOdds');assert(t().setup.draft.every(x=>x===1));
 click('chance6');changePct('100');click('saveSetup');assert.equal(t().weights[6],10000);
 assert.equal(t().state.cash,1250);click('balls10');click('drop');
 assert(t().locked&&el.settings.disabled);key('KeyA','a');assert(!t().setup);
 assert(t().state.batch.balls.every(b=>b.slot===6));tick(4.76);assert.equal(t().state.cash,1000);
 const last=t().state.last;click('settings');click('classicOdds');click('saveSetup');
 assert(t().weights.every((v,i)=>v===standard[i]));assert.equal(last.profile[6],10000);
 click('replay');tick(3.6);click('back');assert.equal(t().state.cash,1000);assert.equal(t().state.last,last);
 console.log('PASS all 13 forced slots and 10000 custom tickets, proportional editing, cancel, active lock, reset, saved replay profile');
 key('KeyS','s');assert.equal(t().setup.tab,'sound');click('faster');click('faster');
 assert.equal(t().setup.trim,20);const audio=t().audio;
 audio.outputLatency=.075;audio.baseLatency=.005;
 assert(Math.abs(t().outputPosition(audio,clock)-clock+.08)<1e-8);
 audio.getOutputTimestamp=()=>({contextTime:clock-.12,performanceTime:clock*1000});
 const first=sources.length;click('tryBeat');tick(.558);save('sync-screen',1280);
 fs.writeFileSync('Studio/CandyLoader-Hoon-777-EN-Sync.png',el.view.toBuffer('image/png'));
 assert.equal(sources.length-first,4);
 assert(Math.abs(t().setup.test.read(clock)-.4)<1e-6);
 assert(Math.abs(sources[first].when+.14-clock)<1e-6);
 ctx.innerWidth=390;ctx.innerHeight=844;ctx.devicePixelRatio=2;events.resize();tick();
 save('sync-phone',495);click('tabOdds');save('odds-phone',495);click('tabSound');click('saveSetup');
 assert.equal(t().fineMs,20);assert(!t().setup);
 click('balls1');const launch=sources.length;click('drop');
 for(let i=1;i<=13;i++){
   const time=sources[launch+i].when+.14;tick(time-clock);
   assert(Math.abs(t().state.p-i/13)<1e-6);
 }
 tick(.02);assert(!t().locked);
 click('balls10');const many=sources.length;click('drop');assert(t().locked);
 const impacts=sources.slice(many).filter(src=>src.buffer===t().buffers.land);
 assert.equal(impacts.length,10);
 for(const [i,hit] of impacts.entries()){
   tick(hit.when+.14-clock);
   assert(Math.abs(t().state.p*(3+9*.18)-(3+i*.18))<1e-6);
 }
 tick(.02);assert(!t().locked);
 const beforeReplay=t().state.cash,recorded=sources.length;
 click('replay');const slow=sources.slice(recorded).filter(src=>src.buffer===t().buffers.land);
 assert.equal(slow.length,10);
 for(const [i,hit] of slow.entries()){
   tick(hit.when+.14-clock);
   assert(Math.abs(t().filmStart.read(clock)-2*(3+i*.18))<1e-6);
 }
 click('back');assert.equal(t().state.cash,beforeReplay);
 console.log('PASS silent pointer prewarm, 10 compensated landings and 10 slow replay landings, no duplicate settlement');
 const early=t().startClock(-100);assert(Math.abs(early.origin-clock-.118)<1e-7);
 tick(.138);assert(Math.abs(early.read(clock))<1e-6);
 key('KeyS','s');click('autoSync');click('saveSetup');assert.equal(t().fineMs,0);
 Object.defineProperty(audio,'currentTime',{value:clock,configurable:true});
 const silent=t().startClock();tick(.65);assert(silent.read(clock)>=.64);
 delete audio.currentTime;
 key('KeyM','m');key('KeyM','m');assert.equal(t().state.vol,0);
 key('KeyA','a');key('KeyS','s');assert.equal(t().setup.tab,'sound');
 click('tryBeat');assert(t().state.vol&&t().setup.test);
 key('Escape','Escape');assert(!t().setup);
 console.log('PASS 120 ms rendered output +20 ms calibration at all 12 contacts and landing, manual advance/delay, latency fallback, 4 beats, stalled audio');
}
function checkMusic(){
 const s=t();
 assert(s.scoreVoice&&s.scoreVoice.source.loop);
 const v=s.scoreVoice, before=s.state.cash;
 assert.equal(s.buffers.orbit.n,48*48000);
 click('music');assert.equal(t().musicLevel,1);assert.equal(t().scoreVoice,v);
 key('KeyB','b');assert.equal(t().musicLevel,0);assert(!t().scoreVoice);assert(v.source.stopped);
 key('KeyB','b');assert(t().scoreVoice);assert.equal(t().state.cash,before);
 const loop=t().scoreVoice;click('balls1');click('drop');
 assert.equal(t().scoreVoice,loop);
 const drop=t().started.origin;
 assert(loop.dimmer.gain.history.some(([v,t])=>v===.154&&Math.abs(t-drop-2.32)<1e-6));
 assert(loop.eq.frequency.history.some(([v,t])=>v===570&&Math.abs(t-drop-2.32)<1e-6));
 tick(3.35);assert(!t().locked);assert.equal(t().scoreVoice,loop);
 click('soundSettings');assert(loop.source.stopped&&!t().scoreVoice&&el.music.hidden);
 click('tryBeat');assert(!t().scoreVoice);click('cancelSetup');assert(t().scoreVoice);
 click('out');assert(!t().scoreVoice);click('resume');assert(t().scoreVoice);
 key('KeyV','v');assert(!t().scoreVoice);click('back');assert(t().scoreVoice);
 doc.hidden=true;events.visibilitychange();assert(!t().scoreVoice);
 doc.hidden=false;events.visibilitychange();assert(t().scoreVoice);
 click('vol');click('vol');assert(!t().scoreVoice);click('vol');assert(t().scoreVoice);
 console.log('PASS 48s bed, continuous across drops, independent control, master mute, envelope timing, calibration, close, movie and visibility');
}
function checkJackpot(){
 ctx.innerWidth=1600;ctx.innerHeight=900;ctx.devicePixelRatio=1;events.resize();tick();
 if(t().audio){
   t().audio.getOutputTimestamp=undefined;t().audio.baseLatency=0;t().audio.outputLatency=0
 }
 const before=JSON.stringify(t().state),draws=randomCalls;
 const hits=(records,id)=>records.filter(src=>src.buffer===t().buffers[id]);
 const first=sources.length;key('KeyJ','j');assert(t().showing777&&!t().locked);
 const show=sources.slice(first),boom=hits(show,'jackpot');
 assert.equal(boom.length,1);assert.equal(boom[0].buffer.n,48000*3.65);
 assert.equal(hits(show,'lift').length,0);
 assert(Math.abs(boom[0].when-hits(show,'land').at(-1).when)<1e-8);
 const frame=age=>tick(boom[0].when+age-clock);
 frame(-.31);save('edge-early',1040);
 frame(.41);save('first-seven',1120);
 frame(.83);save('three-sevens',1040);
 frame(1.68);save('jackpot',1480);
 ctx.innerWidth=390;ctx.innerHeight=844;ctx.devicePixelRatio=2;events.resize();tick();save('jackpot-phone',465);
 frame(2.72);frame(4.19);assert(!t().showing777);assert.equal(t().filmStart,null);
 assert.equal(t().state.cash,JSON.parse(before).cash);assert.equal(randomCalls,draws);
 ctx.innerWidth=1440;ctx.innerHeight=810;ctx.devicePixelRatio=1;events.resize();tick();
 click('out');click('restart');
 const regular='LR'.repeat(6),left='L'.repeat(12),right='R'.repeat(12);
 const act=(rows,expected)=>{
    pattern=rows.join('');click('balls'+rows.length);const i=sources.length,cash=t().state.cash;click('drop');
    const b=t().state.batch,sounds=sources.slice(i);
    assert.equal(b.count,rows.length);assert.equal(t().gotJackpot(b),!!expected);
    assert.equal(hits(sounds,'jackpot').length,expected);assert.equal(hits(sounds,'lift').length,Number(!expected&&b.win>b.bet));
    const value=rows.reduce((v,p)=>v+t().win(50,t().slotOf(p)),0);
    assert.equal(b.win,value);assert.equal(t().state.cash,cash+value-50*rows.length);
    if(expected)assert(Math.abs(hits(sounds,'jackpot')[0].when-hits(sounds,'land').at(-1).when)<1e-8);
    key('KeyJ','j');assert(!t().showing777);
    tick(b.duration+.01);assert(t().locked);tick(.025);assert(!t().locked);
    tick(1.62);assert.equal(t().state.cash,cash+value-50*rows.length)
 };
 act([regular],0);act(['R'.repeat(11)+'L'],0);
 act([left],1);save('actual',1300);
 const keep=t().state.cash,prev=t().state.last,rc=randomCalls;
 const begin=sources.length;click('replay');tick(7.84);
 assert(t().filmStart);assert.equal(hits(sources.slice(begin),'jackpot').length,1);
 tick(2.2);assert(!t().filmStart);assert.equal(t().state.cash,keep);assert.equal(randomCalls,rc);
 click('play');tick(1.1);key('Escape','Escape');assert.equal(t().state.last,prev);assert.equal(t().state.cash,keep);
 act([right],1);act([left,regular,regular],1);act([right,regular,left],1);
 act(Array(10).fill(left),1);
 const voice=hits(sources,'jackpot').at(-1);
 click('drop');assert(voice.stopped);doc.hidden=true;events.visibilitychange();doc.hidden=false;events.visibilitychange();tick();
 assert(!t().locked&&t().state.p===3);
 click('out');click('motion');click('resume');act([left],1);save('reduced',920);
 console.log('PASS demo isolation, both edges, no 5x trigger, 1 / 3 / 10 balls, one climax per round, no 777 bonus, replay, reduced motion and cancellation');
}
function checkPreload(){
 // Use a second page only after all tests interacting with the first page.
 const hot={...ctx,addEventListener:()=>{},requestAnimationFrame:()=>1,
   AudioBuffer:class{constructor({length,numberOfChannels,sampleRate}){
    return new MockAudio().createBuffer(numberOfChannels,length,sampleRate)
   }}};
 vm.runInNewContext(js.replace(/\}\)\(\);\s*$/,'globalThis.ready=Object.keys(buffers).length===12&&!audio;})();'),hot);
 assert.equal(hot.ready,true);
 console.log('PASS eager audio preload');
}
main().catch(e=>{console.error(e.stack.slice(-1200));process.exitCode=1})
async function recordDemo(){
 const dest='.local/hoon-en/demo/',frames=dest+'frames/';
 fs.mkdirSync(frames,{recursive:true});
 ctx.innerWidth=1920;ctx.innerHeight=1080;ctx.devicePixelRatio=1;
 events.resize();tick();
 const total=504;
 const cash=t().state.cash,draws=randomCalls;
 for(let i=0;i<total;i++){
   clock=i/60;
   if(i===0)click('play');else tick();
   if(i===362){
     ctx.devicePixelRatio=2;events.resize();tick();
     fs.writeFileSync('Studio/CandyLoader-Hoon-777-EN-4K.png',await el.view.encode('png'));
     ctx.devicePixelRatio=1;events.resize();tick()
   }
   fs.writeFileSync(frames+'f'+String(i).padStart(6,'0')+'.jpg',await el.view.encode('jpeg',97));
 }
 assert.equal(t().state.last,null);assert.equal(t().state.cash,cash);assert.equal(randomCalls,draws);
 // Offline monitor mix of the actual calls made by roundAudio. StereoPanner equal-power law.
 const n=48000*total/60,a=new Float64Array(2*n);
 for(const src of sources){
   const at=Math.round(48000*src.when);
   let gain=1,p=0;
   for(let e=src.next;e;e=e.next){gain*=e.gain.value;p+=e.pan.value||0}
   const l=src.buffer.getChannelData(0),r=src.buffer.getChannelData(1);
   for(let j=0;j<l.length&&at+j<n;j++){
     const q=(at+j)*2,u=(p<=0?1+p:p)*Math.PI*.5;
     a[q]+=gain*(p<=0?l[j]+r[j]*Math.cos(u):l[j]*Math.cos(u));
     a[q+1]+=gain*(p<=0?r[j]*Math.sin(u):r[j]+l[j]*Math.sin(u))
   }
 }
 // Offline stereo monitor uses the loop source and its recorded WebAudio targets.
 assert.equal(beds.length,1);const v=t().scoreVoice;assert(v);
 function envelope(param,initial){
   let k=0,value=initial,target=initial,alpha=0;
   return function(time){
     while(k<param.history.length&&param.history[k][1]<=time){
       const event=param.history[k++];target=event[0];alpha=1-Math.exp(-1/(48000*event[2]))
     }
     value+=(target-value)*alpha;return value
   }
 }
 const level=envelope(v.level.gain,0),duck=envelope(v.dimmer.gain,1),freq=envelope(v.eq.frequency,15400);
 const mem=[[0,0],[0,0]],music=v.source.buffer;
 for(let i=0;i<n;i++){
    const sec=i/48000,g=level(sec)*duck(sec)*t().master.gain.value;
    const alpha=1-Math.exp(-2*Math.PI*freq(sec)/48000),idx=i-Math.round(v.when*48000);
    if(idx<0)continue;
    for(let j=0;j<2;j++){
      const y=mem[j];
      y[0]+=(music.getChannelData(j)[idx]-y[0])*alpha;y[1]+=(y[0]-y[1])*alpha;
      a[2*i+j]+=y[1]*g
    }
 }
 const peak=a.reduce((m,s)=>Math.max(m,Math.abs(s)),0);
 assert(peak>0&&peak<1);
 const trim=Math.min(3,.76/peak);
 for(let i=0;i<n;i++){
   const edge=Math.min(1,(n-i-1)/24000)*trim;
   a[2*i]*=edge;a[2*i+1]*=edge
 }
 const wav=Buffer.alloc(44+n*4);
 wav.write('RIFF');wav.writeUInt32LE(wav.length-8,4);wav.write('WAVEfmt ',8);wav.writeUInt32LE(16,16);
 wav.writeUInt16LE(1,20);wav.writeUInt16LE(2,22);wav.writeUInt32LE(48000,24);wav.writeUInt32LE(192000,28);
 wav.writeUInt16LE(4,32);wav.writeUInt16LE(16,34);wav.write('data',36);wav.writeUInt32LE(n*4,40);
 for(let i=0;i<a.length;i++)wav.writeInt16LE(Math.round(a[i]*32767),44+i*2);
 fs.writeFileSync(dest+'mix.wav',wav);
 console.log('Rendered',total,'frames with',sources.length,'events, peak',peak);
}

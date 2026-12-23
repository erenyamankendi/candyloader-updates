// One explicit request per group. Replays consume this immutable plan, never fresh randomness.
const quantities=[1,2,3,5,10],spacing=.18,roundLimit=1000;
const orderTotal=()=>state.count*state.bet;
function estimateError(bet,count,cash){
 if(!quantities.includes(count)||!choices.includes(bet)||!Number.isSafeInteger(cash))return 'Invalid selection';
 if(bet*count>roundLimit)return 'Round limit '+money(roundLimit);
 return cash<bet*count?'Insufficient funds':''
}
function makeBatch(bet,count,cash){
 const error=estimateError(bet,count,cash);
 if(error)throw new RangeError(error);
 const profile=weights;
 const bits=standardProfile(profile)?crypto.getRandomValues(new Uint8Array(count*12)):null;
 const balls=Array.from({length:count},(_,i)=>{
   const path=bits?Array.from(bits.subarray(12*i,12*i+12),v=>v&1?'R':'L').join(''):weightedPath(profile);
   const slot=slotOf(path);
   return Object.freeze({path,slot,win:win(bet,slot)})
 });
 return Object.freeze({unit:bet,count,bet:bet*count,profile,balls:Object.freeze(balls),
   win:balls.reduce((acc,b)=>acc+b.win,0),slot:balls[0].slot,duration:3+(count-1)*spacing})
}
const progressOf=(p,i,n)=>p>=1&&i===n-1?1+(p-1)*(3+(n-1)*spacing)/3:(p*(3+(n-1)*spacing)-spacing*i)/3;
const tone=['#ffb148','#53f6da','#9dbdff','#f1989a','#fce98b','#84daff','#c59fff','#79f6a1','#ff9562','#f8d6fa'];
const capText=k=>('×'+caps[k]);
function countBoxes(portrait){
 return quantities.map((_,i)=>portrait?[215+125*i,849,113,85]:[235+i*58,317,51,47])
}
function countKeys(s,busy,portrait){
 countBoxes(portrait).forEach(([x,y,w,h],i)=>{
   const yes=s.count===quantities[i],mid=x+w/2;
   rr(x,y,w,h,portrait?16:10,yes?'#154d47':'#0a2126',yes?foam:'#3b5c5c',yes?1.75:1.15);
   text(String(quantities[i]),mid,y+h/2,portrait?35:20,yes?foam:busy?'#759499':cream,'center',700);
   if(yes)rr(mid-w*.17,y+h-(portrait?8:5),w*.34,2.6,1.3,foam)
 })
}
function wagerPanel(s,busy){
 rr(235,408,283,58,13,'#03181b','#496b68',1.3);
 for(let x of [263,490]){
  const dim=busy||(x===263?s.bet===10:s.bet===1000);
  rr(x-22,415,44,44,9,vert(415,44,'#28474a','#163336'),'#85b7ab58');
  const hue=dim?'#708991':cream;
  seg([[x-8,437],[x+8,437]],hue,2.4);if(x===490)seg([[490,429],[490,445]],hue,2.4)
 }
 text('Per ball',236,389,17,cream);
 text('Round limit '+money(roundLimit),517,389,14,muted,'right',500);
 text(money(s.bet),376,437,25,cream,'center',700);
 const total=s.bet*s.count;
 text('Total',236,491,17,muted);
 text(money(total),517,491,20,total>roundLimit?'#ffab98':cream,'right',700);
 const bad=!busy&&estimateError(s.bet,s.count,s.cash);
 const off=bad||busy;
 rr(235,516,283,63,13,off?'#123535':vert(516,63,'#85ffdd','#3ed4ad'),off?'#446760':'#b1ffe5',1.2);
 let label=busy?(s.count===1?'Ball falling':'Balls falling'):bad||(s.count===1?'Drop ball':'Drop '+s.count+' balls');
 if(busy)rr(247,570,259*clamp(s.p),3,1.5,foam);
 if(!off){
   let x=label.length>11?277:291;
   seg([[x,536],[x,554]],'#043332',2.5);seg([[x-7,547],[x,554],[x+7,547]],'#043332',2.5);
 }
 text(label,off?376:390,547,bad?17:21,bad?'#ffb299':busy?foam:'#052f2c','center',700)
}
function resultPanel(last,bet,profile){
 const net=last?last.win-last.bet:0;
 text('LAST ROUND',236,620,13,gold,'left',700,'"Segoe UI",sans-serif',2.1);
 if(last){
   const tag=last.count>1?last.count+' balls':capText(last.slot);
   rr(431,604,86,30,8,'#263f3b');
   text(tag,474,619,16,cream,'center',650)
 }
 text('Payout',236,659,17,muted);text('Net result',236,696,17,muted);
 text(last?money(last.win):'—',516,659,19,cream,'right',650);
 text(last?(net>0?'+':'')+money(net):'—',516,696,19,net>0?foam:net<0?'#ffad90':muted,'right',700);
 seg([[236,732],[517,732]],'#9cd1c138');
 text('Expected return',236,766,15,muted);
 text(pct(oddsStats(profile,bet).gross),516,766,16,foam,'right',700)
}
function multiControls(s,busy){
 c.save();
 c.beginPath();c.roundRect(202,86,1196,728,28);c.clip();
 rr(202,164,347,650,0,vert(164,650,'#103133','#0a2327','#091e22'));
 halo(353,208,150,'#28ae932c');
 title(376,220,.78);
 text('Balls',235,292,17,cream);
 const profile=s.profile||weights;
 text(standardProfile(profile)?'STANDARD':'CUSTOM ODDS',517,292,12,gold,'right',700,'Arial',1.45);
 countKeys(s,busy,false);wagerPanel(s,busy);resultPanel(s.last,s.bet,profile);
 seg([[236,596],[517,596]],'#9cd1c138');
 c.restore()
}
// Multiple marbles can cross in the same slot. Show one counter per occupied slot.
function multiGlass(x,y,index){
 if(index===0){marble(x,y,12);return}
 const col=tone[index],r=11.5;
 halo(x,y,23,col+'58');
 circ(x,y+2,r+1,'#000a0d88');
 circ(x,y,r,rad(x-4,y-6,20,'#ffffff',col,'#081a20',col),col,.95);
 oval(x,y+5,7,4,0,vert(y+1,8,col+'16',col));
 oval(x-4,y-6,4,1.85,-.49,'#fff');
 circ(x+5,y-4,1.3,'#ffffffb8')
}
function multiField(batch,p,lite){
 const n=batch.count,elapsed=p*batch.duration,counts=Array(13).fill(0),lastIndex=Array(13);
 const pending=[],landed=[];
 for(const [i,b] of batch.balls.entries()){
   const u=progressOf(p,i,n);
   if(u<0)continue;
   if(u>=1){counts[b.slot]++;lastIndex[b.slot]=i;landed.push(i)}
   else pending.push({i,u,b,pos:position(b.path,u)})
 }
 railLights(elapsed*13/3,1-ease((elapsed-batch.duration-.12)/.62),lite);
 if(!lite&&elapsed<.46)launchGlint(elapsed*13/3);
 if(!lite){
   c.save();c.beginPath();c.rect(554,166,843,551);c.clip();
   for(const {i,u,b,pos} of pending){
     const at=u*13;
     let prev=pos;
     for(let h=1;h<=8;h++){
       const pt=position(b.path,u-.006*h);
       c.save();c.globalAlpha*=(1-h/9)*.69;
       seg([prev,pt],tone[i],8.5-.84*h);c.restore();prev=pt
     }
     const pin=Math.floor(at),d=at-pin;
     if(pin>0&&pin<=12&&d<.83){
       const [px]=position(b.path,pin/13),py=PY+(pin-1)*DY;
       c.save();c.globalAlpha*=1-d/.83;
       halo(px,py,25,tone[i]+'71');circ(px,py,8+16*d,null,tone[i],1.5);c.restore()
     }
   }
   c.restore()
 }
 for(let k=0;k<13;k++)if(counts[k]){
   const x=X+(k-6)*DX,idx=lastIndex[k],age=elapsed-3-idx*spacing;
   keycap(k,true);
   if(!lite&&age<.9)landingPulse(x,704,Math.max(0,age),idx===n-1&&batch.win>batch.bet);
   if(counts[k]===1)multiGlass(x,704,idx);
   else{
     circ(x,703,14,'#092b2c',gold,1.6);
     text(String(counts[k]),x,703,16,cream,'center',700)
   }
 }
 for(const {i,pos} of pending)multiGlass(...pos,i);
 // The colored dots identify launch order. No multiplier is printed before its landing.
 for(let i=0;i<n;i++){
   const x=1138+(i%5)*48,y=243+Math.floor(i/5)*37,show=i<landed.length;
   rr(x,y,44,30,8,show?'#082024':'#051b204f',show?tone[i]+'93':'#38585b',1);
   if(show)text(capText(batch.balls[i].slot),x+22,y+15,14,tone[i],'center',700);
   else circ(x+22,y+15,elapsed>=i*spacing?4:2.5,elapsed>=i*spacing?tone[i]:'#627f82')
 }
 return landed.length
}
function multiLive(board,s,t){
 const batch=s.batch,busy=!!batch&&s.p<1;
 if(!batch||batch.count===1)live(board,s,t);
 else {
  c.drawImage(board,0,0,W,H);
  text(busy?'…':money(s.cash),1230,123,23,cream,'right',700);
  volumeIcon(1290,124,s.vol);
  const done=multiField(batch,s.p,s.lite);
  const message=s.error||(busy?'Landed   '+done+' / '+batch.count:'Round complete');
  const ink=s.error?'#ff907b':busy?gold:foam;
  halo(590,202,13,ink+'61');circ(590,202,4.3,ink);text(message,605,201,16,ink,'left',600)
 }
 multiControls(s,busy)
}

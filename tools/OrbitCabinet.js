// A single drawing and interaction surface shared across window modes.
const pearl='#f4f2ff',lilac='#b5a5ff',ash='#b0b0cf',amber='#ffd18e',ice='#89f4e1';
function markOrbit(name,x,y,z=1,ink=pearl){
 c.save();c.translate(x,y);c.scale(z,z);
 const path=(d,l=1.8)=>stroke(d,ink,l);
 if(name==='sound'){for(let i=-2;i<=2;i++){const a=[4,7,10,5,3][i+2];seg([[i*4.5,-a],[i*4.5,a]],ink,2.2)}}
 else if(name==='chance'){
   for(const [v,u]of [[-7,-4],[0,4],[7,-2]]){
     seg([[-10,v],[10,v]],ink,1.55);circ(u,v,2.45,'#282644',ink,1.8)
   }
 }else if(name==='vol'){
   path('M-10 -3.5H-6L-1 -8V8L-6 3.5H-10Z');
   if(state.vol)path('M3 -4Q7 0 3 4');
   if(state.vol===2)path('M6 -7Q13 0 6 7');
   if(!state.vol)path('M4 -3L10 3M4 3L10 -3')
 }else if(name==='full')path(expanded()?'M-4 -10V-4H-10M4 -10V-4H10M-4 10V4H-10M4 10V4H10':'M-4 -9H-9V-4M4 -9H9V-4M-4 9H-9V4M4 9H9V4');
 else if(name==='replay')path('M-9 -2A9 9 0 1 1 -8 5M-10 -8L-9 -1L-3 -3M0 -4V0L3 2');
 else if(name==='menu')path('M-4 -7V7 M4 -7V7',3.75);
 else if(name==='close')path('M-6 -6L6 6M6 -6L-6 6',2.2);
 else if(name==='play')stroke('M-5 -8L8 0L-5 8Z',ink,1.4,ink);
 else if(name==='drop'){circ(0,-7,4.5,ink);path('M-8 1L0 8L8 1M-10 12H10',2.15)}
 else if(name==='plus'||name==='minus')path('M-8 0H8'+(name==='plus'?' M0 -8V8':''),2.4);
 else if(name==='coin'){circ(0,0,10,vert(-10,22,'#fff1b1','#f9a743','#c67632'),'#ffdc83',1.3);
    circ(0,0,7,null,'#a1612a',1.1);stroke('M-3 0L0 -5L3 0L0 5Z',null,0,'#fff1b6')}
 c.restore()
}
function orbitLogo(x,y,z,t){
 c.save();c.translate(x,y);c.scale(z,z);
 const theta=state.lite?0:t*.43;
 halo(0,0,46,'#9373ff59');circ(0,0,18,rad(-7,-10,31,'#fff5ce','#ffd292','#dd784e','#803e96','#ffe1bb'));
 oval(0,1,29,8,-.48,null,'#12082d',5.5);
 oval(0,1,29,8,-.48,null,horiz(-29,58,'#a397ff','#fff3f9','#ad91ff'),2.55);
 c.save();c.rotate(-.48);c.beginPath();c.arc(0,-1,17.5,Math.PI,2*Math.PI);paint(rad(-5,-8,28,'#fffbd6','#ffcd8e','#d76460'));
 circ(Math.cos(theta)*29,Math.sin(theta)*8,3,'#fff4ef');c.restore();
 sparkle(16,-21,5.5);
 text('CANDY',44,-1,24,pearl,'left',800,'Segoe UI, Arial',1);
 text('ARCADE',144,0,13,'#bcaeff','left',700,'Segoe UI, Arial',2.1);c.restore()
}
function orbitShell(id,mode='soft'){
 const b=boxes[id],{x,y,w,h,r}=b;
 const active=mode==='on',primary=mode==='primary',dim=$(id).disabled;
 const fill=primary?vert(y,h,'#d8caff','#ad94ff','#9072ff'):active?vert(y,h,'#6652bf','#403381'):vert(y,h,'#292844ed','#17172eeb');
 rr(x,y,w,h,r,dim&&!active?'#16172c':fill,primary?'#e1d6ff':active?'#c0abff':'#aeaaff42',active?1.85:1.25);
 return b
}
function orbitControl(id,label,icon,fs=16,mode='soft'){
 if($(id).hidden)return;
 const {x,y,w,h}=orbitShell(id,mode),m=x+w/2,n=y+h/2;
 const ink=$(id).disabled?'#85819c':mode==='primary'?'#1c0d39':pearl;
 let z=fs/16;
 if(icon&&!label){markOrbit(icon,m,n,z,ink);return}
 if(icon){
   c.save();c.font='600 '+fs+'px "Segoe UI", Arial, sans-serif';
   const width=c.measureText(label).width;c.restore();
   markOrbit(icon,m-width/2-5*z,n,z,mode==='primary'?ink:mode==='on'?pearl:lilac);
 }
 text(label,m+(icon?16*z:0),n,fs,ink,'center',600)
}
function orbitWallet(right,y,mob){
 const u=mob?1.34:1;
 const value=locked?'···':money(state.cash);
 c.save();c.translate(right,y);c.scale(u,u);
 c.font='700 23px "Segoe UI", Arial, sans-serif';
 const span=c.measureText(value).width;
 markOrbit('coin',-span-19,1,1.04);
 text(value,0,0,23,'#ffdda1','right',700);
 if(!mob)text('Balance',-span-42,1,15,ash,'right',500);
 c.restore()
}
function orbitHeader(t){
 const {w,big,wallet}=stage;
 paintMusic(t);
 if(mobile){
   orbitLogo(55,57,1.29,t);orbitWallet(550,57,true);
   hoonButton();
   if(!state.last||locked){
     const {x,y,h}=boxes.replay;
     text('ORBIT',x+88,y+h/2,21,lilac,'center',700,'Segoe UI, Arial',5)
   }else orbitControl('replay','Replay','replay',23)
 }else{
   const x=big?16:48,v=big?38:48;
   orbitLogo(x+26,v,1,t);hoonButton();
   orbitWallet(wallet,v,false);
   seg([[x,v+40],[w-x,v+40]],horiz(x,w-2*x,'#7e72ed00','#aca0fd49','#9380f532','#b6abff00'),1.2)
 }
 const size=mobile?24:16;
 orbitControl('settings',mobile?'Odds':'Odds','chance',size,standardProfile(weights)?'soft':'on');
 orbitControl('soundSettings','Audio sync','sound',size,fineMs===0?'soft':'on');
 orbitControl('vol','','vol',mobile?25:16);
 orbitControl('full',mobile?'':expanded()?'Exit':'Fullscreen','full',size,expanded()?'on':'soft');
 orbitControl('out','','menu',mobile?25:16)
}
function orbitName(x,y,t){
 c.save();c.translate(x,y);
 halo(-12,-7,152,'#8757ff30');
 const f='Georgia, "Times New Roman", serif';
 c.rotate(-.07);c.transform(1,0,-.02,1,0,0);
 for(const [d,ink]of [[5,'#100f20'],[3,'#654398'],[1,'#a87dca'],[0,vert(-36,74,'#fffdf5','#fff0dc','#ffd4ae','#ffaf82')]])
   text('Plinko',-1,d,70,ink,'center','italic 700',f,-3);
 stroke('M-92 32 Q-8 20 92 34 Q1 27 -98 39 Z',null,0,horiz(-98,192,'#7552d5','#b89bff','#ffe7c7'));
 sparkle(99,-19,7+(state.lite?0:2*Math.sin(t*2.4)));sparkle(109,-30,3.8);sparkle(-98,6,5);
 c.restore()
}
function orbitPrimary(t){
 const {x,y,w,h,r}=boxes.drop;
 const busy=locked,bad=estimateError(state.bet,state.count,state.cash);
 const hot=hover==='drop',depth=pressed==='drop'?3:0;
 const mid=x+w/2,cy=y+h/2+depth;
 const label=busy?'Balls falling':bad||(state.count===1?'Drop ball':'Drop '+state.count+' balls');
 const ink=busy?pearl:bad?'#ffccba':'#201044';
 c.save();
 if(!busy&&!bad){
    c.save();c.translate(mid,cy+7);c.scale(w*.65,h*1.36);
    halo(0,0,1,hot?'#b29fffaa':'#955bff80');c.restore();
    rr(x,y+4,w,h-1,r,'#4e3496');
    rr(x,y+depth,w,h-depth,r,vert(y,h,hot?'#fbf3ff':'#dfd5ff','#b8a3ff','#a589ff'),'#ece0ff',1.6);
    if(!state.lite){
      c.save();c.clip();
      const k=((t*.245)%1)*2.8-1;
      c.translate(x+k*w,y);c.transform(1,0,-.5,1,0,0);
      rr(0,0,w*.43,h,0,horiz(0,w*.43,'#ffffff00','#ffffff40','#ffffff00'));c.restore()
    }
 }else{
    rr(x,y,w,h,r,bad?'#392537':'#221c44',bad?'#bd725c':'#8a79f2',1.5);
    if(busy){c.save();c.clip();rr(x,y,w*clamp(state.p),h,0,horiz(x,w,'#6953c08f','#866bdf85'));c.restore()}
 }
 const z=mobile?1.55:1;
 if(!busy&&!bad)markOrbit('drop',mid-(state.count===1?65:74)*z,cy-1,z,ink);
 text(busy&&state.count===1?'Ball falling':label,mid+(busy||bad?0:15*z),cy,Math.round((bad?17:21)*z),ink,'center',700);
 c.restore()
}
function orbitSide(t){
 const [x,y,w,h]=stage.card,mid=x+w/2,a=x+26,b=x+w-26,wide=!mobile;
 c.save();
 rr(x,y,w,h,32,vert(y,h,'#24213eee','#12122be8','#101127ed'),vert(y,h,'#bba6fd84','#59588370','#9280ce68'),1.55);
 c.clip();
 halo(x+w*.63,y,280,'#8661e743');halo(x+w,y+h,196,'#38248d25');
 const offset=stage.big?14:0;
 const profile=standardProfile(weights)?'Standard':'Custom';
 if(wide){
   orbitName(mid,y+59,t);
   seg([[a,y+112+offset],[b,y+112+offset]],'#ad97ec34');
   text('Balls',a,y+140+offset,17,pearl);
   text(profile,b,y+140+offset,15,lilac,'right',500);
   text('Per ball',a,y+254+offset,17,pearl);
   text('Round limit  $1,000',b,y+254+offset,14,ash,'right',500);
 }else{
   text('Balls',a+9,y+50,29,pearl);
   text(profile+' odds',b-9,y+50,23,lilac,'right',600)
 }
 for(const n of quantities){
   const sel=state.count===n;
   const q=orbitShell('balls'+n,sel?'on':'soft');
   text(String(n),q.x+q.w/2,q.y+q.h/2,wide?21:33,sel?pearl:locked?'#7b7897':'#dbdcf4','center',700)
 }
 const l=boxes.less,m=boxes.more;
 rr(l.x,l.y,m.x+m.w-l.x,l.h,l.r,'#090b1f','#716aa365');
 orbitControl('less','','minus',wide?17:25);
 orbitControl('more','','plus',wide?17:25);
 text(money(state.bet),(l.x+m.x+m.w)/2,l.y+l.h/2,wide?24:33,pearl,'center',700);
 const total=orderTotal(),hi=total>roundLimit||(!locked&&total>state.cash);
 const stats=oddsStats(weights,state.bet);
 if(wide){
   text('Total',a,y+374+offset,17,ash);
   text(money(total),b,y+374+offset,25,hi?'#ff967f':amber,'right',700);
 }else{
   text('Total',x+452,y+246,26,ash);text(money(total),b-11,y+246,35,hi?'#ff967f':amber,'right',700)
 }
 c.restore();
 orbitPrimary(t);
 const last=state.last,profit=last?last.win-last.bet:0;
 const net=last?(profit>0?'+':'')+money(profit):'—';
 const rows=[['Payout',last?money(last.win):'—',pearl],['Net result',net,profit>0?ice:profit<0?'#ffad9a':pearl],['Expected return',pct(stats.gross),lilac]];
 if(wide){
   const cy=y+h-142;
   text('LAST ROUND',a,cy,14,ash,'left',700,'Segoe UI',2);
   if(!locked&&last)orbitControl('replay','Replay','replay',14);
   rows.forEach(([l,v,col],i)=>{
     const line=cy+39+i*35;
     text(l,a,line,16,ash,'left',500);text(v,b,line,18,col,'right',650)
   })
 }else{
   rows.forEach(([l,v,col],i)=>{
     const u=x+141+i*265;text(l,u,y+486,23,ash,'center');text(v,u,y+536,29,col,'center',700)
   })
 }
}
function orbitFieldView(s,t,area,follow=0){
 const [x,y,w,h]=area;
 const z=Math.min(w/900,h/680),cx=x+w/2,cy=y+h/2;
 c.save();c.beginPath();c.rect(x,y,w,h);c.clip();
 c.translate(cx,cy);c.scale(z,z);
 const u=follow&&s.count===1?follow:0;
 if(u){
   const [sx,syy]=orbitField.position(s.path,s.p);
   c.scale(1+u*.38,1+u*.38);c.translate(clamp(X-sx,-104,104)*u,clamp(482-syy,-84,84)*u)
 }
 c.translate(-978,-490);orbitField(s,t);hoonMoment(s,replaying?2:1);c.restore()
}
function orbitCabinet(t){
 const [x,y,w,h]=stage.field;
 orbitAudience(t,state.lite,state.batch,state.p);
 orbitHeader(t);orbitSide(t);
 orbitFieldView(state,t,stage.field);
 const batch=state.batch;
 const elapsed=batch?batch.duration*state.p:0;
 const landed=batch?batch.balls.filter((_,i)=>elapsed>=3+spacing*i-1e-9):[];
 const show=state.error||(!batch?'':locked?landed.length+' / '+batch.count+' balls landed':'Round complete');
 if(show){
   const dx=x+24,dy=y+40;
   const ink=state.error?'#ffad88':locked?lilac:ice;
   halo(dx+7,dy,16,ink+'44');circ(dx+7,dy,4,ink);
   text(show,dx+22,dy,mobile?21:16,ink,'left',600);
   for(const [i,b]of landed.entries()){
     const tx=dx+(i%5)*52,ty=dy+22+Math.floor(i/5)*37;
     const col=['#ffc077','#ff88ac','#ed9ffc','#c1a1ff','#82cfff','#7ce9ff','#81ffdc'][Math.min(b.slot,12-b.slot)];
     rr(tx,ty,48,30,9,'#191936cc',col+'7a');
     text(capText(b.slot),tx+24,ty+15,15,col,'center',650)
   }
 }
}
function orbitMenu(t){
 const {w,h}=stage,mid=w/2,cy=h/2,u=mobile?1.36:1;
 rr(mid-242*u,cy-218*u,484*u,460*u,36,vert(cy-218*u,460*u,'#272649fa','#0b0e25f5'),'#c5b4ff68',1.6);
 c.save();c.translate(mid,cy);c.scale(u,u);orbitName(0,-135,t);
 text('Virtual balance   '+money(state.cash),0,-72,17,amber,'center');c.restore();
 orbitControl('resume','Resume','play',20*u,'primary');
 orbitControl('restart','Reset preview','replay',18*u);
 const b=orbitShell('motion'),y=b.y+b.h/2;
 text('Visual effects',b.x+25*u,y,18*u,pearl);
 const x=b.x+b.w-55*u;
 rr(x-27*u,y-14*u,54*u,28*u,14*u,state.lite?'#424261':lilac);
 circ(x+(state.lite?-13:13)*u,y,10*u,state.lite?pearl:'#221b38');
 text('Virtual game currency only.',mid,cy+209*u,15*u,ash,'center',500)
}
function orbitReplay(elapsed){
 const batch=state.last,span=batch.duration*2,p=elapsed/span;
 const {w,h}=stage;
 const snap={...state,p,count:batch.count,path:batch.balls[0].path,batch,profile:batch.profile,last:p>=1?batch:null};
 const follow=state.lite?0:ease(elapsed/1.5)*ease((span-.22-elapsed)/1.34);
 orbitAudience(elapsed/2,state.lite,batch,p);
 orbitFieldView(snap,elapsed/2,[0,mobile?243:42,w,h-(mobile?520:81)],follow);
 const y=mobile?80:55;
 text('REPLAY   /   0.5×',mobile?45:65,y,mobile?28:19,pearl,'left',700);
 text(batch.count+' balls    ·    '+money(batch.bet),mobile?45:65,y+(mobile?49:35),mobile?25:17,lilac);
 orbitControl('back','Close','close',mobile?26:17);
 if(p>=1)text('Payout   '+money(batch.win),w/2,h-(mobile?172:43),mobile?33:20,amber,'center',700);
 rr(50,h-23,w-100,4,2,'#514f6e');rr(50,h-23,(w-100)*clamp(p),4,2,lilac)
}

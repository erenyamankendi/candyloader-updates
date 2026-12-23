// Normalized 3-second, 13-segment path. Mirrors PlinkoRound.BallAt.
function position(path,t) {
 const at=clamp(t)*13,n=Math.min(12,at|0),f=at-n;
 let bx=0,by=-1+f*f;
 if(n){
  for(let i=0;i<n-1;i++)bx+=path[i]=='R'?.5:-.5;
  bx+=(path[n-1]=='R'?.5:-.5)*f;
  by=n-1+f-.4*Math.sin(pi*f)
 }
 return [X+bx*DX,PY+by*DY-19+4*clamp(by-11)]
}
const cashstr=x=>Math.abs(x).toLocaleString('en-US'),money=x=>(x<0?'−':'')+'$'+cashstr(x),slotOf=p=>p.split('R').length-1;
const win=(bet,slot)=>Math.floor(bet*Math.round(caps[slot]*100)/100);
function ret(stake){let sum=0,ways=1;for(let j=0;j<13;j++){sum+=ways*win(stake,j);ways=ways*(12-j)/(j+1)}return (100*sum/(4096*stake)).toFixed(2)+'%'}
function live(board,s,t){
 c.drawImage(board,0,0,W,H);
 const flying=s.path&&s.p<1,hit=s.path&&s.p>=1,last=s.last;
 text(flying?'…':money(s.cash),1230,123,23,cream,'right',700);
 volumeIcon(1290,124,s.vol);
 text('$10 – $1.000',517,369,16,muted,'right',500);
 text(money(s.bet),376,426,27,cream,'center',700);
 text(ret(s.bet),517,769,16,foam,'right',700);
 if(flying){
  rr(234,482,285,72,14,'#081c20a9');rr(235,480,283,72,14,'#123937','#408579');
  text('Ball falling',377,515,21,foam,'center');
  rr(248,541,257*s.p,3,1.5,foam)
 }
 let msg=s.error||(flying?'Ball falling':hit?'Round complete':'Ready');
 const accent=s.error?'#ff907b':flying?gold:foam;
 halo(590,202,13,accent+'61');circ(590,202,4.3,accent);
 text(msg,605,201,16,accent,'left',600);
 const delta=last?last.win-last.bet:0;
 if(last){
   const k=last.slot;
   rr(450,606,67,29,8,keycols[Math.min(k,12-k)]+'24');
   text(('×'+caps[k]).replace('.',','),483,620,17,keycols[Math.min(k,12-k)],'center',700)
 }
 text(last?money(last.win):'—',516,660,19,cream,'right',650);
 text(last?(delta>0?'+':'')+money(delta):'—',516,697,19,delta>0?foam:delta<0?'#ffad90':muted,'right',700);
 if(flying||hit){
   let [x,y]=position(s.path,s.p);
   pathLights(s,x,y,delta);
   if(hit){
     let k=slotOf(s.path);keycap(k,true);
   }
   halo(x,y,31,'#ffb72b55');marble(x,y,13);
 }else {
   railLights(0,0,true);
   halo(X,ay,34,'#ffaf283c');marble(X,ay,13);
 }
}
function stateAt(t){
 let s={cash:1250,bet:t<3.10?50:t<7.60?100:200,vol:2,path:'',p:0};
 for(let [st,path,bet] of [[3.60,'LRRLLRLLRRRL',100],[8.10,'RRLRRRLRRRRL',200]]){
  if(t>=st){
   s.path=path;s.p=(t-st)/3;
   let slot=slotOf(path),gross=win(bet,slot);
   s.cash+=gross-bet;
   if(s.p>=1)s.last={slot,win:gross,bet};
  }
 }
 return s
}
function drawTo(a,scale){c=a.getContext('2d');c.setTransform(scale,0,0,scale,0,0);c.lineCap='round';c.lineJoin='round';c.imageSmoothingQuality='high'}

// Golden willow shells for the 20× cue. Every spark is a function of elapsed
// time. Seeking, slow playback and dropped frames do not change the display.
const hoonLights=(()=>{
 const amber=0,honey=1,ice=2,iris=3;
 const palette=['#ffac3b','#ffe89b','#92ffed','#bd97ff'];
 const sat=v=>Math.min(1,Math.max(0,v));
 const fade=t=>{t=sat(t);return t*t*(3-2*t)};
 const rise=(a,b,x)=>fade((x-a)/(b-a));
 const fall=(a,b,x)=>fade((b-x)/(b-a));
 const mx=978;
 let seed=777078;
 const unit=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296);
 const pick=(lo,hi)=>lo+(hi-lo)*unit();
 // Parameters of a sphere projected onto the glass and a fan of incandescent jets.
 function stars(count,fan=false){
   const bag=[];
   for(let i=0;i<count;i++){
     const k=pick(.93,1.53),angle=fan?pick(-.97,.97):2.39996323*i+pick(-.08,.08);
     const z=fan?unit():2*(i+.5)/count-1;
     const speed=fan?pick(256,583):pick(207,270)*Math.sqrt(1-z*z);
     bag.push({
       vx:speed*Math.sin(angle),vy:-speed*Math.cos(angle),
       k,g:fan?pick(370,526):pick(129,192),
       life:fan?pick(.63,1.26):pick(1.14,1.93),
       delay:pick(0,fan?.21:.049),
       r:pick(.7,1.32)*(fan?1:1+z*.21),
       phase:unit()*6.283,code:unit(),tail:pick(.056,.136)
     })
   }
   return bag
 }
 const fans=stars(56,true),shells=[stars(81),stars(76),stars(58)];
 const dust=Array.from({length:84},(_,i)=>({
   start:pick(.09,1.84),life:pick(.82,1.92),v:pick(44,139),x:pick(267,427),
   y:pick(168,411),side:i%2?-1:1,phi:pick(0,6.283),size:pick(.9,3.3),
   hue:i%11===4?ice:i%11===9?iris:i%2
 }));
 let atlas;
 function prepare(){
   if(atlas)return;
   atlas=palette.map(color=>{
     const src=surface(96,96),g=src.getContext('2d');
     const halo=g.createRadialGradient(48,48,0,48,48,48);
     for(const [s,a]of [[0,'ff'],[.12,'af'],[.29,'50'],[.55,'1b'],[1,'00']])halo.addColorStop(s,color+a);
     g.fillStyle=halo;g.fillRect(0,0,96,96);return src
   })
 }
 // Alpha is always modulated by the parent's transition, including the front layer.
 let opacity=1;
 function glow(x,y,r,col,k,h=r){
   if(k<=.004||r<.1||h<.1)return;
   c.globalAlpha=opacity*sat(k);c.drawImage(atlas[col],x-r,y-h,r*2,h*2)
 }
 function glint(x,y,r,col,k){
   glow(x,y,r*2.55,col,k*.48);
   glow(x,y,r*2.5,honey,k,r*.17);
   glow(x,y,r*.18,col,k,r*1.55);
   c.globalAlpha=opacity*sat(k);sparkle(x,y,r*.71,1.3)
 }
 function trace(x,y,tx,ty,r,col,a){
   c.globalAlpha=opacity*a;c.strokeStyle=palette[col];c.lineWidth=r;
   c.beginPath();c.moveTo(tx,ty);c.lineTo(x,y);c.stroke()
 }
 // Solve linear air drag and constant gravity analytically, including the trail.
 function spray(bag,t,cx,cy,dir,magnitude,alt,fan=false,amount=bag.length){
   if(t<0||t>2.1)return;
   for(let i=0;i<amount;i++){
     const b=bag[i],u=t-b.delay;if(u<=0||u>=b.life)continue;
     const k=b.k,f=(1-Math.exp(-k*u))/k;
     const vx=dir*(b.vx+(fan?90:0))*magnitude,vy=b.vy*magnitude,terminal=b.g/k;
     const drift=fan?0:19*u*u;
     const x=cx+vx*f+drift,y=cy+vy*f+terminal*(u-f);
     if(x<524||x>1432||y<140||y>740)continue;
     const hue=b.code>.84?alt:b.code>.48?honey:amber;
     const end=fall(.39,1,u/b.life),alpha=rise(0,.055,u)*end;
     const wax=.77+.23*Math.sin(b.phase+u*10),strength=alpha*wax;
     const tail=Math.min(u,b.tail*(fan?.68:1.84));
     const prev=u-tail,ff=(1-Math.exp(-k*prev))/k;
     const a=cx+vx*ff+(fan?0:19*prev*prev),d=cy+vy*ff+terminal*(prev-ff);
     trace(x,y,a,d,b.r*.9,hue,strength*.45);
     trace(x,y,x*.62+a*.38,y*.62+d*.38,b.r*1.25,hue,strength*.79);
     glow(x,y,b.r*7,hue,strength*.73);
     if(i%8===0)glint(x,y,b.r*5,hue,strength*.95);
     else{
       c.globalAlpha=opacity*strength;c.fillStyle='#fff6cd';
       c.fillRect(x-b.r*.68,y-b.r*.68,b.r*1.36,b.r*1.36)
     }
     if(!fan&&i%3===0){
       // Cooling fragments hang just behind the burning tips.
       const phase=(u*6+b.phase)%1;
       for(let j=0;j<3;j++){
         const back=(j+phase)*.43,v=u-back*tail*1.3;
         if(v<=0)break;
         const fv=(1-Math.exp(-k*v))/k;
         c.globalAlpha=opacity*strength*(.71-back*.48);
         c.fillStyle=palette[hue];
         c.fillRect(cx+vx*fv+19*v*v,cy+vy*fv+terminal*(v-fv)+back*back*5,1.8,1.8)
       }
     }
   }
 }
 function blast(x,y,u,r,col){
   if(u<0||u>.89)return;
   const a=rise(0,.072,u)*fall(.082,.89,u),s=r*(.29+.85*(1-Math.exp(-6*u)));
   glow(x,y,s*1.38,col,.44*a);
   glow(x,y,s*.57,honey,.64*a);
   glow(x,y,s*1.69,honey,.68*a,3.5);
   glint(x,y,27,col,a);
   c.globalAlpha=opacity*.41*a;
   circ(x,y,s*.75,null,palette[col],1.2)
 }
 function rocket(t,side,from,duration,dstX,dstY,col){
   const phase=(t-from)/duration;
   if(phase<0||phase>1.15)return;
   let x=mx+side*348,y=703;
   const glowA=rise(0,.13,phase)*fall(1,1.15,phase);
   for(let i=0;i<20;i++){
     const q=sat(phase-i*.021),a=glowA*(1-i/20)**2;
     const px=mx+side*348+(dstX-mx-side*348)*q+side*32*Math.sin(Math.PI*q);
     const py=703+(dstY-703)*q*(1.72-.72*q);
     if(i===0)glint(px,py,14,col,glowA);
     else{
       trace(px,py,x,y,2.2,col,a*.83);
       glow(px,py,9,col,.52*a);
       if(i%2===0)glow(px-6*Math.sin(q*62+i),py+5,3,honey,a)
     }
     x=px;y=py
   }
 }
 function rays(t,lite){
   const k=lite?.18:rise(0,.44,t)*(.42+.29*Math.cos(1.61*t));
   glow(mx,418,448,iris,k*.42,270);
   glow(mx,429,346,amber,k*.52,280);
   c.save();c.translate(mx,430);c.rotate(lite?0:t*.081);
   for(let i=0;i<18;i++){
     const w=i%3===0?.067:.034;
     const r=305+98*Math.sin(i*8.43);
     c.rotate(2*Math.PI/18);
     c.globalAlpha=opacity*k*(i%3===0?.245:.155);
     c.beginPath();c.moveTo(21,-1);c.lineTo(r,-w*r);
     c.lineTo(r,w*r);c.lineTo(21,1);c.closePath();
     c.fillStyle=horiz(20,r-20,'#f6a72600','#ffdf89','#ffbc4400');c.fill()
   }
   c.restore()
 }
 function draw(t,lite,front,side){
   if(!(t>=0&&t<3.65))return;
   prepare();c.save();c.beginPath();c.rect(530,150,896,570);c.clip();
   opacity=c.globalAlpha*fall(2.91,3.65,t);
   c.globalCompositeOperation='lighter';c.lineCap='round';
   const first=side===1?1:-1;
   if(!front){
     rays(t,lite);
     if(!lite){
       for(const dir of [-1,1]){
         const where=mx+348*dir;
         const delay=(dir===side||side===0)?0:.29;
         blast(where,703,t-delay,136,amber);
         spray(fans,t-delay,where,703,-dir,1,ice,true);
         const primary=dir===first;
         const target=primary?1.12:1.45,x=mx+dir*(primary?288:299),y=primary?318:340;
         rocket(t,dir,target-.84,.84,x,y,primary?amber:ice);
         blast(x,y,t-target,138,primary?amber:iris);
         spray(shells[primary?0:1],t-target,x,y,dir,.91,primary?ice:iris)
       }
       for(let i=0;i<3;i++){
         const u=t-.32-i*.23;
         blast(mx+137*(i-1),459,u,118,honey)
       }
       blast(mx,330,t-1.86,184,iris);
       spray(shells[2],t-1.86,mx,330,1,1.11,ice)
     }
   }else if(!lite){
     for(const a of dust){
       const u=t-a.start;if(u<0||u>=a.life)continue;
       const x=mx+a.side*(a.x+29*Math.sin(a.phi+u*2.4)),y=a.y+u*(a.v+57*u);
       if(y>716)continue;
       const avoid=rise(474,532,y)*fall(604,641,y);
       const k=rise(0,.21,u)*fall(.50,1,u/a.life)*rise(211+139*avoid,277+118*avoid,Math.abs(x-mx));
       if(k<.012)continue;
       const phase=a.phi+u*7.7,sheen=Math.cos(phase),v=a.size*(.29+.71*Math.abs(sheen));
       if(v<1.3)glow(x,y,4.9,a.hue,k*.95);
       else if(sheen>.91)glint(x,y,v*2.35,a.hue,k*.83);
       else{
         c.save();c.translate(x,y);c.rotate(phase*.53);
         c.globalAlpha=opacity*k*.86;c.fillStyle=palette[a.hue];c.fillRect(-v*.52,-a.size,v,a.size*2);
         c.restore()
       }
     }
   }
   c.restore()
 }
 function edge(x,t,lite){
   if(!(t>=0&&t<.72))return;
   prepare();c.save();c.beginPath();c.rect(530,150,896,570);c.clip();
   opacity=c.globalAlpha*fall(.39,.72,t);c.globalCompositeOperation='lighter';
   if(lite)glow(x,702,43,honey,.61);
   else{
     blast(x,703,t,67,amber);
     spray(fans,t,x,703,x<mx?1:-1,.68,ice,true,23)
   }
   c.restore()
 }
 return {draw,edge}
})();
function hoonPyro(age,lite,front,side){hoonLights.draw(age,lite,front,side)}
function hoonEdge(x,age,lite){hoonLights.edge(x,age,lite)}

// Transparent observatory for the offline player. All movement follows the existing
// 13-segment clock. Drawing never samples randomness or updates the round.
const orbitField=(()=>{
 const gate=PY-DY-19,foot=704;
 // Keep every pin and landing exactly on its scheduled beat. At a collision
 // the velocity reverses vertically, then constant gravity takes over.
 function position(path,p){
   const phase=clamp(p)*13,k=Math.min(12,Math.floor(phase)),f=phase-k;
   if(!k)return [X,gate+DY*f*f];
   let offset=0;
   for(let i=0;i<k-1;i++)offset+=path[i]==='R'?1:-1;
   const dir=path[k-1]==='R'?1:-1;
   const height=k===12?DY+4:DY;
   const rebound=1.92+.22*(k>1&&path[k-1]!==path[k-2]?1:0);
   return [X+(offset+dir*f)*DX/2,PY+(k-1)*DY-19+height*f-DY*rebound*f*(1-f)]
 }
 const jewels=[
   ['#fff4ae','#ffb82e','#fb6e16','#742705','#361503'],
   ['#ffccd0','#ff6886','#ed315e','#800e3c','#360720'],
   ['#ffbbf2','#f777db','#cc33b4','#78166e','#360638'],
   ['#e5ceff','#b58bff','#8c54f8','#4926ab','#200c51'],
   ['#c4edff','#81c6ff','#5389fd','#2746a2','#0c1a4d'],
   ['#acfffa','#4ae3fb','#22b5e9','#0b658c','#042342'],
   ['#c8fffc','#62f6d7','#24cfb4','#0a796e','#042b32']
 ];
 const tint=k=>jewels[Math.min(k,12-k)];
 const lights=['#ffba3a','#54faff','#bc82ff','#ff79bf','#ffe978','#79acff','#8cffe1','#ff9d60','#b597ff','#72eaff'];
 const xOf=k=>X+(k-6)*DX;
 const sq=x=>x*x;
 const arc=(x,y,r,a,d,col,w)=>{c.beginPath();c.arc(x,y,r,a,a+d);paint(null,col,w)};
 // Bake the precision machining, pin faces, number keys and glass into reusable
 // atlases. Restore the caller's drawing target and its transform even on failure.
 let still,keys,orbs;
 function bake(w,h,z,paintLayer){
   const parent=c,a=surface(w,h,z);
   try{drawTo(a,z);paintLayer()}finally{c=parent}
   return a
 }
 function crystal(x,y){
   c.save();c.translate(x,y);
   halo(0,2,15,'#060521be');
   circ(0,2,7.55,'#04071a','#96abff37',.8);
   circ(0,.48,7,vert(-6,13,'#f7ffff','#98aeeb','#424376','#181642','#859fff'));
   circ(0,-.5,6,rad(-1.5,-3.7,10,'#ffffff','#e5fbff','#9bc6f8','#6c71c6','#d1d5ff'));
   oval(0,-2.45,5.2,3.25,-.24,vert(-6,7,'#ffffffeb','#ffffff20'));
   arc(0,-.4,5.3,.33,1.35,'#c7faff',.95);
   oval(-2.1,-3.3,2.9,1.05,-.5,'#fff');
   circ(3,-2,.79,'#ffffffdb');c.restore()
 }
 function frameLayer(){
   c.translate(-540,-150);
   // Thin sapphire glass lets the nebula show through between the rows.
   const triangle='M978 178 L1371 690 Q1388 714 1361 714 H595 Q568 714 585 690 Z';
   stroke(triangle,null,0,vert(178,536,'#12193b08','#15164447','#0b103566','#060b22aa'));
   for(const side of [-1,1]){
     c.save();c.translate(X,PY);c.scale(side,1);
     c.rotate(-Math.atan(29/38)); // local +Y runs along the rail
     const len=Math.hypot(29,38),edge=60;
     c.translate(edge,46);
     const line=(x,y,d,hue,w)=>seg([[x,y],[x,y+d]],hue,w);
     const silver=vert(-56,615,'#9ddfff00','#acdfffaf','#54558aac','#e7daffea','#655d98a2','#e8b46b');
     line(0,-36,575,vert(-36,575,'#090a2300','#060a26ba','#020419'),9);
     line(0,-36,575,silver,1.5);
     line(7,-36,564,'#aac0ff36',.9);
     line(-10,-28,555,'#989eff44',.9);
     for(let j=0;j<12;j++){
       const y=j*len;
       rr(-4,y-6,8,12,3,'#080d2e',silver,1);
       rr(-1.8,y-3.9,3.6,7.8,1.7,j<9?'#80acff':'#ffc983');
       if(j<11)for(let i=1;i<=4;i++)line(7,y+i*len/5,1,'#8fbbfd6b',2)
     }
     c.restore()
   }
   for(let row=0;row<12;row++)for(let j=0;j<=row;j++)
     crystal(X+(j-row*.5)*DX,PY+row*DY);
   // Recessed collector and a fine brass edge underneath the keys.
   rr(X-391,716,782,73,18,'#030419c0','#9baeff47',1);
   rr(X-386,720,772,65,13,vert(720,65,'#283258','#080f20','#0b0f24'),'#c4deff4a',1.2);
   for(let k=0;k<12;k++){
     const x=xOf(k)+DX/2;
     rr(x-1.7,707,3.4,29,1.7,vert(707,29,'#b1d4ff','#484374','#0a112b'));
     circ(x,708,1.6,'#e0f6ff')
   }
   for(const side of [-1,1]){
     c.save();c.translate(X,796);c.scale(side,1);
     seg([[13,0],[373,0]],horiz(13,360,'#f1b473','#cabfff73','#a49dff00'),1.1);
     circ(18,0,1.7,'#ffc88d');c.restore()
   }
   sparkle(X,796,7.8,1.36)
 }
 function payKey(k,lit){
   const [ice,face,base,rim,ink]=tint(k);
   rr(-27.6,2,55.2,52,9,'#040618');
   rr(-26.7,0,53.4,50,8.5,vert(0,50,face,base,rim,rim),lit?'#ffe8ac':rim,1.1);
   rr(-26.7,0,53.4,44,8.5,vert(0,44,ice,face,base),lit?'#fff':ice,lit?2.15:.8);
   rr(-25,1,50,41.3,7.7,vert(1,41,ice+'df',face,face,base),'#ffffff49',.8);
   c.save();c.clip();
   oval(-9,-3,44,19,-.14,vert(-1,21,'#ffffff87','#ffffff00'));
   if(lit)rr(-26,0,52,44,0,vert(0,44,'#fffceec9','#ffffff36','#fff5b25c'));
   c.restore();
   seg([[-17,2.25],[17,2.25]],'#ffffffaf',1.15);
   const str=capText(k),size=str.length>3?18:19;
   text(str,0,24,size,'#ffffff58','center',800,'Arial');
   text(str,0,23,size,ink,'center',800,'Arial')
 }
 function glass(i){
   const light=lights[i],deep=['#ac3002','#0048a9','#5710b3','#ae165f','#ca630a','#192d98','#046981','#b93013','#4010b4','#153ba1'][i];
   halo(0,0,27,light+'96');
   circ(0,1,12.6,'#0403229c');
   circ(0,0,12.15,rad(-4,-5,18,'#fffef2',light,deep,deep,light),light,1.2);
   c.save();c.clip();
   circ(1.8,6,13,rad(2,6,13,'#ffffff',light,light+'aa',deep+'00'));
   oval(-.35,-3.8,11.4,7,-.12,vert(-11.5,14,'#fffbe998',light+'46',deep+'79'));
   oval(-4.4,-6.6,4.45,2.05,-.69,'#fffffb');
   oval(3.1,-8.7,2.9,.87,.39,'#ffffffbf');
   arc(0,0,10.7,-.72,.96,'#ffeaf8b6',.95);
   arc(0,.1,10.3,1.81,1.18,'#ffffefcf',.88);
   c.restore()
 }
 function prepare(){
   if(orbs)return;
   still=bake(876,662,2,frameLayer);
   keys=bake(DX*13,112,3,()=>{
     for(let j=0;j<2;j++)for(let k=0;k<13;k++){
       c.save();c.translate(DX*(k+.5),j*56+2);payKey(k,j);c.restore()
     }
   });
   orbs=bake(560,56,3,()=>{
     for(let i=0;i<10;i++){c.save();c.translate(i*56+28,28);glass(i);c.restore()}
   })
 }
 function marbleAt(x,y,i,clock,compression=0){
   c.save();c.translate(x,y);
   if(compression){
     c.translate(0,1.15*compression);
     c.scale(1+.088*compression,1-.088*compression)
   }
   c.drawImage(orbs,i*168,0,168,168,-28,-28,56,56);
   // The refraction spins inside a fixed reflection from the overhead softbox.
   c.rotate(clock);
   arc(0,0,8.8,.6,1.28,'#fffefcb8',1.1);
   circ(7.5,-2,1.1,'#fffceccc');
   c.restore()
 }
 function portal(t,age,idle,lite){
   const pulse=lite?0:sq(1-clamp(age/.36));
   c.save();c.translate(X,gate);
   halo(0,0,55+27*pulse,'#6487ff92');
   oval(0,0,34,34,0,rad(0,0,34,'#3a235e','#181246','#110e30','#c593ee'));
   circ(0,0,31,'#060b28','#e2d6ffbc',1.1);
   const ring=vert(-36,72,'#ffdeb0','#a87cff','#8fe4ff','#9161ef','#ffd9ac');
   c.save();c.rotate(t*.52);
   for(let i=0;i<3;i++){
     arc(0,0,36,i*TAU/3,1.41,ring,2);
     arc(0,0,39,i*TAU/3+1.55,.41,'#ffdaad',1.3);
     const a=i*TAU/3+1.48;circ(36*Math.cos(a),36*Math.sin(a),1.55,'#fff')
   }
   c.restore();
   c.save();c.rotate(-t*.71);
   for(let k=0;k<8;k++)arc(0,0,25.2,k*TAU/8,.55,'#b9e1ffbb',1.25);
   c.restore();
   c.save();c.rotate(-.21+.06*Math.sin(t*.81));
   oval(0,0,64,10,0,null,horiz(-64,128,'#ffdba9','#ebbdff4a','#effaff11','#ffd9c4'),1.16);
   const x=64*Math.cos(t*1.53),y=10*Math.sin(t*1.53);
   halo(x,y,10,'#ff9d50a2');circ(x,y,2.4,'#fff7d3');
   c.restore();
   if(pulse>0){
     c.save();c.globalAlpha*=pulse;
     circ(0,0,40+15*(1-pulse),null,'#bafaff',1.6);
     halo(0,0,52,'#ffce7f');c.restore()
   }
   if(idle)marbleAt(0,2.5*Math.sin(2*t),0,t);
   else {
     halo(0,0,24,'#a385ffad');
     sparkle(0,0,6+1.8*Math.sin(t*2))
   }
   c.restore()
 }
 function sweep(t,busy,elapsed){
   // A moving specular line, and a single illuminated pair of rail inlays per row.
   const phase=busy?elapsed*13/3-1:(t*.53%4-1)*6;
   for(let r=0;r<12;r++){
     const d=phase-r;
     if(Math.abs(d)>1)continue;
     const y=PY+r*DY,hot=1-Math.abs(d),col=r<9?'#86edff':'#ffd194';
     c.save();c.globalAlpha*=hot;
     for(const side of [-1,1]){
       const x=X+side*(75+29*r);
       halo(x,y,25,col+'ce');sparkle(x,y,6)
     }
     if(!busy)for(let j=0;j<=r;j++){
       const x=X+(j-r*.5)*DX;
       halo(x,y,16,'#80d8ff9b');
       if(!(j%4))sparkle(x-3,y-2,6)
     }
     c.restore()
   }
 }
 function wake(b,u,i,pos,n){
   if(u<.032)return;
   const span=Math.min(u,n>4?.085:.134),steps=n>4?12:19,light=lights[i];
   const pts=[pos],norm=[];
   // A single tapered ribbon avoids a string of overlapping round line caps.
   // Include every actual contact in the sampling grid, even between frames.
   let pin=Math.floor(u*13);
   for(let j=1;j<=steps;j++){
     const sample=u-span*j/steps;
     if(pin>0&&sample<=pin/13){
       if(pin/13!==u&&pin/13!==sample)pts.push(position(b.path,pin/13));
       pin--
     }
     pts.push(position(b.path,sample))
   }
   const end=pts.length-1;
   for(let j=0;j<=end;j++){
     const [x,y]=pts[Math.max(0,j-1)],[xx,yy]=pts[Math.min(end,j+1)];
     const r=(1-j/end)/(Math.hypot(xx-x,yy-y)||1);
     norm.push([(y-yy)*r,(xx-x)*r])
   }
   function ribbon(width,head,tail){
     c.beginPath();
     for(let j=0;j<=end;j++)c.lineTo(pts[j][0]+width*norm[j][0],pts[j][1]+width*norm[j][1]);
     for(let j=end;j>=0;j--)c.lineTo(pts[j][0]-width*norm[j][0],pts[j][1]-width*norm[j][1]);
     paint(grad(c.createLinearGradient(...pos,...pts[end]),[head,tail]))
   }
   ribbon(11,light+'c8',light+'0a');
   ribbon(5,light,light+'24');
   ribbon(1.9,'#ffffff',light+'22')
 }
 function contact(b,u,i,n){
   const at=u*13,k=Math.floor(at),q=(at-k)/(n>4?.74:.96);
   if(!k||k>12||q>=1)return;
   const [x]=position(b.path,k/13),y=PY+(k-1)*DY,col=lights[i];
   c.save();c.translate(x,y);c.globalAlpha*=1-q;
   halo(0,0,34,col+'bb');
   circ(0,0,6.4,'#ffffea');
   circ(0,0,8+19*(2*q-q*q),null,col,1.2);
   // Contact fans stay symmetric. No ray encodes the next branch of the path.
   for(let j=0;j<(n>4?4:8);j++){
     const a=(j%2?1:-1)*(1.16+((k*19+i*17+j*31)%17)*.097);
     const length=20+(j*13+k*3+i*7)%30;
     const px=length*Math.sin(a),py=length*Math.cos(a);
     const point=v=>[v*px,v*py+v*v*16];
     seg([point(Math.max(0,q-.17)),point(q)],j%3?col:'#fffbd6',1.6)
   }
   c.restore()
 }
 function touchdown(x,age,col){
   const q=age/.37;
   if(q>=1)return;
   c.save();c.translate(x,foot);c.globalAlpha*=sq(1-q);
   halo(0,0,64,col+'da');
   oval(0,7,13+59*(2*q-q*q),5+13*q,0,null,col,1.8);
   for(let j=0;j<6;j++){
     const theta=(j-2.5)*.48,v=46+23*(j%3);
     const xx=Math.sin(theta)*v,yy=-Math.cos(theta)*v;
     const point=a=>[a*xx,a*yy+22*a*a];
     seg([point(Math.max(0,q-.15)),point(q)],j%2?col:'#fff',1.6)
   }
   c.restore()
 }
 function coronation(x,age){
   if(age<0||age>1.22)return;
   const q=age/1.22;
   c.save();
   c.globalAlpha*=clamp((1-q)*2.2);
   // A pair of orbital trails rise above the winning key, then break into stardust.
   const lift=1-(1-clamp(q*1.55))**3;
   c.save();c.globalAlpha*=1-lift;
   halo(x,foot-55*lift,140+84*lift,'#ffa548aa');
   for(let dir of [-1,1])oval(x,foot-65*lift,32+220*lift,7+54*lift,dir*.28,null,'#ffe4b4',2);
   c.restore();
   for(let j=0;j<54;j++){
     const seed=((j*37+13)%59)/59;
     let p=clamp((q-seed*.106)/(.76+seed*.132));
     if(p<=0||p>=1)continue;
     const h=185+seed*146,dir=Math.sin(j*2.4);
     const px=x+dir*(96+seed*155)*p;
     const py=foot-4*h*p*(1-p);
     const size=(2.6+seed*4.8)*clamp((1-p)*4);
     if(j%3===0){
       halo(px,py,size*2.8,'#ffb55185');sparkle(px,py,size*1.5)
     }else{
       c.save();c.translate(px,py);c.rotate(p*9+j);
       oval(0,0,.5+size*.44*Math.abs(Math.sin(15*p+j)),size,0,
         j%2?'#ffe39c':j%5?'#a3edff':'#c69dff');
       c.restore()
     }
   }
   c.restore()
 }
 function drawKeys(slots,elapsed,lite){
   for(let k=0;k<13;k++){
     const x=xOf(k),bucket=slots[k];
     let shift=0;
     if(bucket){
       const age=Math.max(0,elapsed-3-bucket.index*spacing);
       const col=tint(k)[1];
       shift=lite?1:1+6*Math.exp(-age*9)*Math.sin(age*26);
       halo(x,sy+16,46,col+'87');
       if(!lite)touchdown(x,age,col)
     }
     c.drawImage(keys,k*DX*3,bucket?168:0,DX*3,168,x-DX/2,sy-2+shift,DX,56)
   }
 }
 function render(s,t){
   prepare();
   const {batch,p,lite}=s,n=batch?batch.count:0;
   const elapsed=n?p*batch.duration:0,age=n?elapsed-batch.duration:0;
   const arrivals=Array(13),flight=[];
   for(let i=0;i<n;i++){
     const u=progressOf(p,i,n);
     if(u<0)break;
     const b=batch.balls[i];
     if(u>=1){
       const bucket=arrivals[b.slot];
       arrivals[b.slot]={index:i,count:bucket?bucket.count+1:1}
     }else flight.push({b,i,u,pos:position(b.path,u)})
   }
   const clock=lite?0:t;
   c.save();c.lineCap=c.lineJoin='round';
   c.drawImage(still,540,150,876,662);
   portal(clock,n?elapsed-Math.min(n-1,Math.floor(elapsed/spacing))*spacing:1,!batch,lite);
   if(!lite)sweep(clock,n>0&&p<1,elapsed);
   drawKeys(arrivals,elapsed,lite);
   if(!lite){
     c.save();c.beginPath();c.rect(528,150,900,568);c.clip();
     for(const {b,i,u,pos} of flight)wake(b,u,i,pos,n);
     for(const {b,i,u} of flight)contact(b,u,i,n);
     if(n&&p>=1&&age<=1.22&&batch.win>batch.bet&&!arrivals[0]&&!arrivals[12])
       coronation(xOf(batch.balls[n-1].slot),age);
     c.restore()
   }
   for(let k=0;k<13;k++){
     const bucket=arrivals[k];
     if(!bucket)continue;
     const {count,index}=bucket,x=xOf(k);
     if(count===1)marbleAt(x,foot,index,0);
     else{
       const col=lights[index];
       halo(x,foot,23,col+'a0');
       circ(x,foot,13.7,'#090c2f',col,1.6);
       arc(x,foot,10.9,-2.5,1.51,'#d6ecff7d',.9);
       text(String(count),x,foot+.5,16,'#fff','center',800,'Arial')
     }
   }
   for(const {i,u,pos} of flight){
     const phase=u*13,hit=phase<1||lite?0:Math.max(0,1-(phase%1)*5);
     marbleAt(pos[0],pos[1],i,lite?0:(pos[0]-X)/12+i+phase*.16,hit)
   }
   c.restore()
 }
 return Object.assign(render,{position})
})();

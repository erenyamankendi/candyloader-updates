// Deterministic optical effects. Only already travelled segments may affect the picture.
// All ages and velocities are evaluated from the existing 13-segment clock, even in replays.
function railLights(at,fade,lite){
 const foot=clamp(at-1,0,11);
 c.save();
 for(const side of [-1,1]){
   c.save();c.translate(X,PY);c.scale(side,1);
   seg([[78,0],[397,418]],'#021719ae',5);
   seg([[78,0],[397,418]],'#84cbb439',1.5);
   if(foot>0&&fade>0){
     c.save();c.globalAlpha*=fade;
     const hue=vert(0,418,'#77ffe4','#27f9d9',[.73,'#30e9d1'],[.79,'#ffc56e'],'#ff823e');
     seg([[78,0],[78+29*foot,38*foot]],hue,1.85);
     if(!lite){
       c.globalAlpha*=.13;seg([[78,0],[78+29*foot,38*foot]],hue,7);
     }
     c.restore()
   }
   for(let j=0;j<12;j++){
     const x=78+29*j,y=38*j,d=at-1-j,warm=j>=9;
     const lum=d<0?0:fade;
     const flare=lite||d<0?0:Math.max(0,1-d/.92)**2;
     const core=warm?'#ffab58':'#4bfadc';
     if(lum>0&&!lite){
       c.save();c.globalAlpha*=lum;
       halo(x,y,14+16*flare,core+(flare>.3?'c0':'65'));
       c.restore()
     }
     circ(x,y,5.5,'#032122',warm?'#da995d92':'#9cd9c574',1.2);
     circ(x,y,3.3,warm?'#72503d':'#295854');
     if(lum>0){
       c.save();c.globalAlpha*=lum;
       circ(x,y,3.7,core);circ(x-.4,y-.7,1.6+1.3*flare,'#fffbe1');
       c.restore()
     }
   }
   c.restore()
 }
 c.restore()
}
function launchGlint(at){
 const u=clamp(at/2),r=26+u*40;
 if(u>=1)return;
 c.save();c.globalAlpha*=1-u;
 halo(X,ay,90,'#64ffe795');
 for(let i=0;i<3;i++){
   let a=TAU/3*i+u*1.24;
   c.beginPath();c.arc(X,ay,r,a,a+1.28);
   paint(null,'#8effe6',2.65*(1-u)+.5);
   sparkle(X+r*Math.cos(a),ay+r*Math.sin(a),3.5*(1-u))
 }
 c.restore()
}
function plume(path,at,x,y){
 // Align the luminous filament with the exact previous curve, including each bounce.
 const hot=ease((at-8.4)/3.38);
 const count=30;
 c.save();
 const points=[[x,y]];
 for(let i=1;i<=count;i++)points.push(position(path,Math.max(0,at-i*.067)/13));
 for(let i=count;i>0;i--){
   const q=1-i/(count+1);
   c.save();c.globalAlpha*=q*q;
   seg([points[i],points[i-1]],hot>.5?'#ffad424a':'#3dffd54a',3+17*q);
   seg([points[i],points[i-1]],i<12?'#ffbc49ec':hot>.5?'#ff873baf':'#49fbe7c4',1+6*q);
   if(i<16)seg([points[i],points[i-1]],'#fff9cd',1.9*q);
   c.restore()
 }
 halo(x,y,64+17*hot,'#ff9b2d70');
 c.restore()
}
function pinPulse(x,y,age,row,dir){
 const final=row>=10;
 const q=clamp(age/1.47),a=(1-q)**1.6, col=final?'#ffba58':'#77ffeb';
 c.save();c.globalAlpha*=a;
 const r=8+(final?39:26)*(1-(1-q)**2);
 halo(x,y,final?61:44,col+'83');
 circ(x,y,r,null,col,1.8);
 circ(x,y,6,'#fff7b7');
 for(let j=0;j<(final?7:3);j++){
   const theta=-.43-(j*.833+row*.327)%2.37;
   const speed=(final?47:31)*(1+((13*j+row*7)%11)/13);
   const xx=dir*speed*Math.cos(theta),yy=speed*Math.sin(theta);
   const loc=v=>[x+v*xx,y+v*yy+v*v*43];
   seg([loc(Math.max(0,q-.11)),loc(q)],j%2?col:'#ffedb0',1.66);
 }
 c.restore()
}
function landingPulse(x,y,seconds,gain){
 if(seconds<0||seconds>=.9)return;
 const u=clamp(seconds/.9),q=1-(1-u)**3;
 // Keep the pay table and the outside slots clear of particles.
 c.save();c.beginPath();c.rect(556,224,838,494);c.clip();
 let ink=gain?'#ffca67':'#a0cdd0';
 c.save();c.globalAlpha*=(1-u)**2;
 halo(x,y,90+100*q,ink+(gain?'99':'48'));
 for(let j=0;j<2;j++){
   const r=(j?9:16)+q*(j?130:201);
   oval(x,y,r,r*.44,0,null,ink,j?1.4:2.1)
 }
 c.restore();
 if(gain){
   for(let i=0;i<33;i++){
     const seed=((i*17+3)%37)/37, dir=Math.sin(i*6.73);
     const secs=clamp((seconds-.064*seed)/(.78+.054*seed));
     if(secs<=0||secs>=1)continue;
     const px=x+dir*secs*(108+88*seed);
     const py=y-secs*(290+271*seed)+secs*secs*400;
     const glint=1.7+2.7*seed, opacity=clamp(secs*8)*clamp((1-secs)*2);
     c.save();c.globalAlpha*=opacity;
     if(i%3===0)sparkle(px,py,glint*1.52);
     else {
       c.translate(px,py);c.rotate(i+secs*(4+8*seed));
       rr(-glint*.54,-glint,glint*1.08,2*glint,1.5,i%2?'#ffcf68':'#83ffe1')
     }
     c.restore()
   }
 }
 c.restore()
}
function pathLights(s,x,y,delta){
 const at=s.p*13,seconds=(s.p-1)*3;
 const fade=1-ease((seconds-.12)/.62);
 railLights(at,fade,s.lite);
 if(s.lite)return;
 // The brass frame catches a moving reflection at the current height of the ball.
 // Keep the pulse away from the controls, and the table still under the pointer.
 if(fade>0){
   c.save();c.globalAlpha*=fade*ease(at/.66);
   const hue=at<10?'#48edda':'#ffac3b';
   const yc=clamp(y+20,239,703);
   for(const side of [-1,1]){
     const edge=800+side*604;
     const reach=1+side*(x-X)/520;
     c.save();c.translate(edge,yc);c.scale(reach*.42,1.6);
     halo(0,0,143,hue+'47');c.restore();
     rr(edge-1.3,yc-125,2.6,250,1,vert(yc-125,250,hue+'00',hue+'d4','#fffce2',hue+'d4',hue+'00'))
   }
   c.restore()
 }
 c.save();c.beginPath();c.rect(554,166,843,552);c.clip();
 if(at<2)launchGlint(at);
 if(at<13)plume(s.path,at,x,y);
 let offset=0;
 for(let n=1;n<=12&&n<=at;n++){
   const d=at-n,dir=s.path[n-1]==='R'?1:-1;
   if(d<1.47)pinPulse(X+offset*DX,PY+(n-1)*DY,d,n,dir);
   offset+=dir*.5
 }
 if(at>=13)landingPulse(x,y,seconds,delta>0);
 c.restore()
}

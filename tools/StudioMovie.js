// A 15 second product film. All game contacts retain the fixed 3/13 s spacing.
function ease(x){x=clamp(x);return x*x*(3-2*x)}
function movie(board,bg,t){
 const enter=ease((t-2.05)/.44),exit=ease((t-12.5)/.5);
 const beat=.5+.5*Math.cos(TAU*t/.45);
 let s=stateAt(t);
 c.save();c.fillStyle='#021111';c.fillRect(0,0,W,H);
 if(t<2.50||t>12.50){
   let end=t>10,lt=end?t-12.5:t;
   c.save();
   // Still photography and independently lit metalwork.
   c.drawImage(bg,0,0,W,H);rr(0,0,W,H,0,rad(800,376,849,'#03222015','#00131168','#040d11a5'));
   let light=lt*.62;
   c.save();c.translate(800,382);
   for(let i=0;i<4;i++){
     let d=275+i*16,part=clamp(lt*1.35-i*.16);
     for(let turn of [0,pi]){
       c.beginPath();c.arc(0,0,d,turn-.66,turn-.66+part*1.32);
       paint(null,vert(-260,540,'#bd722700','#ffd592a1','#fa85090c'),i?1.2:2.6);
     }
   }
   for(let i=0;i<2;i++){
     let side=i?1:-1;
     for(let k=0;k<3;k++){
       let a=lt*1.24+.25*k;
       halo(side*(279+16*k)*Math.cos(a-.82),side*(279+16*k)*Math.sin(a-.82),22,'#fdbd6355')
     }
   }
   c.restore();
   c.save();c.globalAlpha=ease(lt/.48);
   c.translate(800,370+(end?12:0));
   title(0,0,2.48+.065*lt);
   brand(-105,201,1.1);
   text('P U L S E',0,254,17,foam,'center',700,'Arial',4);
   for(const d of [-1,1])seg([[d*86,254],[d*130,254]],'#ffd999ac',1.4);
   c.restore();
   for(let i=0;i<75;i++){
     let x=220+1160*((i*.61803399)%1),y=770-(i*127.3+lt*(16+(i%7)*6))%685;
     c.save();c.globalAlpha=.13+.28*(.5+.5*Math.cos(i*53.2+lt*3));circ(x,y,i%6===0?1.9:1,'#ffe4a8');c.restore()
   }
   // A rolling glass sphere follows the convex bronze sill beneath the wordmark.
   let ph=clamp(lt/2.4),x=310+ph*1000,y=685+45*Math.sin(ph*pi);
   c.save();c.globalAlpha=ease(lt/.6)*(1-ease((lt-1.55)/.74));
   let rail=horiz(251,1100,'#0e736400','#efcd9077','#ffda8eac','#e1a55d82','#ffffff00');
   stroke('M272 716 Q800 819 1328 716',rail,2.5);
   oval(x,y+35,56,6,0,'#00070790');halo(x,y,93,'#ff8a1766');marble(x,y,35);sparkle(x-14,y-20,8+3*beat);
   c.restore();
   rr(0,0,W,H,0,rad(800,460,950,'#00000000','#00000000','#00000073'));
   c.restore()
 }
 if(t>2.05&&t<13.0){
   c.save();c.globalAlpha=enter*(1-exit);
   let z=1,px=800,py=450;
   if(t<3.6){
      z=1+.075*(1-ease((t-2.18)/1.35));
   }else if(t<7.24){
      let u=(t-3.6)/3,v=ease(u/.48),w=ease((u-.66)/.47);
      z=1+v*.39+.13*w;px=800+148*v+40*w;py=450+v*(mix(332,577,ease(u)) -450);
   }else if(t<8.1){
      z=mix(2.06,1.87,ease((t-7.24)/.86));px=420+(t-7.24)*86;py=418;
   }else{
      let u=clamp((t-8.1)/3),d=ease((t-11.09)/1.12);
      const prev=position(s.path,u-.063),next=position(s.path,u+.063),pt=position(s.path,u);
      const x=(prev[0]+next[0]+2*pt[0])*.25,y=mix(236,652,ease(u))*.62+pt[1]*.38;
      z=mix(2.67-.97*ease(u)+.47*ease((u-.69)/.34),1,d);
      px=mix(x,800,d);py=mix(y+22,450,d)
   }
   px=clamp(px,800/z,1600-800/z);py=clamp(py,450/z,900-450/z);
   c.translate(800,450);c.scale(z,z);c.translate(-px,-py);
   live(board,s,t);
   for(let a of [3.1,7.6])if(t>=a&&t<a+.37){
      let q=(t-a)/.37;c.save();c.globalAlpha=1-q;halo(486,427,35,'#73ffda9f');
      circ(486,427,15+q*26,null,'#cbffeecc',1.3);c.restore()
   }
   for(let a of [3.6,8.1])if(t>=a-.17&&t<a){
     c.save();c.globalAlpha=.24*Math.sin(pi*(a-t)/.17);rr(236,482,281,70,14,'#fff');c.restore()
   }
   c.restore();
   rr(0,0,W,H,0,rad(800,450,923,'#00040700','#00040700','#00040760'));
 }
 for(let [start,dur] of [[2.27,.34],[7.24,.14],[8.1,.15],[12.79,.39]]){
    let f=(t-start)/dur;if(Math.abs(f)<1){
      let x=800+f*1080;
      c.save();c.globalAlpha=.23*(1-Math.abs(f));
      c.translate(x,0);c.transform(1,0,-.47,1,0,0);
      rr(0,0,500,900,0,horiz(0,500,'#ffbc3800','#ffefacb8','#ffab2d00'));c.restore()
    }
 }
 let fade=1-ease(t/.45)*ease((15-t)/.5);
 if(fade>0){c.globalAlpha=fade;rr(0,0,W,H,0,'#020f11')}
 c.restore()
}

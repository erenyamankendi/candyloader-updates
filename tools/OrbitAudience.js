// Far stands in the same logical space as the 900 × 680 board. The audience
// follows only the final landing clock. Neither the route nor the payout is read.
const orbitAudience=(()=>{
 const left=-634,top=-224,width=1268,height=456;
 const ramp=(a,b,x)=>{const f=Math.max(0,Math.min(1,(x-a)/(b-a)));return f*f*(3-2*f)};
 const arc=x=>86-.00055*x*x;
 const rim=(x,tier)=>arc(x)*(1+.064*tier)+[0,38,88,150][tier];
 const clear=(x,y)=>ramp(-13,61,Math.abs(x)-226-.762*y)*ramp(223,143,y)
     *ramp(627,531,Math.abs(x))*(x>0?ramp(-100,-46,y):ramp(-224,-145,y));
 let cache;
 function flare(){
   const a=surface(64,64),g=a.getContext('2d');
   const light=g.createRadialGradient(32,32,0,32,32,32);
   for(const [d,v] of [[0,'#fffffff8'],[.077,'#f0fcfff6'],[.13,'#c9deffc2'],[.28,'#94c2ff53'],[.53,'#906cff1c'],[1,'#654bf600']])light.addColorStop(d,v);
   g.fillStyle=light;g.fillRect(0,0,64,64);
   return a
 }
 function build(scale,lite){
   const plate=surface(width,height,scale),g=plate.getContext('2d',{willReadFrequently:true});
   const bulb=flare(),phones=[];
   let seed=2840137;
   const rnd=()=>((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/4294967296);
   g.scale(scale,scale);g.translate(-left,-top);
   function section(i,offset,from=-634,to=634){
     g.beginPath();g.moveTo(from,rim(from,i)+offset);
     const mid=(from+to)/2;
     const a=rim(from,i),b=rim(to,i);
     g.quadraticCurveTo(mid,2*rim(mid,i)-(a+b)/2+offset,to,b+offset)
   }
   function strip(i,y,color,thickness,from,to){
     section(i,y,from,to);g.strokeStyle=color;g.lineWidth=thickness;g.stroke()
   }
   function fog(x,y,rx,ry,rgb,opacity){
     g.save();g.translate(x,y);g.scale(rx,ry);
     const col=g.createRadialGradient(0,0,0,0,0,1);
     col.addColorStop(0,'rgba('+rgb+','+opacity+')');
     col.addColorStop(1,'rgba('+rgb+',0)');
     g.fillStyle=col;g.fillRect(-1,-1,2,2);g.restore()
   }
   // Reflected light in the haze beyond the highest balcony.
   for(const side of [-1,1]){
     fog(side*387,24,220,127,'80,61,193',.3);
     fog(side*468,-19,148,56,'32,115,233',.29);
     fog(side*340,59,92,64,'151,92,216',.29)
   }
   const inks=['#aa98ff','#869aff','#99acff','#c5c9ff','#fee2bd','#ecbcff','#c6edff'];
   for(let i=0;i<3;i++){
     const level=[33,44,56][i],step=2.35+.47*i;
     section(i,0);g.lineTo(634,250);g.lineTo(-634,250);g.closePath();
     g.fillStyle=['#101134e6','#0b0e28ee','#090925ee'][i];g.fill();
     // Distant suites, light spill across the balustrade and gaps between seating blocks.
     strip(i,1,'#534b9b',3.8);
     strip(i,1,'#9cabff',.74);
     strip(i,5,'#060820',4.7);
     for(let x=-630;x<632;){
       const gap=2+rnd()*6,n=11+32*rnd(),tint=rnd()<.21?'#f9c2a99d':'#c2ceff9d';
       strip(i,1,tint,.9,x,x+n);
       for(let a=x+2;a<x+n-2;a+=4){
         if(rnd()<.27)continue;
         g.fillStyle=rnd()<.17?'#e8b98b80':'#898ce05a';
         g.fillRect(a,rim(a,i)+4,1.5+rnd()*1.4,1.5+rnd()*.8)
       }
       x+=n+gap
     }
     for(let row=0;row*step<level-6;row++){
       const dy=7.6+step*row;
       strip(i,dy,'#3d39653d',.7);
       for(let a=-630;a<633;a+=step*(.84+.34*rnd())){
         const x=a+.82*rnd(),y=rim(x,i)+dy+1.48*rnd();
         if(clear(x,y)<.015)continue;
         const aisle=(x-.12*dy*Math.sign(x))/(72+i*12);
         if(Math.abs(aisle-Math.round(aisle))<.03){
           if(row%2===0){g.fillStyle='#b5adf472';g.fillRect(x,y,1.4,.78)}
           continue
         }
         const r=(.35+.64*rnd())*(1+.085*i),lit=rnd()**6;
         const hue=inks[Math.floor(rnd()*inks.length)];
         // Broken rows of shoulders, interleaved with warm house lights and cool screens.
         g.fillStyle='#040620';g.fillRect(x-r,y,r*2,step);
         g.globalAlpha=.075+.68*lit;
         g.fillStyle=hue;
         g.fillRect(x-r*.53,y-r,r*1.13,r*1.4);
         if(lit>.65){
           g.globalAlpha=.31+.47*lit;
           const size=(2+2*rnd())*(1+i*.16);
           g.drawImage(bulb,x-size,y-size,2*size,2*size);
           if(rnd()<.42)phones.push({x,y,r:size,phase:rnd()*6.283,speed:.55+1.44*rnd(),deck:i,alpha:clear(x,y)})
         }
         g.globalAlpha=1
       }
     }
     strip(i,level+1,'#7770dd50',2);
     strip(i,level+2,'#c3aeff80',.77);
     strip(i,level+4,'#070722',2.7)
   }
   strip(3,-1,'#8d87ff8a',1.4);
   // Small banks of distant concert lights illuminate the top of the stands.
   for(const side of [-1,1]){
     for(const dist of [307,398,492]){
       let x=dist*side,y=rim(x,0)-3;
       fog(x,y,63,28,'126,120,244',.66);
       fog(x,y,27,9,'133,167,255',.53);
       for(let j=-2;j<=2;j++){
         const a=x+j*2.8,d=rim(a,0)-3;
         g.drawImage(bulb,a-6,d-6,12,12)
       }
     }
     fog(side*405,84,202,101,'79,59,202',.24)
   }
   g.resetTransform();
   // Retain just the wings. Do not upload or blend an empty layer behind every pin.
   const banks=[];
   for(const x0 of [left,214]){
     const y0=x0<0?-180:-100,bw=420,bh=224-y0;
     const pic=g.getImageData((x0-left)*scale,(y0-top)*scale,bw*scale,bh*scale),d=pic.data;
     for(let y=0,k=3;y<pic.height;y++)for(let x=0;x<pic.width;x++,k+=4)
       d[k]*=clear(x/scale+x0,y/scale+y0);
     const color=surface(pic.width,pic.height),muted=lite?null:surface(pic.width,pic.height);
     color.getContext('2d').putImageData(pic,0,0);
     if(muted){
       for(let k=0;k<d.length;k+=4){
         const lum=.24*d[k]+.62*d[k+1]+.14*d[k+2];
         d[k]=.66*lum;d[k+1]=.73*lum;d[k+2]=.91*lum;d[k+3]*=.82
       }
       muted.getContext('2d').putImageData(pic,0,0)
     }
     banks.push({x0,y0,bw,bh,color,muted})
   }
   if(lite)return {banks,scale,lite};
   // A single diffused cone texture is shared by the banks of moving lights.
   const beam=surface(96,220),bg=beam.getContext('2d'),img=bg.createImageData(96,220);
   for(let y=0,k=0;y<220;y++)for(let x=0;x<96;x++,k+=4){
     const u=y/220,dist=(x-48)/(1.4+41*(1-u));
     img.data[k]=147;img.data[k+1]=153;img.data[k+2]=255;
     img.data[k+3]=77*u*u*Math.exp(-dist*dist*4.5)
   }
   bg.putImageData(img,0,0);
   return {banks,bulb,beam,phones,scale,lite}
 }
 return function orbitAudience(t,lite,batch,p){
   if(!stage.field)return;
   const [x,y,w,h]=stage.field,z=Math.min(w/900,h/680);
   if(!(z>0))return;
   const m=c.getTransform(),scale=Math.min(lite?1:1.75,Math.max(1,Math.round(Math.hypot(m.a,m.b)*z*4)/4));
   if(!cache||cache.scale!==scale||cache.lite!==lite)cache=build(scale,lite);
   const {banks,bulb,beam,phones}=cache;
   c.save();c.translate(x+w/2,y+h/2);c.scale(z,z);
   const alpha=c.globalAlpha,age=batch?(p-1)*batch.duration:10;
   const hold=lite?0:ramp(-.71,-.29,age)*ramp(.20,0,age);
   for(const {x0,y0,bw,bh,color,muted} of banks){
     if(hold>0){c.globalAlpha=alpha*hold;c.drawImage(muted,x0,y0,bw,bh)}
     if(hold<1){c.globalAlpha=alpha*(1-hold);c.drawImage(color,x0,y0,bw,bh)}
   }
   if(lite||hold>=1){c.restore();return}
   c.globalCompositeOperation='lighter';
   // No fixture points at the central play surface or the crescent overhead.
   for(const side of [-1,1])for(const dist of [307,398,492]){
     const x=dist*side,y=arc(x)-3;
     const height=side<0?Math.min(217,218+y):Math.max(0,84+y);
     const sweep=.19*Math.sin(.29*t+dist*.06);
     for(const tilt of [-.27,.10]){
       c.save();c.translate(x,y);c.rotate(side*(tilt+sweep));
       c.globalAlpha=alpha*.55*(1-hold);c.drawImage(beam,-height*.225,-height,.45*height,height);c.restore()
     }
   }
   const wave=age>=0&&age<1.24;
   for(const b of phones){
     const flash=.5+.5*Math.sin(b.phase+b.speed*t);
     const arrival=.09+.62*ramp(237,568,Math.abs(b.x))+.066*b.deck;
     const pulse=wave?Math.max(0,1-Math.abs(age-arrival)/.26)**2:0;
     const glow=flash**9*.72+pulse*.92;
     if(glow<.035)continue;
     c.globalAlpha=alpha*b.alpha*(1-hold)*Math.min(1,glow);
     const r=b.r*(1.1+flash+1.6*pulse);
     c.drawImage(bulb,b.x-r,b.y-r,2*r,2*r)
   }
   c.restore()
 }
})();

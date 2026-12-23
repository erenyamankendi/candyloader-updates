// The cloud volume, ice rings and starlight share one deterministic, size-keyed sky plate.
// Only the scintillation of a few foreground stars is drawn on live frames.
function orbitSky(w,h,t,lite){
 if(!(w>0&&h>0))return;
 const m=c.getTransform(),scale=Math.min(2,Math.hypot(m.a,m.b)||1,(lite?1680:2800)/w,(lite?1050:1650)/h);
 const width=Math.max(1,Math.round(w*scale)),height=Math.max(1,Math.round(h*scale));
 let sky=orbitSky.cache;
 if(!sky||sky.plate.width!==width||sky.plate.height!==height||sky.lite!==!!lite)
   sky=orbitSky.cache=orbitSkyPlate(width,height,!!lite);
 c.save();
 c.drawImage(sky.plate,0,0,w,h);
 if(!lite){
  c.scale(w/width,h/height);
  c.globalCompositeOperation='lighter';
  const opacity=c.globalAlpha;
  for(const star of sky.lights){
   const {x,y,r,phase,speed}=star;
   const pulse=.5+.5*Math.sin(phase+speed*t);
   c.globalAlpha=opacity*(.09+.69*pulse*pulse);
   c.drawImage(sky.flare,x-r,y-r,2*r,2*r)
  }
 }
 c.restore()
}
function orbitSkyPlate(w,h,lite){
 const plate=surface(w,h),ctx=plate.getContext('2d');
 let seed=0xcad11;
 const rand=()=>((seed=(Math.imul(1664525,seed)+1013904223)>>>0)/4294967296);
 const lut=Float32Array.from({length:65536},()=>rand()*2-1);
 const sat=a=>Math.max(0,Math.min(1,a)),sq=a=>a*a;
 function noise(x,y){
  let i=Math.floor(x),j=Math.floor(y);
  x-=i;y-=j;x*=x*(3-2*x);y*=y*(3-2*y);
  const off=(i+257*j)&65535;
  const a=lut[off],b=lut[(off+1)&65535],d=lut[(off+257)&65535],e=lut[(off+258)&65535];
  return (a+x*(b-a))*(1-y)+(d+x*(e-d))*y
 }
 function cloud(x,y){
  let p=0;
  for(let k=1;k>.055;k*=.535){
   p+=k*noise(x,y);
   const old=x;x=1.63*x-1.26*y+37;y=1.26*old+1.63*y+19
  }
  return p
 }
 // Domain-warped emission and a cooler dust lane roll around a dim central window.
 const f=Math.min(1,(lite?380:680)/w,(lite?230:410)/h);
 const nw=Math.max(1,Math.round(w*f)),nh=Math.max(1,Math.round(h*f));
 const veil=surface(nw,nh),v=veil.getContext('2d'),pixels=v.createImageData(nw,nh),p=pixels.data;
 for(let y=0,k=0;y<nh;y++)for(let x=0;x<nw;x++,k+=4){
  const u=x/nw,z=y/nh,a=3.8*x/nh,b=3.8*z;
  const q=noise(a,b)+.48*noise(2.4*a,2.4*b);
  const twist=cloud(1.4*a+.76*q+29,1.4*b+.68*q+71);
  const dust=cloud(3*a+twist+114,3*b+twist*.65-20);
  const curl=cloud(7*a+twist+dust*.57,7*b+dust);
  const sea=z+.093*q+.049*twist+.015*dust;
  const l=Math.exp(-sq((sea-.51+1.67*u)/.13)-sq(u/.38));
  const r=Math.exp(-sq((sea-.82+1.84*(u-.89))/.143)-sq((u-1)/.29));
  const horizon=Math.exp(-sq((sea-1.025+.19*Math.sin(u*8))/.134));
  const gate=.17+.83*sat(2.85*Math.abs(u-.54)+.51*Math.abs(z-.49)-.41);
  const iris=gate*(l+1.03*r+.38*horizon);
  const density=sat(.54+.25*q+.30*twist+.17*dust+.068*curl);
  const scatter=iris*(.19+.98*density*density);
  const lace=iris*sat(.47+.4*twist+.45*dust+.17*curl)**3;
  const plum=sat(.39+.65*q+.31*twist+.32*Math.sin(5*u+.7)+.18*Math.sin(13*z+twist));
  const bloom=gate*(.33+.51*density+.32*iris);
  const grain=rand()*1.45;
  p[k]  =4+grain+ 9*bloom+scatter*(12+61*plum)+lace*(50+14*plum);
  p[k+1]=6+grain+13*bloom+scatter*(36-22*plum)+lace*44;
  p[k+2]=19+grain+38*bloom+scatter*(95-6*plum)+lace*59;
  p[k+3]=255
 }
 v.putImageData(pixels,0,0);
 ctx.imageSmoothingQuality='high';ctx.drawImage(veil,0,0,w,h);
 const px=.982*w,py=.222*h,radius=Math.min(.219*h,.167*w);
 const unit=h/900,flare=surface(96,96),gl=flare.getContext('2d');
 function glow(g,x,y,r,rgb,alpha){
  const light=g.createRadialGradient(x,y,0,x,y,r);
  for(const [d,power] of [[0,1],[.075,.67],[.26,.21],[.6,.04],[1,0]])
    light.addColorStop(d,'rgba('+rgb+','+power*alpha+')');
  g.fillStyle=light;g.fillRect(x-r,y-r,2*r,2*r)
 }
 glow(gl,48,48,48,'137,184,255',.64);
 gl.translate(48,48);
 for(let i=0;i<4;i++){
  gl.beginPath();gl.moveTo(-3,0);gl.quadraticCurveTo(-.5,-2,0,i%2?-27:-44);
  gl.quadraticCurveTo(.5,-2,3,0);gl.fillStyle='#d3e6ffba';gl.fill();gl.rotate(Math.PI*.5)
 }
 const lights=[],colors=['196,216,255','164,187,255','245,231,255','255,208,181'];
 ctx.globalCompositeOperation='lighter';
 for(let n=0;n<Math.min(5900,Math.round(2610*w/h));n++){
  const x=w*rand(),y=h*rand(),u=x/w,z=y/h;
  const edge=.23+.77*sat(3.1*Math.abs(u-.58)+.62*Math.abs(z-.54)-.42);
  const strength=Math.pow(rand(),5),r=(.18+.79*strength)*unit;
  const color=colors[Math.floor(rand()*colors.length)];
  ctx.fillStyle='rgba('+color+','+((.24+.53*strength)*edge)+')';
  ctx.beginPath();ctx.arc(x,y,Math.max(.34,r),0,Math.PI*2);ctx.fill();
  if(strength>.77)glow(ctx,x,y,5*r,color,.28*edge);
  if(strength>.90&&edge>.62&&sq(x-px)+sq(y-py)>sq(1.29*radius)){
   const size=(3+13*rand()**2)*unit;
   ctx.globalAlpha=.48+.37*rand();ctx.drawImage(flare,x-size,y-size,2*size,2*size);ctx.globalAlpha=1;
   if(!lite&&lights.length<32)lights.push({x,y,r:size,phase:6.28*rand(),speed:.7+rand()*1.2})
  }
 }
 glow(ctx,px-.63*radius,py-.42*radius,radius*2.6,'97,73,255',.45);
 ctx.globalCompositeOperation='source-over';
 // Ray cast the visible hemisphere and a tilted annulus into one transparent tile.
 const x0=Math.max(0,Math.floor(px-2.4*radius)),y0=Math.max(0,Math.floor(py-1.4*radius));
 const tw=w-x0,th=Math.min(h-y0,Math.ceil(2.8*radius));
 const planet=surface(tw,th),g=planet.getContext('2d'),tile=g.createImageData(tw,th),data=tile.data;
 const tilt=-.38,co=Math.cos(tilt),si=Math.sin(tilt),incl=.21,slant=Math.sqrt(1-incl*incl);
 const lx=-.819,ly=-.407,lz=-.404;
 // Projected radius and fine, concentric opacity bands. Two major divisions separate the rings.
 function ring(r){
  const ice=.65+.22*noise(130*r,10)+.13*noise(391*r,61)+.085*noise(740*r,12);
  return ice*(
   .25*sat((r-1.18)*9)*sat((1.52-r)*60)
   +sat((r-1.535)*8)*sat((1.917-r)*175)*(.82+.18*Math.cos(43*r))
   +.67*sat((r-1.963)*125)*sat((2.193-r)*9)
   +.54*Math.exp(-sq((r-2.216)/.006))
   +.18*Math.exp(-sq((r-2.252)/.003)))
 }
 for(let j=0,k=0;j<th;j++)for(let i=0;i<tw;i++,k+=4){
  const x=(x0+i+.5-px)/radius,y=(y0+j+.5-py)/radius;
  const ax=x*co+y*si,ay=y*co-x*si,dist=Math.sqrt(x*x+y*y);
  let red=0,green=0,blue=0,alpha=0;
  if(dist<1){
   const z=Math.sqrt(1-dist*dist),lat=ay*slant-z*incl;
   const lon=Math.atan2(ax,z*slant+ay*incl);
   const flow=noise(4*lon,lat*13)+.4*noise(17*lon,51*lat);
   const band=lat+.018*flow+.006*noise(31*lon,113*lat);
   const storm=cloud(8*lon+13*band,43*band+flow*.51);
   const silk=noise(12*lon,144*band+storm*.58)+.45*noise(lon*47,278*band);
   const pearl=sat(.46+.21*Math.sin(24*band)+.16*Math.sin(53*band)+.25*storm+.13*silk);
   const lavender=sat(.53+.31*Math.sin(12*band-1)+.17*flow+.19*storm);
   let sun=lx*x+ly*y+lz*z;
   const s=lat/(incl*lz-slant*(ly*co-lx*si));
   if(s>0){
    const projected=Math.sqrt(sq(x+lx*s)+sq(y+ly*s)+sq(z+lz*s));
    if(projected>1.18&&projected<2.3)sun*=1-.58*ring(projected)
   }
   const day=Math.pow(sat(sun+.043),.67);
   const atmosphere=.09+.91*sat(.35+sun);
   const haze=atmosphere*Math.exp(-4.9*z),limb=atmosphere*Math.exp(-21*z);
   const detail=rand()*1.8,night=.13+.87*sq(1-z);
   red=8+detail+night*(8+15*pearl)+day*(45+84*pearl+91*lavender)+179*haze+110*limb;
   green=7+detail+night*(7+4*pearl)+day*(31+110*pearl+16*lavender)+205*haze+119*limb;
   blue=24+detail+night*(32+19*pearl)+day*(125+128*pearl+24*lavender)+262*haze+112*limb;
   alpha=1
  }else if(dist<1.34){
   const a=sat(.26+x*lx+y*ly),d=dist-1;
   const density=Math.exp(-d*20),rim=Math.exp(-d*184);
   red=83+115*rim;green=73+145*rim;blue=245+10*rim;
   alpha=sat((a+.044)*(.53*density+.86*rim))
  }
  const planeZ=ay*slant/incl,ringR=Math.sqrt(ax*ax+sq(ay/incl));
  if(ringR>1.18&&ringR<2.29&&(dist>=1||planeZ>0)){
   // Integrate across the pixel footprint so narrow bands don't break into dots.
   const step=Math.sqrt(ax*ax+sq(ay/(incl*incl)))/(radius*ringR*4);
   const cover=lite?ring(ringR):.25*(ring(ringR-1.5*step)+ring(ringR-.5*step)+ring(ringR+.5*step)+ring(ringR+1.5*step));
   const mix=Math.min(1,cover*.91);
   const along=lx*x+ly*y+lz*planeZ;
   const shadow=along<0?sat(16*(ringR*ringR-along*along-.96)):1;
   const color=.19+.81*shadow,gleam=cover*84+rand()*13;
   const both=mix+(1-mix)*alpha;
   if(both>0){
    const amount=mix/both;
    red+=amount*((150+gleam)*color-red);
    green+=amount*((132+gleam)*color-green);
    blue+=amount*((208+gleam)*color-blue);
    alpha=both
   }
  }
  data[k]=red;data[k+1]=green;data[k+2]=blue;data[k+3]=alpha*255
 }
 g.putImageData(tile,0,0);ctx.drawImage(planet,x0,y0);
 ctx.globalCompositeOperation='lighter';
 glow(ctx,px-.762*radius,py-.647*radius,radius*.67,'163,173,255',.67);
 ctx.globalCompositeOperation='source-over';
 return {plate,lights,flare,lite}
}

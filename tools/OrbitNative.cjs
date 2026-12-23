// Offline only. Build the native cabinet from the same sky, optical field and
// controls as the HTML player. All output belongs to this copy of CandyLoader.
'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {createCanvas,Path2D}=require('@napi-rs/canvas');
const root=path.resolve(__dirname,'..'),local=path.join(root,'.local','orbit');
const art=path.join(root,'src','CandyLoader','Studio','Art');
const source=['StudioArt','StudioMotion','StudioMulti','OrbitSky','OrbitAudience','OrbitField','OrbitCabinet'].map(name=>{
 const js=fs.readFileSync(path.join(__dirname,name+'.js'),'utf8');
 if(name!=='OrbitField')return js;
 // Only the in-memory copy exposes these private painters.
 const hook='return Object.assign(render,{position})';
 assert.equal(js.split(hook).length,2,'Review OrbitField bake hook');
 return js.replace(hook,'return Object.assign(render,{position,frameLayer,portal,payKey,glass})')
}).join('\n');
function cabinet(){
 const state={lite:true,vol:2,count:1,cash:5000,bet:50};
 const stage={field:[528,150,900,680]};
 const choices=[50],locked=false,mobile=false,hover='',pressed='';
 const boxes={drop:{x:235,y:483,w:283,h:71,r:15}};
 const $=()=>({hidden:false,disabled:false});
 const layers=new Map();
 function layer(name,w,h,scale,paint){
   const a=surface(w,h,scale);
   drawTo(a,scale);paint();
   layers.set(name,a)
 }
 // Keep the launch centre, all 78 contacts and the 13 payout slots in the
 // same logical space as StudioTimeline.Marble. Only texture resolution varies.
 assert.deepEqual(caps.map(v=>Math.round(v*100)),nativeCaps);
 assert.deepEqual(quantities,nativeCounts);
 assert.deepEqual(orbitField.position('R'.repeat(12),0),[978,206]);
 assert.deepEqual([W,H,X,PY,DX,DY,sy],[1600,900,978,263,58,38,727]);
 const line=(x,y,w)=>seg([[x,y],[x+w,y]],horiz(x,w,'#ae98ff35','#d2bcff59','#ae98ff35'),1);
 function control(id,x,y,w,h,r){
   boxes[id]={x,y,w,h,r};orbitShell(id)
 }
 function menu(){
   rr(205,176,343,639,31,vert(176,639,'#262340ee','#12122bf2','#101127f2'),vert(176,639,'#bba6fd98','#5e5d9470','#9280ce68'),1.55);
   c.save();c.clip();
   halo(426,181,265,'#895ce64d');halo(527,804,187,'#38248d25');c.restore();
   orbitName(376,231,0);
   line(235,288,283);
   for(let i=0;i<quantities.length;i++)control('n'+i,282+i*48,306,44,40,10);
   rr(240,398,273,59,14,'#090b1f','#716aa365',1.2);
   control('less',240,398,55,59,14);
   control('more',458,398,55,59,14);
   markOrbit('minus',267.5,427.5,1.12);markOrbit('plus',485.5,427.5,1.12);
   orbitPrimary(0);
   line(235,596,283);
   text('LAST ROUND',236,621,13,lilac,'left',700,'Segoe UI, Arial',1.7);
   text('Payout',236,661,17,ash);text('Net result',236,698,17,ash);
   line(235,735,283);
   text('Expected return',236,769,16,ash);
 }
 function header(){
   rr(205,83,1190,81,26,horiz(205,1190,'#10122bb8','#14143080','#16132ec7'),'#aa98fa2c',1.1);
   orbitLogo(249,123,1.02,0);
   control('music',970,101,80,44,13);
   rr(1063,101,187,44,13,'#0d0e25c0','#716aa36a',1.2);
   markOrbit('coin',1088,123,1.12);
   control('sound',1262,96,55,55,17);
   control('out',1324,96,55,55,17);
   markOrbit('close',1351.5,123.5,1.32);
 }
 layer('Table',W,H,2.4,()=>{
   orbitSky(W,H,1.38,false);
   // The native plate freezes the far stands between rounds, behind both the
   // controls and the play surface. Its opacity never depends on the result.
   c.save();c.globalAlpha=.78;orbitAudience(4,false,null,0);c.restore();
   header();menu();
   c.save();c.translate(540,150);orbitField.frameLayer();c.restore();
   c.save();orbitField.portal(1.18,1,false,true);c.restore();
   for(let i=0;i<13;i++){
     c.save();c.translate(X+(i-6)*DX,sy);orbitField.payKey(i,false);c.restore()
   }
 });
 for(let i=0;i<10;i++)layer(i?'Marble'+(i+1):'Marble',54,54,4,()=>{
   c.translate(27,27);orbitField.glass(i)
 });
 for(let i=0;i<7;i++)layer('Key'+i,58,56,3,()=>{
   c.translate(29,1);orbitField.payKey(i,true)
 });
 for(let i=0;i<3;i++)layer('Volume'+i,34,34,4,()=>{
   state.vol=i;markOrbit('vol',17,17,1.24,i?pearl:'#ffad9a')
 });
 layer('Busy',288,76,3,()=>{
   rr(.8,.8,286.4,74.4,15,vert(0,76,'#382d6d','#231d49'),'#aa9cf6',1.5)
 });
 layer('Selected',44,40,4,()=>{
   rr(.8,.8,42.4,38.4,9.4,vert(0,40,'#c2edff','#98bfff','#baa4ff'),'#dfd7ff',1.35)
 });
 // Mock the live overlays only in the QA preview, never on the static cabinet.
 const mock=surface(W,H);drawTo(mock,1);
 const draw=(name,x,y,w,h)=>c.drawImage(layers.get(name),x,y,w,h);
 draw('Table',0,0,W,H);
 const snow='#f7f5ff',blue='#9be6ff',honey='#ffdb95';
 draw('Volume2',1273,107,34,34);
 text('Music',981,123,16,snow);circ(1035,123,4,blue);
 text('$5,000',1232,124,17,snow,'right');
 text('Balls',236,326,16,honey);
 quantities.forEach((v,i)=>{
   const x=282+48*i;
   if(i===0)draw('Selected',x,306,44,40);
   text(String(v),x+22,326,18,i===0?'#111432':snow,'center',700)
 });
 text('Per ball',236,369,16,snow);text('Round limit $1,000',519,369,15,honey,'right');
 text('$50',376,426,25,snow,'center',700);
 text('Total',236,573,16,snow);text('$50',519,573,18,blue,'right',700);
 text(ret(50),519,769,17,blue,'right');
 for(const y of [661,698])text('—',519,y,19,snow,'right');
 text('Ready',584,201,16,blue);
 draw('Marble',951,179,54,54);
 const action=surface(W,H);drawTo(action,1);
 c.drawImage(mock,0,0);
 for(const [x,y,w,h] of [[232,480,288,76],[282,306,236,40],[438,557,80,28],[580,182,200,40],[950,178,56,56],[1108,103,128,40]])
   c.drawImage(layers.get('Table'),x*2.4,y*2.4,w*2.4,h*2.4,x,y,w,h);
 draw('Busy',232,480,288,76);draw('Selected',426,306,44,40);
 quantities.forEach((v,i)=>text(String(v),304+48*i,326,18,i===3?'#111432':snow,'center',700));
 text('$250',519,573,18,blue,'right',700);
 text('…',1232,124,17,snow,'right');text('5 balls falling',584,201,16,blue);
 text('5 balls falling',376,515,20,blue,'center',700);rr(248,540,146,3,0,blue);
 ['RLRLRRLRLLLR','LRLLRRRLLRRL','RRRLLLRLRLRL','LLLRRLLRLLRL','LRLRLRLRRRLL'].forEach((path,i)=>{
   const [x,y]=position(path,.693-i*.06);
   draw(i?'Marble'+(i+1):'Marble',x-22,y-22,44,44)
 });
 return {layers,mock,action}
}
const net=fs.readFileSync(path.join(root,'src','CandyLoader','Logic','PlinkoNet.cs'),'utf8');
function values(name){
 const m=net.match(new RegExp(name+'\\s*=\\s*Array\\.AsReadOnly\\(new\\[\\]\\s*\\{([\\d,\\s]+)\\}'));
 assert(m,'Check native values for '+name);return m[1].split(',').map(Number)
}
const body=cabinet.toString();
const bake=new Function('document','Path2D','assert','nativeCaps','nativeCounts',source+'\n'+body.slice(body.indexOf('{')+1,body.lastIndexOf('}')));
const {layers,mock,action}=bake({createElement:()=>createCanvas(2,2)},Path2D,assert,values('Multipliers'),values('Counts'));
assert.equal(layers.size,23);
const textures=new Map();
for(const [name,canvas] of layers){
 const png=canvas.toBuffer('image/png');
 console.log('Orbit'+name+'.png',canvas.width,canvas.height,png.length);
 assert(png.length<=8*1024*1024,'PNG over native limit: '+name);
 if(name.startsWith('Marble'))assert.equal(canvas.width,216);
 else assert(![112,216,320].includes(canvas.width));
 textures.set(name,png)
}
fs.mkdirSync(local,{recursive:true});
for(const [name,canvas] of [['native-idle',mock],['native-action',action]])
 fs.writeFileSync(path.join(local,name+'.png'),canvas.toBuffer('image/png'));
for(const [name,png] of textures)fs.writeFileSync(path.join(art,'Orbit'+name+'.png'),png);

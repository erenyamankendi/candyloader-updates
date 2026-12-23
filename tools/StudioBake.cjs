// Draw the cabinet with local Skia. All input paths are relative to this project.
const fs=require("fs"),path=require('path');
const {createCanvas,loadImage,Path2D}=require('@napi-rs/canvas');
process.chdir(path.resolve(__dirname,'..'));
const mode=process.argv[2]||'still',A='src/CandyLoader/Studio/Art/',D='.local/cinema/';
const frames='.local/pulse-frames/';
for(let d of ['Studio',A,D,frames])fs.mkdirSync(d,{recursive:true});
const worker=Number(process.argv[3]||0),workers=Number(process.argv[4]||1);
if(!Number.isInteger(worker)||!Number.isInteger(workers)||worker<0||worker>=workers||workers>12)throw new Error('Invalid frame partition');
const document={createElement:()=>createCanvas(2,2)};
async function save(canvas,n,f='png',q=.95){
  let name=n.startsWith('f')?frames+n:n==='Promo.png'?'Studio/CandyLoader-Pulse-4K.png':n.endsWith('.jpg')&&n!=='Table.jpg'?D+n:A+n;
  fs.writeFileSync(name,await canvas.encode(f,Math.round(q*100)));
}
const src=['StudioArt','StudioMotion','StudioMovie','StudioPulse','StudioMulti'].map(n=>fs.existsSync('tools/'+n+'.js')?fs.readFileSync('tools/'+n+'.js','utf8'):'').join('\n');
const run=new Function('Path2D','document','loadImage','save','mode','A','worker','workers',src+'\nreturn (async()=>{'+String.raw`
 if(mode==='marbles'||mode==='still'){
   for(let i=1;i<10;i++){
     const disk=surface(54,54,4);drawTo(disk,4);multiGlass(27,27,i);
     await save(disk,'Marble'+(i+1)+'.png')
   }
   if(mode==='marbles')return
 }
 const img=await loadImage(A+'Lounge.png');
 const layer=surface(W,H,2.4);drawTo(layer,2.4);frame(img);
 if(mode==='english-table'){
   await save(layer,'Table.jpg','jpeg',.966);
   for(let i=0;i<=6;i++){let a=surface(58,56,3);drawTo(a,3);c.translate(29-X-(i-6)*DX,1-sy);keycap(i,true);await save(a,'Key'+i+'.png')}
   return
 }
 const out=surface(W,H,2.4);
 if(mode=='movie'){
   for(let i=worker;i<900;i+=workers){
      drawTo(out,2.4);movie(layer,img,i/60);if(!(i%60))console.log(i);await save(out,'f'+String(i).padStart(6,'0')+'.jpg','jpeg',.98);
   }
 }else{
  await save(layer,'Table.jpg','jpeg',.966);
  const sprite=(n,paint,z=4)=>{let a=surface(n,n,z);drawTo(a,z);paint(n/2);return a}
  await save(sprite(54,v=>marble(v,v,13)),'Marble.png');
  const panel=surface(560,500,2);drawTo(panel,2);
  rr(1,1,558,498,14,vert(0,500,'#163739','#08262b','#05171c'),horiz(0,560,'#cb9753','#ffdf97','#8b5d32','#dca34d'),1.5);
  rr(7,7,546,486,10,null,'#ffe4ac2c',.7);emblem(230,13,.36);text('CandyLoader',244,13,13,cream,'left',700);
  seg([[16,56],[543,56]],'#a2e8db40');seg([[16,467],[543,467]],'#93c7bb47');
  await save(panel,'Panel.png');
  const disabled=surface(288,76,2);drawTo(disabled,2);
  rr(1,1,286,74,14,'#113237','#498178',1.5);await save(disabled,'Busy.png');
  await save(sprite(4,()=>rr(0,0,4,4,0,'#ffffff')),'White.png');
  await save(sprite(80,v=>{halo(v,v,v,'#ffba56a2');circ(v,v,5,'#fff3ba')}),'Impact.png');
  await save(sprite(80,v=>circ(v,v,36,null,'#ffde9f',2)),'Ring.png');
  await save(sprite(28,v=>sparkle(v,v,11)),'Star.png');
  for(let i=0;i<=2;i++)await save(sprite(34,v=>volumeIcon(v,v,i)),'Volume'+i+'.png');
  for(let i=0;i<=6;i++){let a=surface(58,56,3);drawTo(a,3);c.translate(29-X-(i-6)*DX,1-sy);keycap(i,true);await save(a,'Key'+i+'.png')}
  const shot=(t)=>{drawTo(out,2.4);live(layer,stateAt(t),t)};
  shot(10.706);await save(out,'Promo.png');
  const thumb=surface(1280,720);for(let [t,n] of [[0,'idle'],[10.706,'ball'],[11.43,'hit'],[3.74,'launch'],[4.95,'bounce']]){
   shot(t);drawTo(thumb,.8);c.drawImage(out,0,0,1600,900);await save(thumb,n+'.jpg','jpeg',.97)
  }
  if(typeof movie==='function')for(let [i,t] of [0.7,2.1,3.36,4.75,6.7,7.8,9.7,11.4,12.5,13.6].entries()){
   drawTo(out,2.4);movie(layer,img,t);let a=surface(480,270);drawTo(a,.3);c.drawImage(out,0,0,W,H);await save(a,'m'+i+'.jpg','jpeg')
  }
 }

`+'})();');
run(Path2D,document,loadImage,save,mode,A,worker,workers).catch(e=>{console.error(e);process.exitCode=1});

// Original transparent lettering shared by the Unity and browser boards.
'use strict';
const {createCanvas,Path2D}=require('@napi-rs/canvas');
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
process.chdir(path.resolve(__dirname,'..'));
const folder='src/CandyLoader/Studio/Art/',scratch='.local/hoon/';
fs.mkdirSync(scratch,{recursive:true});
const plate=createCanvas(1200,780),proof=plate.getContext('2d');
proof.fillStyle='#120d26';proof.fillRect(0,0,1200,780);
let c;
function grad(x,y,x1,y1,stops){
 const g=c.createLinearGradient(x,y,x1,y1);
 stops.forEach((a,i)=>Array.isArray(a)?g.addColorStop(a[0],a[1]):g.addColorStop(i/(stops.length-1),a));
 return g
}
const brass=(a,b)=>grad(0,a,0,b,['#fffbd6',[.13,'#fff398'],[.32,'#eea438'],[.49,'#fff6b9'],[.506,'#ae4b0d'],[.58,'#f2a922'],[.85,'#fffaba'],'#ee9838']);
const poly=(p,f,s,l=1)=>{const q=new Path2D(p);if(f){c.fillStyle=f;c.fill(q)}if(s){c.lineWidth=l;c.strokeStyle=s;c.stroke(q)}};
const spark=(x,y,z)=>{
 c.save();c.translate(x,y);c.scale(z,z);
 const g=c.createRadialGradient(0,0,0,0,0,2.5);g.addColorStop(0,'#fffddbba');g.addColorStop(1,'#ff8e1500');
 c.fillStyle=g;c.fillRect(-3,-3,6,6);
 poly('M0 -1.55 Q.05 -.12 1.63 0 Q.08 .06 0 1.6 Q-.05 .12 -1.63 0 Q-.06 -.09 0 -1.55Z','#fffdea');
 c.restore()
};
function type(word,font,tracking,x,baseline,width,fill,edge,weight){
 c.save();c.font=font;c.textAlign='center';c.textBaseline='alphabetic';c.letterSpacing=tracking+'px';
 const m=c.measureText(word);c.translate(x,baseline);c.scale(width/m.width,1);
 if(edge){c.strokeStyle=edge;c.lineWidth=weight;c.strokeText(word,0,0)}
 if(fill){c.fillStyle=fill;c.fillText(word,0,0)}
 c.restore()
}
function make(which,w,h,render,centers){
 const z=4,a=createCanvas(z*w,z*h);c=a.getContext('2d');
 c.scale(z,z);c.lineJoin='round';c.lineCap='round';
 render();
 const pixels=c.getImageData(0,0,a.width,a.height).data;
 for(let x=0;x<a.width;x++)for(const y of [0,a.height-1])assert(pixels[(y*a.width+x)*4+3]<32,'clipped edge '+which);
 for(let y=0;y<a.height;y++)for(const x of [0,a.width-1])assert(pixels[(y*a.width+x)*4+3]<32,'clipped edge '+which);
 fs.writeFileSync(folder+'Hoon'+which+'.png',a.toBuffer('image/png'));
 for(const [x,y]of centers)proof.drawImage(a,x-w*.84,y-h*.84,w*1.68,h*1.68);
 console.log(which,a.width,a.height)
}
make('Seven',150,174,()=>{
 const glyph='M19 16 Q33 19 46 17 C77 11 99 24 126 13 L136 21 L132 43 C105 73 93 110 89 149 L42 149 C45 118 62 84 90 53 C72 58 51 48 39 55 L32 66 L11 63 Z';
 const inner='M24 23 Q34 26 46 24 C68 17 103 31 125 21 L129 25 L126 40 C98 71 86 109 82 142 L50 142 C55 111 77 76 106 44 C81 52 54 39 35 50 L28 59 L19 57Z';
 const set=(f,s,k)=>poly(glyph,f,s,k);
 c.save();c.translate(1,8);set('#462000','#2b0c1e',8);c.restore();
 for(let i=9;i>=1;i--){
  c.save();c.translate(i*.19,i);
  set(grad(0,0,144,8,['#8c3514','#62220f','#d17d2a','#fff6b4','#ef9b27','#9a3d1b','#44101d']),i===9?'#faaa41':'#762411',i===9?2:1);c.restore()
 }
 set(brass(11,148),'#642111',6);
 set(grad(0,0,144,147,['#fffbd8','#f9c55e','#89401c','#ffda6c','#ffefac','#a54e15']),'#fff7bb',2.5);
 poly(inner,grad(0,20,0,143,['#ffcf67',[.17,'#ffa936'],[.35,'#ff4719'],[.56,'#b51024'],[.78,'#ef3320'],'#ffa134']),'#6f2712',2);
 poly('M24 23 Q34 26 46 24 C68 17 103 31 125 21 L129 25 L126 39 L120 36 Q95 44 72 39 Q40 34 26 48 L19 57Z',grad(0,23,0,58,['#fffcc0','#ffc243','#ff7105']));
 poly('M26 26 Q36 28 56 24 Q99 30 123 24 Q92 35 58 30 Q42 29 26 38Z','#fffde6e0');
 poly('M107 44 L119 36 C90 68 73 101 63 132 L50 142 C56 112 76 77 107 44Z',grad(0,35,0,145,['#fff790','#ffac27','#ff7e18','#ffd35b']));
 poly('M126 40 L119 36 C92 72 80 107 73 132 L82 142 Q89 85 126 40Z',grad(0,30,0,144,['#dc5014','#bd1116','#870519','#f36316']));
 poly('M50 142 L63 132 L73 132 L82 142Z','#ffe293');
 poly('M117 39 Q77 90 67 127 Q73 92 117 39Z','#fff7b9bd');
 poly('M20 18 L12 62 L19 57 L24 23Z','#fffbd0');
 poly('M42 149 L50 142 L82 142 L89 149Z','#ffe997');
 poly('M34 64 L39 55 Q47 49 91 54 L104 45 Q54 38 35 50Z','#b36719a0');
 spark(118,19,9);spark(53,144,5.4);spark(27,33,4);
},[[370,371],[600,371],[830,371]]);
make('Crown',540,102,()=>{
 for(const side of [-1,1]){
   c.save();c.translate(270,0);c.scale(side,1);
   poly('M177 40L257 27L245 39L180 49Z M181 54L239 46L226 57L181 61Z M183 66L219 64L202 73L184 73Z',brass(26,74),'#ffe6a7',.9);c.restore()
 }
 const lettering=(y,f,s,w)=>type('JACKPOT','900 82px "Arial Black",Arial',4,270,y,337,f,s,w);
 for(let i=6;i>=0;i--)lettering(78+i,'#802619',i===6?'#220c19':'#964007',i===6?6:3.4);
 lettering(78,null,'#ffbd4c',4);
 lettering(78,grad(0,-61,0,0,['#fffff2',[.36,'#fff9c4'],[.49,'#ffe991'],[.52,'#e28c28'],[.73,'#ffbc42'],'#fff0a8']),'#fff5bb',1.45);
 spark(409,19,8);spark(145,76,7)
},[[600,136]]);
make('Final',680,110,()=>{
 const crest='M13 55L52 19L201 14Q340 8 479 14L628 19L667 55L628 88L480 95Q340 103 200 95L52 88Z';
 c.save();c.translate(0,4);poly(crest,'#330919','#4a0b18',5);c.restore();
 poly(crest,grad(0,12,0,98,['#7a2a34','#310e27','#110f2f','#2a1130','#701f26']),brass(10,102),5);
 poly('M26 55L57 24Q340 8 623 24L654 55L623 82Q340 100 57 82Z',null,'#e79a54',1);
 const lab=(y,f,s,w)=>type('MAGNIFICENT','700 60px "Georgia",serif',3.5,340,y,542,f,s,w);
 lab(78,'#792612','#461521',3.6);lab(75,grad(0,-43,0,0,['#fffde6','#fff2aa','#ffcf78','#ffc870','#fff5b7']),'#fff4b8',.9);
 for(const x of [49,631])spark(x,54,8);
 spark(546,19,6);spark(158,87,6)
},[[600,606]]);
fs.writeFileSync(scratch+'gold.jpg',plate.toBuffer('image/jpeg',96));

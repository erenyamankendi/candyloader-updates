// The same cabinet artwork is baked for Unity and for the offline player.
const W=1600,H=900,X=978,PY=263,DX=58,DY=38,sy=727,ay=225;
const caps=[20,5,2,1.4,1.1,.9,.5,.9,1.1,1.4,2,5,20];
const cream='#fff4d5',gold='#ffca7f',foam='#70f2d9',muted='#a4c1bf';
const keycols=['#ff5847','#ff7840','#ffac43','#ffcf65','#e7e3a2','#96d9c4','#57c3b7'];
const surface=(w,h,s=1)=>{const a=document.createElement('canvas');a.width=w*s;a.height=h*s;return a};
const pi=Math.PI,TAU=2*pi,clamp=(x,l=0,h=1)=>Math.max(l,Math.min(h,x)),mix=(a,b,t)=>a+(b-a)*t;
let c;
function grad(g,colors){colors.forEach((z,i)=>Array.isArray(z)?g.addColorStop(...z):g.addColorStop(i/(colors.length-1),z));return g}
function vert(y,h,...colors){return grad(c.createLinearGradient(0,y,0,y+h),colors)}
function horiz(x,w,...colors){return grad(c.createLinearGradient(x,0,x+w,0),colors)}
function rad(x,y,r,...colors){return grad(c.createRadialGradient(x,y,0,x,y,r),colors)}
function rr(x,y,w,h,r,f,stroke,l=1){c.beginPath();c.roundRect(x,y,w,h,r);paint(f,stroke,l)}
function paint(f,s,l=1){if(f){c.fillStyle=f;c.fill()}if(s){c.strokeStyle=s;c.lineWidth=l;c.stroke()}}
function circ(x,y,r,f,s,l){c.beginPath();c.arc(x,y,r,0,TAU);paint(f,s,l)}
function oval(x,y,w,h,rot,f,s,l){c.beginPath();c.ellipse(x,y,w,h,rot,0,TAU);paint(f,s,l)}
function seg(p,s,l=1){c.beginPath();c.moveTo(...p[0]);for(let q of p.slice(1))c.lineTo(...q);paint(null,s,l)}
function stroke(d,s,w=1,f){const p=new Path2D(d);if(f){c.fillStyle=f;c.fill(p)}if(s){c.strokeStyle=s;c.lineWidth=w;c.stroke(p)}}
function halo(x,y,r,color){circ(x,y,r,rad(x,y,r,color,'transparent'))}
function text(t,x,y,size,color=cream,align='left',weight=600,font='"Segoe UI", Arial, sans-serif',spacing=0){
 if(typeof weight==='number')weight=100*Math.round(weight/100);c.font=weight+' '+size+'px '+font;c.fillStyle=color;c.textAlign=align;c.textBaseline='middle';c.letterSpacing=spacing+'px';c.fillText(t,x,y);c.letterSpacing='0px'
}
function shade(x,y,b,col){c.shadowColor=col;c.shadowOffsetX=x;c.shadowOffsetY=y;c.shadowBlur=b}
function sparkle(x,y,r,k=1){c.save();c.translate(x,y);c.scale(r*k,r);stroke('M0 -1 Q.08 -.08 .8 0 Q.08 .08 0 1 Q-.08 .08 -.8 0 Q-.08 -.08 0 -1',null,0,'#fff2c2');c.restore()}
function emblem(x,y,s,ink){
 c.save();c.translate(x,y);c.scale(s,s);c.lineCap='round';c.lineJoin='round';
 c.rotate(-.14);
 let g=ink||vert(-24,50,'#fff2b8','#f9bc67','#bc682e');
 for(const d of [21,13]){c.beginPath();c.arc(0,0,d,.61,TAU-.61);paint(null,g,4.4)}
 circ(-.4,0,5.5,ink||foam);circ(19.4,0,3,g);c.restore()
}
function brand(x,y,k=1){
 c.save();c.translate(x,y);c.scale(k,k);emblem(0,0,.91);
 text('CANDY',35,1,25,cream,'left',900,'"Segoe UI", Arial',1.1);
 text('ARCADE',142,2,13,gold,'left',700,'"Segoe UI", Arial',2.5);c.restore()
}
function title(x,y,k=1){
 c.save();c.translate(x,y);c.scale(k,k);c.rotate(-.066);c.transform(1,0,-.04,1,0,0);
 const f='Georgia,"Times New Roman",serif';
 for(let i=8;i>0;i--)text('Plinko',-1+i*.36,i,78,i>5?'#06191a':i>2?'#884221':'#c77c38','center','italic 700',f,-4);
 text('Plinko',-1,0,78,vert(-38,74,'#fffced','#fff1c3','#f9bc67','#f28e3e'),'center','italic 700',f,-4);
 stroke('M-110 42 C-64 30 39 31 106 42 C54 36 -46 37 -110 48 Z',null,0,vert(33,16,'#ffdb99','#da8735'));
 sparkle(112,-23,11);sparkle(123,-36,4);sparkle(-113,13,5);
 c.restore()
}
function marble(x,y,r){
 c.save();c.translate(x,y);c.scale(r,r);
 halo(0,0,2,'#ff941a70');
 circ(0,.09,1.02,'#281209');
 circ(0,0,1,rad(-.33,-.38,1.46,'#ffdd77','#ff9922','#c94206','#661201','#ff971c'),'#ffd677',.035);
 c.save();circ(0,0,.983,'#00000003');c.clip();
 circ(.07,.08,1,rad(.12,.53,.88,'#fff9a1','#ffac1c','#ff6504b3','#75210025','#34070600'));
 oval(.15,.57,.68,.30,-.2,rad(.14,.65,.66,'#fff8b4d9','#ffc62496','transparent'));
 oval(-.07,-.37,.89,.53,-.15,vert(-.94,1,'#ffefa3b8','#faa14a3b','#5b0f0644'));
 oval(-.42,-.56,.35,.165,-.68,'#fffef0');
 oval(.23,-.69,.19,.042,.35,'#fff5cebb');
 stroke('M.62 -.65 Q.99 -.18 .82 .30 L.72 .25 Q.86 -.09 .54 -.53 Z',null,0,'#ffdd9cde');
 stroke('M-.81 .06 Q-.7 .69 -.05 .77 Q-.69 .55 -.81 .06',null,0,'#ffeca9d0');
 c.restore();c.restore()
}
function pin(x,y,r=6){
 c.save();c.translate(x,y);c.scale(r/6,r/6);
 halo(0,3,13,'#001215e0');circ(0,2,6.4,'#001517');circ(0,-.3,6.25,'#cceae7a0');
 circ(0,0,6,vert(-6,12,'#f6ffff','#a3dadc','#457476','#233e45','#9de4e7'));
 circ(0,-1.05,4.96,rad(-1,-3,8,'#ffffff','#e3fbf4','#9bc0bd','#63888f'));
 oval(-1.3,-3.6,2.45,1.15,-.35,'#ffffffef');c.restore()
}
function volumeIcon(x,y,level,ink=cream){
 c.save();c.translate(x,y);c.lineCap='round';c.lineJoin='round';
 stroke('M-13 -4 L-8 -4 L-2 -10 L-2 10 L-8 4 L-13 4 Z',ink,1.95);
 if(level>0)stroke('M3 -5 Q9 0 3 5',ink,2);
 if(level>1)stroke('M7 -9 Q17 0 7 9',ink,2);
 if(!level)stroke('M3 -4 L11 4 M3 4 L11 -4',ink,2);
 c.restore()
}
function keycap(i,active=false){
 const x=X+(i-6)*DX,a=keycols[Math.min(i,12-i)];
 c.save();c.translate(x,sy);c.lineJoin='round';
 if(active){halo(0,9,60,'#ffbc5899');c.translate(0,3)}
 rr(-28,-2,56,53,10,'#000b10','#93d0c62b',1);
 rr(-26,0,52,48,8,a);
 rr(-26,0,52,48,8,vert(0,49,'#00000000','#00000026','#190702aa'));
 rr(-26,0,52,42,8,active?'#fff0b1':a,active?'#fff6c9':'#fff6ce58',1);
 rr(-24.5,1,49,39,7,vert(0,41,'#ffffff57','#ffffff08','#ffffff00','#00000013'));
 seg([[-18,2],[18,2]],'#fffcde92',1);
 text(('×'+caps[i]),0,21,17,'#12201c','center',800,'Arial');
 c.restore()
}
function frame(img){
 c.imageSmoothingQuality='high';
 c.drawImage(img,0,0,W,H);rr(0,0,W,H,0,'#01131232');
 const metal=horiz(196,1208,'#b27238','#ffdd98','#946135','#52361c','#97602b','#efb866','#764524','#ecc987','#9d5b26');
 c.save();shade(0,14,48,'#000c');rr(194,78,1212,744,35,'#081514');c.restore();
 rr(194,78,1212,744,35,metal,'#372310',1);
 rr(196,80,1208,740,33,vert(80,740,'#203d3a','#081817','#192929','#040b0c'),'#161a0d',2);
 rr(202,86,1196,728,28,'#07191c',metal,1.2);
 c.save();c.clip();
 rr(202,86,1196,728,25,vert(85,730,'#102f32','#0a262a','#061c20'));
 // Dense felt, column and gilded rails
 rr(552,164,846,650,0,rad(979,507,631,'#125354','#09383e','#06282d','#03151d'));
 c.save();
 c.beginPath();c.rect(552,164,846,650);c.clip();
 const pattern=surface(200,200,2),ctx=pattern.getContext('2d');
 let seed=927; const rand=()=>(seed=48271*seed%2147483647)/2147483647;
 for(let i=0;i<43000;i++){ctx.fillStyle=rand()<.5?'#bdf7dd11':'#00071026';ctx.fillRect(rand()*400,rand()*400,1+rand(),1)}
 rr(552,164,846,650,0,c.createPattern(pattern,'repeat'));
 for(let i=0;i<2;i++){
   c.save();c.translate(X,0);c.scale(i?-1:1,1);
   for(let k=0;k<5;k++){let xx=124+15*k;
    stroke('M'+xx+' 168 L'+(xx+291)+' 548 L'+(xx+291)+' 698',k==0?'#bfe1c41a':'#71d6c110',1)}
   stroke('M44 240 L383 685 Q392 698 380 699 L341 699',horiz(44,336,'#fcce8412','#ffe2a270','#cc924a4d'),2.2);
   stroke('M53 237 L389 676', '#ffcb7c26',1);
   stroke('M41 251 L373 688','#97fff638',1);
   c.restore()
 }
 for(let i=0;i<170;i++){let x=574+rand()*803,y=182+rand()*529;circ(x,y,rand()*1.1,'#dbfded29')}
 rr(552,164,846,650,0,horiz(552,846,'#000c1499','#00161500','#04131400','#00091455'));
 rr(552,164,846,650,0,vert(164,650,'#020e1769','#03101400','#04151500','#000b13b0'));
 c.restore();
 // Gold-edged side control inset
 rr(202,164,350,650,0,vert(164,650,'#103133','#0a2327','#091e22'));
 halo(365,249,160,'#28ae9334');
 rr(549,164,5,650,0,horiz(549,5,'#00000055','#edc4896b','#000e13'));
 rr(202,86,1196,78,0,vert(86,78,'#193537','#0a2225','#0a1e21'));
 rr(202,160,1196,4,0,'#0003056b');rr(202,161,1196,1.25,0,metal);
 brand(253,124);
 rr(1016,100,235,47,24,'#031619','#52817992',1.3);
 stroke('M1038 118 L1055 114 L1055 119 M1059 121 Q1059 119 1056 119 H1039 Q1036 119 1036 122 V133 Q1036 135 1039 135 H1056 Q1059 135 1059 133 Z M1059 124 H1052 V130 H1059',gold,1.7);
 text('Cash',1070,124,16,muted);
 for(let x of [1290,1352])circ(x,124,22,'#1e3738','#7eaaa44a',1.3);
 stroke('M1345 117 L1359 131 M1359 117 L1345 131',cream,2.35);
 // Hero
 title(375,255);
 seg([[236,337],[517,337]],'#94b7a93a');
 text('Stake',236,369,17,cream);
 rr(235,395,283,65,13,'#03181b','#496b68',1.3);
 for(let x of [267,486]){rr(x-23.5,404,47,47,10,vert(404,47,'#2b494a','#173337'),'#85b7ab55');seg([[x-8,427],[x+8,427]],cream,2.5)}
 seg([[486,419],[486,435]],cream,2.5);
 c.save();shade(0,3,25,'#3fddbb48');rr(235,483,283,70,14,'#238b75');c.restore();
 rr(235,483,283,65,14,vert(483,65,'#8affdd','#56e2b8','#3cd3ac'),'#a8ffe5',1);
 rr(239,486,275,60,11,vert(486,60,'#ffffff23','#ffffff00'));
 stroke('M303 504 V521 M295 514 L303 522 L311 514 M294 529 H312','#043332',2.7);
 text('Drop ball',391,515,23,'#052f2c','center',700);
 seg([[236,590],[517,590]],'#9cd1c138');
 text('LAST ROUND',236,621,13,gold,'left',700,'"Segoe UI",sans-serif',2.35);
 text('Payout',236,661,17,muted);text('Net result',236,698,17,muted);
 seg([[236,735],[517,735]],'#9cd1c138');
 text('Expected return',236,769,15,muted);
 // Top corners
 for(let j=0;j<3;j++)for(let k=0;k<=j;k++)circ(1303+(k-j*.5)*6,196+j*5.5,1.7,'#b1cbc9');
 text('12 rows',1365,201,16,muted,'right');
 // Recessed drop socket at top
 halo(X,ay,55,'#ffc15c3b');
 circ(X,ay,25,vert(ay-25,50,'#a66e34','#ffe5ab','#a56218','#88532f','#fff2a3'));
 circ(X,ay,22,'#04191b','#49341a',2);circ(X,ay,18,'#000f13','#764f32',1);
 // precision pin field
 for(let r=0;r<12;r++)for(let j=0;j<=r;j++)pin(X+(j-r/2)*DX,PY+r*DY);
 rr(589,717,778,71,15,vert(717,71,'#001617','#091b1b','#041114'),'#86bfb340',1);
 for(let j=0;j<13;j++)keycap(j);
 c.restore()
}

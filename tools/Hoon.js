// 20× is the existing payout, never a new transaction. The overlay uses the
// last landing as its one shared cue even if both sides have multiple hits.
const victorySpan=3.65,hoonLead=.58;
let showing777=false;
const edgeSlot=k=>k===0||k===12;
const gotJackpot=b=>!!b&&b.balls.some(x=>edgeSlot(x.slot));
function orbitTail(batch){return gotJackpot(batch)?victorySpan+.08:1.25}
function duringTail(){
 const b=state.batch;
 return b&&state.p<1+orbitTail(b)/b.duration
}
const hoonDemo=(()=>{
 const balls=['LLLLLLLLLLLL','LRRLLRLLRRRL','RRLRRLRLLRLR','LLLRLLRLRLRR','RRRRRRRRRRRR'].map(path=>Object.freeze({path,slot:slotOf(path)}));
 // Nothing from the film is placed in state.batch or state.last.
 return Object.freeze({count:balls.length,balls:Object.freeze(balls),duration:3+spacing*(balls.length-1),preview:true})
})();
const hoonDuration=hoonLead+hoonDemo.duration+victorySpan+.45;
function hoonButton(){
 const {x,y,w,h,r}=boxes.play,off=$('play').disabled;
 c.save();if(off)c.globalAlpha*=.54;
 rr(x,y,w,h,r,vert(y,h,'#653855','#4d1832','#351029'),vert(y,h,'#ffe196','#c17830','#ffc36a'),1.3);
 const cy=y+h*.5;
 text('777',x+w*.5-1,cy,Math.min(w*.4,h*.57),vert(cy-11,24,'#fff8b5','#ffe79e','#ffb352'),'center','italic 800','Georgia,serif',.8);
 c.restore()
}
function hoonPlaque(img,x,y,w,h,z=1,tilt=0,gloss=-1){
 if(!img.naturalWidth||z<=.002)return;
 c.save();c.translate(x,y);c.rotate(tilt);c.scale(z,z);
 c.drawImage(img,-w/2,-h/2,w,h);
 if(gloss>=0&&gloss<=1){
    // Clip the moving key light to the silhouette of each transparent plate.
    const scale=1.6,gw=Math.ceil(w*scale),gh=Math.ceil(h*scale);
    const cache=hoonPlaque.cache??=new Map();
    let mask=cache.get(img);
    if(!mask){mask=surface(gw,gh);cache.set(img,mask)}
    const g=mask.getContext('2d');
    g.clearRect(0,0,gw,gh);g.drawImage(img,0,0,gw,gh);
    g.globalCompositeOperation='source-atop';
    const left=(gloss*1.75-.38)*gw,s=gw*.14;
    const beam=g.createLinearGradient(left-s,0,left+s,gh*.075);
    beam.addColorStop(0,'#fff3c000');beam.addColorStop(.54,'#fffde2e8');beam.addColorStop(1,'#fff0d800');
    g.fillStyle=beam;g.fillRect(0,0,gw,gh);g.globalCompositeOperation='source-over';
    c.drawImage(mask,-w/2,-h/2,w,h)
 }
 c.restore()
}
function hoonMoment(s,rate=1){
 const b=s.batch;if(!b||s.p<0)return;
 const lite=s.lite,elapsed=s.p*b.duration;
 let l=0,r=0;
 for(const [i,ball]of b.balls.entries()){
    const age=(elapsed-3-i*spacing)*rate;
    if(age<0)break;
    if(!edgeSlot(ball.slot))continue;
    if(ball.slot===0)l++;else r++;
    if(i<b.count-1&&age<.72)hoonEdge(X+(ball.slot-6)*DX,age,lite)
 }
 if(s.p<1||!(l+r))return;
 const age=(s.p-1)*b.duration*rate;
 if(age>=victorySpan)return;
 const side=l&&r?0:l?-1:1;
 c.save();c.beginPath();c.rect(528,150,900,568);c.clip();
 c.globalAlpha*=1-ease((age-2.98)/.67);
 const reveal=lite?1:ease(age/.25);
 c.save();c.globalAlpha*=reveal;
 rr(528,150,900,568,0,rad(978,418,487,'#0c061dfd','#160920f5','#160d28c2','#0c092100'));
 halo(978,410,284,'#f3611838');
 if(!lite){
   c.save();c.translate(978,420);c.rotate(age*.11);
   for(let j=0;j<30;j++){
      c.rotate(TAU/30);
      c.beginPath();c.moveTo(0,0);c.lineTo(386,-12);c.lineTo(386,11);c.closePath();
      paint(horiz(0,384,'#ffdd812f','#ff9c4121','#ff911000'))
   }
   c.restore()
 }
 c.restore();
 hoonPyro(age,lite,false,side);
 // Metallic type arrives in three separate beats with damped overshoot.
 const drift=lite?0:Math.sin((age-1.13)*3.1)*2;
 const crown=lite?1:1-(1-clamp(age/.29))**3;
 hoonPlaque(imgs[3],978,278+drift-37*(1-crown),540,102,crown,0,lite?-1:(age-1.36)/.71);
 for(let i=0;i<3;i++){
    const dt=age-(.32+.23*i);
    if(!lite&&dt<-.29)continue;
    const u=lite?1:clamp((dt+.29)/.29),lift=(1-u)**2;
    const kick=lite||dt<0?0:Math.exp(-dt*9)*Math.sin(dt*25);
    const x=978+(i-1)*(137+47*lift),y=418+drift-145*lift+11*kick;
    const size=1+.4*lift-.13*kick;
    c.save();c.globalAlpha*=ease(u*2.3);
    halo(x,y,115,'#ff982432');
    hoonPlaque(imgs[2],x,y,150,174,size,(i-1)*.36*lift,lite?-1:(age-1.18-i*.22)/.39);
    if(!lite&&dt>=0&&dt<.44){
       const pulse=(1-dt/.44)**2;
       halo(x+(i-1)*37,y-44,82,'rgba(255,203,83,'+(.75*pulse)+')');
       sparkle(x+44,y-60,28*pulse)
    }
    c.restore()
 }
 if(lite||age>.91){
    const u=lite?1:clamp((age-.91)/.21),d=age-1.12;
    const z=lite?1:1+.6*(1-u)**2+(d>=0?.11*Math.sin(d*19)*Math.exp(-d*9):0);
    c.save();c.globalAlpha*=ease(u);
    hoonPlaque(imgs[4],978,559+drift+30*(1-u),680,110,z,0,lite?-1:(age-1.69)/.87);
    c.restore()
 }
 hoonPyro(age,lite,true,side);
 if(lite||age>1.16){
    c.save();if(!lite)c.globalAlpha*=ease((age-1.16)/.24);
    const label=l+r===1?'20×':(l+r)+' BALLS   ·   20×';
    const width=l+r===1?128:220;
    rr(978-width/2,626,width,45,22,'#160e25ef','#ffd28cba',1.3);
    text(label,978,649,24,'#ffdf97','center',750,'Segoe UI, Arial',1.7);
    c.restore()
 }
 c.restore()
}
function hoonTheatre(elapsed){
 const {w,h,field}=stage;
 const p=(elapsed-hoonLead)/hoonDemo.duration;
 const s={lite:state.lite,batch:p<0?null:hoonDemo,p:Math.max(0,p),count:hoonDemo.count};
 orbitAudience(elapsed,state.lite,s.batch,s.p);
 orbitFieldView(s,elapsed,field);
 const x=mobile?47:62,top=mobile?68:56;
 text('HOON',x,top,mobile?33:25,amber,'left',800,'Georgia, serif',4);
 text('BEST MOVIES',x,top+(mobile?38:28),mobile?17:12,pearl,'left',600,'Segoe UI,Arial',3);
 const foot=mobile?h-164:h-38;
 text('20×   /   SHOWCASE',w/2,foot,mobile?29:17,pearl,'center',650,'Segoe UI,Arial',2);
 if(mobile)text('Virtual balance unchanged',w/2,foot+49,23,ash,'center');
 orbitControl('back','Close','close',mobile?26:17);
 rr(50,h-20,w-100,3,2,'#403657');rr(50,h-20,(w-100)*clamp(elapsed/hoonDuration),3,2,amber)
}

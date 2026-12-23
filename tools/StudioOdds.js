// Default paths remain twelve independent steps. A custom profile first picks a
// destination and then samples uniformly among paths with that exact right-step count.
const standard=Object.freeze([1,12,66,220,495,792,924,792,495,220,66,12,1]);
let weights=standard;
const sumOf=a=>a.reduce((n,x)=>n+x,0);
const basis=(a,i)=>Math.round(a[i]*10000/sumOf(a));
const standardProfile=a=>a.every((w,i)=>w*4096===standard[i]*sumOf(a));
const validOdds=a=>Array.isArray(a)&&a.length===13&&a.every(w=>Number.isInteger(w)&&w>=0&&w<=10000)&&sumOf(a)>0;
const pct=(x,precision=2)=>(x>0&&x<.01?'<0.01%':x.toLocaleString('en-US',{maximumFractionDigits:precision,minimumFractionDigits:precision})+'%');
function oddsStats(a,unit){
 const total=sumOf(a);
 let above=0,paid=0;
 for(let i=0;i<13;i++){
   const credit=win(unit,i);
   if(credit>unit)above+=a[i];
   paid+=credit*a[i]
 }
 return {total,profit:100*above/total,gross:100*paid/(unit*total)}
}
function availableShare(a,pins){
 let remaining=10000;
 for(const i of pins)remaining-=basis(a,i);
 return remaining
}
function setPercent(a,slot,hundredths,pins=new Set()){
 if(!validOdds(a)||slot<0||slot>12||!Number.isInteger(slot)||!Number.isInteger(hundredths)||hundredths<0||hundredths>10000)
   throw new RangeError('Invalid percentage');
 // Fixed percentages are exact at the displayed precision. Split only the
 // remaining budget among other unlocked slots, with largest remainders.
 const rest=availableShare(a,pins)-hundredths;
 if(rest<0||pins.has(slot)||pins.size>=12)throw new RangeError('Unavailable share');
 const free=i=>i!==slot&&!pins.has(i);
 const base=a.some((v,i)=>free(i)&&v>0)?a:standard;
 const other=sumOf(base.filter((_,i)=>free(i)));
 const out=base.map((v,i)=>i===slot?hundredths:pins.has(i)?basis(a,i):Math.floor(v*rest/other));
 const order=base.map((v,i)=>({i,r:v*rest%other})).filter(p=>free(p.i)).sort((p,q)=>q.r-p.r||p.i-q.i);
 const missing=10000-sumOf(out);
 for(let j=0;j<missing;j++)out[order[j].i]++;
 return out
}
function randomBelow(n){
 const v=new Uint32Array(1),limit=Math.floor(4294967296/n)*n;
 do{crypto.getRandomValues(v)}while(v[0]>=limit);
 return v[0]%n
}
function weightedPath(a,draw=randomBelow){
 let ticket=draw(sumOf(a)),slot=0;
 while(ticket>=a[slot])ticket-=a[slot++];
 let path='',rights=slot;
 for(let left=12;left>0;left--){
   const right=rights===left||(rights>0&&draw(left)<rights);
   path+=right?'R':'L';if(right)rights--
 }
 return path
}

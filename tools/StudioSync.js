// Schedule a whole sequence against one Web Audio origin. Draw using the time
// reaching the output device, not the time at which the renderer enqueued it.
let audio,master,playheads=new Set(),buffers={},fineMs=0;
const level=()=>[0,.32,.74][state.vol];
function prepareAudio(){
 for(const [name,sound] of Object.entries(FOLEY)){
  if(buffers[name])continue;
  const raw=atob(sound),a=new Uint8Array(raw.length);
  for(let i=0;i<raw.length;i++)a[i]=raw.charCodeAt(i);
  const v=new DataView(a.buffer);let p=12;
  while(p+8<=raw.length&&raw.slice(p,p+4)!=='data'){
    const len=v.getUint32(p+4,true);p+=8+len+(len&1)
  }
  if(p+8>raw.length)continue;
  const n=v.getUint32(p+4,true)/4;
  if(n*4+p+8>raw.length||!Number.isInteger(n))continue;
  const b=audio?audio.createBuffer(2,n,48000):new AudioBuffer({length:n,sampleRate:48000,numberOfChannels:2});
  for(let ch=0;ch<2;ch++){
   const d=b.getChannelData(ch);
   for(let i=0;i<n;i++)d[i]=v.getInt16(p+8+i*4+ch*2,true)/32768
  }
  buffers[name]=b
 }
}
function unmute(){
 if(!window.AudioContext)return;
 try{
   if(!audio||audio.state==='closed'){
     audio=new AudioContext({latencyHint:'interactive'});
     master=audio.createGain();master.gain.value=level();master.connect(audio.destination);
     prepareAudio()
   }
   if(audio.state==='suspended'||audio.state==='interrupted')audio.resume().catch(()=>{})
 }catch{audio=null;master=null}
}
function cue(name,pan=0,after=0,volume=1,origin=null){
 if(!audio||!buffers[name])return;
 let v;
 try{
   v=audio.createBufferSource();v.buffer=buffers[name];let tail=v;
   if(pan&&audio.createStereoPanner){let p=audio.createStereoPanner();p.pan.value=pan;v.connect(p);tail=p}
   if(volume!==1){let gain=audio.createGain();gain.gain.value=volume;tail.connect(gain);tail=gain}
   tail.connect(master);playheads.add(v);v.onended=()=>playheads.delete(v);
   v.start((origin??audio.currentTime)+after);return v
 }catch{if(v)playheads.delete(v)}
}
function quiet(){for(const h of playheads){try{h.stop()}catch{}}playheads.clear()}
function outputPosition(ctx,t){
 try{
   const ts=ctx.getOutputTimestamp?.();
   if(ts&&ts.performanceTime>0&&ts.contextTime>=0){
     const ago=t-ts.performanceTime/1000, pos=ts.contextTime+ago;
     if(ago>=-.015&&ago<.28&&pos<=ctx.currentTime+.025&&pos>=ctx.currentTime-.75)
       return pos
   }
 }catch{}
 return ctx.currentTime-clamp((Number(ctx.outputLatency)||0)+(Number(ctx.baseLatency)||0),0,.65)
}
function startClock(trim=fineMs){
 const wall=now(),ctx=audio;
 if(!ctx||!state.vol)return {origin:null,read:t=>Math.max(0,t-wall)};
 const correction=trim/1000;
 const anchor=ctx.currentTime+.018+Math.max(0,-correction);
 let last=0,checked=wall,atClock=ctx.currentTime,broken=false;
 return {origin:anchor,read(t){
   const elapsed=Math.max(0,t-wall);
   // A permanently blocked or interrupted audio device must never trap a round.
   if(ctx.currentTime!==atClock){checked=t;atClock=ctx.currentTime}
   if(!broken&&(ctx.state==='closed'||t-checked>.45)){
     broken=true;quiet()
   }
   const position=broken?elapsed:outputPosition(ctx,t)-anchor-correction;
   last=Math.max(last,Number.isFinite(position)?position:elapsed);
   return last
 }}
}
if(typeof AudioBuffer!=='undefined'){try{prepareAudio()}catch{/* Older engines use createBuffer on the first gesture. */}}

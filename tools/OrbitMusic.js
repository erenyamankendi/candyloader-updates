// Music and effects share the output master, not a pool of one-shot sources.
// Dimming is triggered only by elapsed time. There is no outcome-dependent mix.
let musicLevel=2,scoreVoice=null,scoreCursor=0;
function stopScore(immediate=false){
 const v=scoreVoice;if(!v)return;
 scoreVoice=null;
 const t=v.ctx.currentTime;
 scoreCursor=(v.offset+Math.max(0,t-v.when))%48;
 try{
   if(!immediate)v.level.gain.setTargetAtTime(0,t,.012);
   v.source.stop(t+(immediate?0:.064))
 }catch{try{v.source.stop()}catch{}}
}
function chooseMusic(){
 if(closed||setup||filmStart!=null)return;
 unmute();musicLevel=(musicLevel+2)%3;
 announce(['Music off','Music low','Music on'][musicLevel]+(state.vol?'':'. Master sound is muted.'));
 controls();refresh()
}
function scoreReady(){
 return !!(audio&&master&&buffers.orbit&&state.vol&&musicLevel&&!closed&&!setup&&!document.hidden&&(filmStart==null||replaying||showing777))
}
function cycleScore(){
 const label=['Music off','Music low','Music on'][musicLevel];
 const button=$('music');button.hidden=closed||!!setup||filmStart!=null;
 button.title=label+' · B';button.setAttribute('aria-label',button.title);
 if(!scoreReady()){stopScore(document.hidden||closed);return}
 if(scoreVoice&&scoreVoice.ctx!==audio)stopScore(true);
 try{
   const t=audio.currentTime;
   if(!scoreVoice){
     const source=audio.createBufferSource(),level=audio.createGain(),dimmer=audio.createGain();
     source.buffer=buffers.orbit;source.loop=true;
     level.gain.value=0;dimmer.gain.value=1;
     const eq=audio.createBiquadFilter?.();
     if(eq){eq.type='lowpass';eq.Q.value=.52;eq.frequency.value=15400;source.connect(eq);eq.connect(dimmer)}
     else source.connect(dimmer);
     dimmer.connect(level);level.connect(master);
     const v={ctx:audio,level,dimmer,eq,source,when:t+.014,offset:scoreCursor,id:null};
     source.onended=()=>{
       if(scoreVoice===v)scoreVoice=null;
       for(const part of [source,eq,dimmer,level])part?.disconnect?.()
     };
     source.start(v.when,v.offset);scoreVoice=v
   }
   const v=scoreVoice;
   v.level.gain.setTargetAtTime(musicLevel===2?.48:.205,t,.048);
   const timing=locked?started:(replaying||showing777)?filmStart:null;
   if(v.id===timing)return;
   v.id=timing;
   const gain=v.dimmer.gain,cut=v.eq?.frequency;
   for(const param of [gain,cut]){
      if(!param)continue;
      if(param.cancelAndHoldAtTime)param.cancelAndHoldAtTime(t);
      else param.cancelScheduledValues(t)
   }
   gain.setTargetAtTime(1,t,.19);cut?.setTargetAtTime(15400,t,.18);
   if(!timing||timing.origin==null)return;
   const slow=replaying?2:1, landing=timing.origin+(showing777?hoonLead+hoonDemo.duration:(replaying?state.last:state.batch).duration*slow);
   if(landing<=t)return;
   const hold=Math.max(t,landing-.68*slow);
   // The stands fall silent before the last impact, then the texture blooms back.
   gain.setTargetAtTime(.154,hold,.143*slow);
   cut?.setTargetAtTime(570,hold,.108*slow);
   gain.setTargetAtTime(1,landing+.025,.225);
   cut?.setTargetAtTime(15400,landing+.025,.185)
 }catch{stopScore(true)}
}
function musicMark(x,y,z,ink,t){
 const playing=musicLevel>0&&state.vol>0;
 c.save();c.translate(x,y);c.scale(z,z);
 if(playing){
   for(let j=-2;j<=2;j++){
     const d=(musicLevel===2?1:.72)*(4+2.4*Math.cos(j)+(!state.lite?2.7*Math.sin(6*t+j*2.3):0));
     seg([[j*4,-d],[j*4,d]],ink,2.15)
   }
 }else{
   stroke('M-6 4V-7L7 -10V3M-9 -9L9 9',ink,1.8);
   oval(-9,5,3.8,2.8,-.36,ink);oval(4,4,3.8,2.8,-.36,ink)
 }
 c.restore()
}
function paintMusic(t){
 const {x,y,w,h}=orbitShell('music');
 musicMark(x+(mobile?w/2:22),y+h/2,mobile?1.48:1,musicLevel&&state.vol?ice:ash,t);
 if(!mobile)text(!state.vol?'Muted':['Off','Low','Music'][musicLevel],x+66,y+h/2,15,pearl,'center',600)
}

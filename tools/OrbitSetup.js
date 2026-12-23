// The settings draft is private until Apply. The previous round keeps its original profile.
let setup=null,savedPins=new Set();
const slotIds=standard.map((_,i)=>'chance'+i);
const oddsIds=['classicOdds','equalOdds','pinOdds','pctDown','pctUp','oddsPct','oddsRange',...slotIds];
const fixedSlot=s=>s.pins.has(s.slot)||s.pins.size===12;
const syncIds=['tryBeat','faster','slower','autoSync','syncRange'];
const sharedIds=['tabOdds','tabSound','cancelSetup','saveSetup'];
const gameControls=['soundSettings','less','more','drop','vol','out','play','replay','full','resume','restart','back','motion',...quantities.map(n=>'balls'+n)];
function openSetup(tab='odds'){
 if(locked||closed||filmStart!=null||setup)return;
 quiet();setup={tab,entry:tab==='sound'?'soundSettings':'settings',draft:weights,base:weights,slot:6,pins:new Set(savedPins),trim:fineMs,test:null,error:''};
 syncFields();controls();refresh();$('tab'+(tab==='odds'?'Odds':'Sound')).focus?.({preventScroll:true})
}
function finishSetup(apply,restoreFocus=false){
 if(!setup||locked||filmStart!=null||apply&&(setup.error||!validOdds(setup.draft)))return;
 quiet();
 if(apply){
   weights=Object.freeze([...setup.draft]);savedPins=new Set(setup.pins);fineMs=setup.trim;
   state.error='';announce('Applied. '+(standardProfile(weights)?'Standard odds':'Custom odds')+'. Audio correction '+fineMs+' ms.')
 }
 const entry=setup.entry;document.activeElement?.blur?.();setup=null;controls();refresh();
 if(restoreFocus)$(entry).focus?.({preventScroll:true})
}
function setupControls(){
 const open=!!setup,odds=open&&setup.tab==='odds';
 for(const id of ['settings','soundSettings']){$(id).hidden=open||closed||filmStart!=null;$(id).disabled=locked}
 for(const id of sharedIds)$(id).hidden=!open;
 for(const id of oddsIds)$(id).hidden=!odds;
 for(const id of syncIds)$(id).hidden=!open||odds;
 if(!open)return;
 for(const id of gameControls)$(id).hidden=true;
 $('tabOdds').setAttribute('aria-pressed',String(odds));$('tabSound').setAttribute('aria-pressed',String(!odds));
 $('saveSetup').disabled=!!setup.error;
 $('tabSound').disabled=!!setup.error;
 const pinned=setup.pins.has(setup.slot),budget=availableShare(setup.draft,setup.pins);
 $('pinOdds').disabled=!!setup.error||(!pinned&&setup.pins.size===12);
 $('pinOdds').setAttribute('aria-pressed',String(pinned));
 $('pinOdds').title=pinned?'Unlock':'Keep this probability fixed while editing others';
 $('pinOdds').setAttribute('aria-label',$('pinOdds').title);
 for(const id of ['pctDown','pctUp','oddsPct','oddsRange'])$(id).disabled=fixedSlot(setup)||budget===0;
 $('oddsRange').max=String(pinned?10000:Math.max(1,budget));
 $('syncRange').value=String(setup.trim);
 $('syncRange').setAttribute('aria-valuetext',setup.trim+' milisaniye');
 $('faster').disabled=setup.trim>=300;$('slower').disabled=setup.trim<=-150;
 const total=sumOf(setup.draft);
 for(let j=0;j<13;j++){
   const b=$(slotIds[j]);
   b.setAttribute('aria-pressed',String(j===setup.slot));
   b.setAttribute('aria-label',(j+1)+'. slot '+capText(j)+' '+pct(100*setup.draft[j]/total));
 }
}
function layoutSetup(){
 const boxes=mobile?{
   tabOdds:[34,30,383,78],tabSound:[428,30,398,78],
   classicOdds:[43,202,370,64],equalOdds:[438,202,380,64],
   oddsPct:[343,889,174,68],pctDown:[244,889,83,68],pctUp:[533,889,83,68],oddsRange:[55,962,750,69],pinOdds:[641,889,174,68],
   faster:[42,819,377,86],slower:[441,819,377,86],autoSync:[42,938,776,72],tryBeat:[155,511,550,83],
   syncRange:[64,689,732,91],cancelSetup:[42,1234,273,90],saveSetup:[335,1234,483,90]
 }:{
   tabOdds:[552,82,231,55],tabSound:[798,82,233,55],
   classicOdds:[1030,190,166,44],equalOdds:[1207,190,168,44],
   oddsPct:[986,533,139,52],pctDown:[920,533,54,52],pctUp:[1137,533,54,52],oddsRange:[461,532,426,54],pinOdds:[1205,533,147,52],
   faster:[877,449,213,58],slower:[1102,449,216,58],autoSync:[877,523,441,48],tryBeat:[346,527,300,57],
   syncRange:[875,348,446,68],cancelSetup:[916,731,182,60],saveSetup:[1112,731,255,60]
 };
 for(let j=0;j<13;j++)boxes['chance'+j]=mobile?[44,286+43*j,772,42]:[225+j*89,269,81,212];
 for(const [id,[x,y,b,d]] of Object.entries(boxes)){
   const radius=id.startsWith('chance')?(mobile?8:13):id.endsWith('Range')?d/2:id==='oddsPct'?12:Math.min(mobile?19:15,d/3);
   boxes[id].push(radius);orbitHit(id,x,y,b,d,radius)
 }
 $('oddsPct').style.fontSize=Math.max(16,(mobile?29:22)*stage.k)+'px';
 for(const id of ['oddsRange','syncRange'])$(id).style.setProperty?.('--thumb',(mobile?30:22)*stage.k+'px');
 setupBoxes=boxes
}
let setupBoxes;
function syncFields(){
 const q=basis(setup.draft,setup.slot);
 $('oddsRange').max='10000';
 $('oddsPct').value=(q/100).toFixed(2);
 $('oddsRange').value=String(q);$('oddsRange').setAttribute('aria-valuetext',pct(q/100));
 $('oddsPct').setAttribute('aria-invalid','false');setup.error='';setupControls()
}
function pickSlot(i){
 if(!setup||setup.tab!=='odds')return;
 setup.slot=i;setup.base=setup.draft;syncFields();refresh()
}
function adjustSlot(q,typing=false){
 if(!setup||setup.tab!=='odds')return;
 const s=setup;
 if(fixedSlot(s))return;
 const limit=availableShare(s.base,s.pins);
 if(!Number.isInteger(q)||q<0||q>limit){
   s.error='Enter a value from 0 to '+(limit/100).toLocaleString('en-US')+', with up to two decimal places.';
   $('oddsPct').setAttribute('aria-invalid','true')
 }else{
   s.error='';s.draft=setPercent(s.base,s.slot,q,s.pins);
   if(typing){
     $('oddsRange').value=String(q);$('oddsRange').setAttribute('aria-valuetext',pct(q/100));$('oddsPct').setAttribute('aria-invalid','false')
   }else syncFields()
 }
 setupControls();refresh()
}
function tuneMs(ms){
 if(!setup||setup.tab!=='sound'||!Number.isFinite(ms))return;
 quiet();setup.test=null;setup.trim=clamp(Math.round(ms/5)*5,-150,300);setup.notice='';
 setupControls();refresh()
}
function testSound(){
 if(!setup||setup.tab!=='sound')return;
 if(!state.vol)volume();
 unmute();quiet();
 if(!audio||!state.vol||!buffers.peg1){
   setup.notice=!state.vol?'Sound is muted. Press M to enable.':'Audio device unavailable.';refresh();return
 }
 setup.notice='';setup.test=startClock(setup.trim);
 for(let i=0;i<4;i++)cue('peg1',0,.4+i*.72,.9,setup.test.origin);
 refresh()
}
function bindSetup(){
 $('settings').onclick=()=>openSetup();$('soundSettings').onclick=()=>openSetup('sound');
 for(const [id,tab] of [['tabOdds','odds'],['tabSound','sound']])$(id).onclick=()=>{
   if(!setup||setup.error)return;
   quiet();setup.test=null;setup.tab=tab;setupControls();refresh()
 };
 $('cancelSetup').onclick=e=>finishSetup(false,e?.detail===0);$('saveSetup').onclick=e=>finishSetup(true,e?.detail===0);
 slotIds.forEach((id,i)=>$(id).onclick=()=>pickSlot(i));
 $('classicOdds').onclick=()=>{setup.pins.clear();setup.draft=standard;pickSlot(setup.slot)};
 $('equalOdds').onclick=()=>{setup.pins.clear();setup.draft=Array(13).fill(1);pickSlot(setup.slot)};
 $('pinOdds').onclick=()=>{
   if(!setup||$('pinOdds').disabled)return;
   const {pins,slot}=setup;
   if(!pins.delete(slot))pins.add(slot);
   pickSlot(slot)
 };
 $('pctDown').onclick=()=>adjustSlot(Math.max(0,basis(setup.draft,setup.slot)-100));
 $('pctUp').onclick=()=>adjustSlot(Math.min(availableShare(setup.draft,setup.pins),basis(setup.draft,setup.slot)+100));
 $('oddsPct').onfocus=()=>$('oddsPct').select?.();
 $('oddsPct').oninput=()=>{
   const value=$('oddsPct').value.trim().replace(',','.');
   adjustSlot(/^(?:\d{1,3}(?:\.\d{0,2})?|\.\d{1,2})$/.test(value)?Math.round(+value*100):NaN,true)
 };
 $('oddsPct').onkeydown=e=>{if(e.key==='Enter'){$('oddsPct').blur();e.preventDefault()}};
 $('oddsRange').oninput=()=>adjustSlot(Number($('oddsRange').value));
 $('syncRange').oninput=()=>tuneMs(Number($('syncRange').value));
 $('faster').onclick=()=>tuneMs(setup.trim+10);$('slower').onclick=()=>tuneMs(setup.trim-10);
 $('autoSync').onclick=()=>tuneMs(0);$('tryBeat').onclick=testSound
}
// Only draw within the virtual card. The player owns the full-bleed sky and the hover frame.
const setupInk={white:'#f6f5ff',dim:'#aebada',ice:'#99e6ff',lilac:'#d6bcff',gold:'#ffe0a3',night:'#10132d'};
function panelButton(id,label,mode='plain',font=mobile?27:18){
 const [x,y,w,h,r]=setupBoxes[id],active=mode==='active',solid=mode==='solid',off=$(id).disabled;
 const fill=off?'#181e38':solid?vert(y,h,'#fff0ca','#ffda93','#ffc479'):active?vert(y,h,'#6651b5','#473f99','#363782'):vert(y,h,'#263258','#1c2446');
 const edge=off?'#344061':solid?'#fff4d6':active?horiz(x,w,'#c7a2ff','#cbd5ff','#8bddff'):'#465582';
 rr(x,y,w,h,r,fill,edge,active?2:1.35);
 if(!off&&(active||solid))seg([[x+r,y+2],[x+w-r,y+2]],horiz(x,w,'#ffffff00','#ffffff82','#ffffff00'),1.4);
 text(label,x+w*.5,y+h*.5,font,off?'#8291b8':solid?setupInk.night:setupInk.white,'center',solid?800:650)
}
function track(id,fraction){
 const [x,y,w,h,r]=setupBoxes[id],off=$(id).disabled,d=mobile?15:11,m=y+h/2;
 const u=x+d+(w-2*d)*fraction;
 rr(x,y,w,h,r,'#0b112460');
 rr(x+d,m-4,w-d*2,8,4,'#354366');
 if(fraction>0)rr(x+d,m-4,u-x-d,8,4,off?'#617094':horiz(x,w,'#b187ff','#82ddff'));
 if(!off)halo(u,m,d*2.3,'#94cbff72');
 circ(u,m,d,off?'#8690a7':setupInk.white,off?'#354366':'#aed6ff',2);
 circ(u,m,d*.42,off?'#354366':'#7459d6')
}
function setupPlanet(x,y,r,pulse=0){
 c.save();c.translate(x,y);c.rotate(-.33);
 const k=r*(1+.12*pulse);
 halo(0,0,2.15*r,'#9d70ff69');
 if(pulse>0)halo(0,0,2.3*r,'rgba(149,232,255,'+pulse+')');
 const ring=horiz(-1.68*k,3.36*k,'#92c4ff','#e2f5ff','#d7b7ff','#9273ff');
 c.beginPath();c.ellipse(0,0,k*1.73,k*.36,0,0,Math.PI*2);c.strokeStyle=ring;c.lineWidth=k*.065;c.stroke();
 const ball=c.createRadialGradient(-.45*k,-.62*k,.02*k,-.18*k,-.22*k,1.24*k);
 ['#fff8e2','#a3e2ff','#8e79f6','#342c87','#111842','#8275eb'].forEach((color,i)=>ball.addColorStop([0,.17,.43,.67,.9,1][i],color));
 circ(0,0,k,ball,'#d9caff',1.2);
 if(pulse>0)circ(0,0,k,'rgba(255,243,194,'+pulse+')');
 c.beginPath();c.ellipse(0,0,k*1.73,k*.36,0,0,Math.PI);c.strokeStyle=ring;c.lineWidth=k*.089;c.stroke();
 circ(k*1.28,-k*.69,k*.126,setupInk.gold);
 c.restore()
}
function paintSetup(t){
 const wide=!mobile,w=wide?1600:860,h=wide?900:1360,side=wide?166:9,top=wide?48:8;
 const width=w-2*side,height=h-2*top,odds=setup.tab==='odds',line=wide?160:125;
 const border=horiz(side,width,'#566593','#b89fff','#6c78af','#77d9fc','#606394');
 rr(side,top,width,height,31,vert(top,height,'#1a2146','#0e1531','#0b1026'),border,2.1);
 c.save();c.clip();
 halo(side+130,top-115,490,'#8459f67a');halo(w-side-70,top-90,460,'#219dff42');
 for(let i=1;i<=76;i++){
   const x=side+((i*137.09)%width),y=top+(i*i*73)%112;
   circ(x,y,i%6===0?1.4:.8,i%6===0?'#ebf3ff88':'#e7e2ff42')
 }
 c.restore();
 if(wide){
   setupPlanet(253,109,20);
   text('PLINKO',303,110,25,setupInk.white,'left',800,'Arial',2);
   text(odds?'13 SLOTS':'4 BEATS',1368,110,15,setupInk.ice,'right',700,'Arial',2.5)
 }
 panelButton('tabOdds','Odds',odds?'active':'plain');
 panelButton('tabSound','Audio sync',!odds?'active':'plain');
 const divider=horiz(side,width,'#828bfa00','#8791fc66','#87c8ff66','#828bfa00');
 seg([[side+25,line],[w-side-25,line]],divider,1.5);
 if(odds)paintOdds();
 else paintAudio(t);
 const foot=wide?717:1211;
 seg([[side+25,foot],[w-side-25,foot]],divider,1.5);
 panelButton('cancelSetup','Cancel');
 panelButton('saveSetup','Apply','solid',mobile?29:21);
 if(wide)text('Settings apply until the page is closed.',230,761,17,setupInk.dim)
}
function paintOdds(){
 const a=setup.draft,idx=setup.slot,peak=Math.max(...a),stats=oddsStats(a,state.bet),wide=!mobile;
 const {white,dim,ice,lilac,gold,night}=setupInk;
 if(wide){
   text('Slot probabilities',229,201,30,white,'left',700);
   text('Select a slot and adjust its probability. The remaining share goes to unlocked slots.',230,239,17,dim)
 }else text('Select a slot and edit its probability.',430,164,27,white,'center');
 panelButton('classicOdds','Standard',standardProfile(a)?'active':'plain');
 panelButton('equalOdds','Equal odds',a.every(x=>x===a[0])?'active':'plain');
 const colors=['#ffd188','#ffafb6','#e4a4ff','#c2a3ff','#9fafff','#82caff','#7ce1ef'];
 for(let i=0;i<13;i++){
   const [x,y,w,h,r]=setupBoxes['chance'+i],sel=i===idx,col=colors[Math.min(i,12-i)],mid=x+w/2;
   const v=a[i]/peak,p=pct(100*a[i]/stats.total);
   rr(x,y,w,h,r,sel?vert(y,h,'#483b87','#29295a'):i%2?'#131c39':'#111934',sel?gold:'#2c375d',sel?2:1);
   if(setup.pins.has(i))circ(wide?x+w-13:x+11,wide?y+20:y+21,wide?4:5,gold);
   if(wide){
     text(String(i+1).padStart(2,'0'),mid,y+20,14,sel?gold:dim,'center',600);
     const len=Math.max(3,v*87),top=y+132-len;
     rr(mid-16,y+44,32,88,5,'#080f24');
     if(v>0){
       rr(mid-16,top,32,len,5,vert(top,len,col,col+'67'));
       rr(mid-14,top,28,2,1,'#ffffffb0')
     }
     text(p,mid,y+152,15,sel?gold:white,'center',650);
     rr(x+7,y+171,w-14,33,8,vert(y+171,33,col,col+'d6'));
     text(capText(i),mid,y+187,17,night,'center',800)
   }else{
     text(String(i+1),x+34,y+21,20,sel?gold:dim,'center');rr(x+70,y+5,111,32,6,col);
     text(capText(i),x+125,y+21,21,night,'center',700);
     rr(x+202,y+14,390,14,6,'#080f24');
     if(v>0)rr(x+202,y+14,Math.max(3,v*390),14,6,horiz(x+202,v*390,col+'56',col));
     text(p,x+w-16,y+21,22,sel?gold:white,'right',650)
   }
 }
 const q=basis(a,idx);
 if(wide){
   rr(225,504,1149,110,19,horiz(225,1149,'#222447','#161f3d'),'#39436c');
   text((idx+1)+'. slot   '+capText(idx),250,548,22,white,'left',700);
   text('Probability (%)',250,577,16,dim)
 }else text((idx+1)+'. slot   (%)',49,923,23,white);
 panelButton('pctDown','−','plain',mobile?32:25);panelButton('pctUp','+','plain',mobile?32:24);
 const [x,y,w,h,r]=setupBoxes.oddsPct;
 rr(x,y,w,h,r,'#090f27',setup.error?'#ff967e':'#7f8cc1',1.5);
 text(pct(q/100),x+w/2,y+h/2,mobile?26:20,white,'center',700);
 const pinned=setup.pins.has(idx),available=availableShare(a,setup.pins);
 panelButton('pinOdds',pinned?'Unlock':'Lock',pinned?'active':'plain',mobile?22:17);
 track('oddsRange',clamp(q/(pinned?10000:Math.max(1,available))));
 const gap=wide?394:261;
 const rows=[['Per ball',money(state.bet),white],['Profit chance',pct(stats.profit),lilac],['Expected return',pct(stats.gross),ice]];
 rows.forEach(([tag,val,color],i)=>{
   const cx=(wide?405:169)+gap*i;
   if(i)seg([[cx-gap/2,wide?640:1061],[cx-gap/2,wide?693:1124]],'#43507e',1);
   text(tag,cx,wide?648:1067,wide?16:21,dim,'center');
   text(val,cx,wide?683:1111,wide?26:31,color,'center',700)
 });
 const note=setup.error||(setup.pins.size===12||available===0?'Unlock a slot to make changes.':setup.pins.size?setup.pins.size+' slots locked. Available share '+pct(available/100)+'.':'Odds are per ball. Percentages are rounded.');
 text(note,wide?230:430,wide?804:1177,wide?16:22,setup.error?'#ffab98':setup.pins.size?gold:dim,wide?'left':'center')
}
function paintAudio(t){
 const wide=!mobile,cx=wide?496:430,cy=wide?356:337;
 const {white,dim,ice,gold}=setupInk;
 if(wide)seg([[798,206],[798,583]],vert(206,377,'#7c88ff00','#7c88ff80','#7c88ff00'),1.5);
 text('Sound and impact',cx,wide?211:173,wide?30:38,white,'center',700);
 let phase=-1,pulse=0;
 if(setup.test){
   const age=setup.test.read(t);
   phase=Math.floor((age-.4)/.72);
   if(phase>=0&&phase<4)pulse=1-clamp((age-.4-phase*.72)/.22);
   if(age<3.07)refresh();else{setup.test=null;phase=-1}
 }
 const radius=wide?59:66;
 circ(cx,cy,radius+28,null,'#727cc260',1.5);
 circ(cx,cy,radius+44,null,'#727cc234',1.5);
 if(pulse>0)circ(cx,cy,radius+12+47*(1-pulse),null,'rgba(255,225,163,'+pulse+')',3);
 setupPlanet(cx,cy,radius,pulse);
 for(let i=0;i<4;i++){
   const x=cx+(i-1.5)*32,y=cy+132;
   if(phase===i)halo(x,y,20,'#ffdc8d88');
   circ(x,y,6,phase===i?gold:phase>i?'#8583dc':'#37426c')
 }
 panelButton('tryBeat',!state.vol?'Enable and test':setup.test?'Test again':'Test 4 beats','active');
 const trim=setup.trim,u=wide?1098:430;
 if(wide)text('Audio correction',u,211,24,white,'center',700);
 text((trim>0?'+':'')+trim+' ms',u,wide?284:648,wide?56:43,ice,'center',700);
 track('syncRange',(trim+150)/450);
 const [x,y,w,h]=setupBoxes.syncRange;
 for(const [value,f] of [['−150',0],['0',1/3],['+300',1]]){
   const d=mobile?15:11;
   text(value,x+d+(w-2*d)*f,y+h-.5,wide?15:21,dim,'center')
 }
 panelButton('faster','Sound is late');panelButton('slower','Sound is early');panelButton('autoSync','Reset sync');
 const lines=[setup.notice||(!state.vol?'Sound is muted. Press M to enable.':'Light and sound should coincide.'),'Adjust by 10 ms and test again if needed.','This offset is added to automatic sync.'];
 lines.forEach((s,i)=>text(s,wide?800:430,(wide?620:1064)+i*(wide?29:48),wide?18:24,i?dim:white,'center',i?500:650))
}

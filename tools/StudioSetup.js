// The settings draft is private until Apply. The previous round keeps its original profile.
let setup=null,savedPins=new Set();
const slotIds=standard.map((_,i)=>'chance'+i);
const oddsIds=['classicOdds','equalOdds','pinOdds','pctDown','pctUp','oddsPct','oddsRange',...slotIds];
const fixedSlot=s=>s.pins.has(s.slot)||s.pins.size===12;
const syncIds=['tryBeat','faster','slower','autoSync','syncRange'];
const sharedIds=['tabOdds','tabSound','cancelSetup','saveSetup'];
const gameControls=['less','more','drop','vol','out','play','replay','full','resume','restart','back','motion',...quantities.map(n=>'balls'+n)];
function openSetup(tab='odds'){
 if(locked||closed||filmStart!=null||setup)return;
 quiet();setup={tab,draft:weights,base:weights,slot:6,pins:new Set(savedPins),trim:fineMs,test:null,error:''};
 syncFields();controls();refresh();$('tab'+(tab==='odds'?'Odds':'Sound')).focus?.({preventScroll:true})
}
function finishSetup(apply,restoreFocus=false){
 if(!setup||locked||filmStart!=null||apply&&(setup.error||!validOdds(setup.draft)))return;
 quiet();
 if(apply){
   weights=Object.freeze([...setup.draft]);savedPins=new Set(setup.pins);fineMs=setup.trim;
   state.error='';announce('Uygulandı. '+(standardProfile(weights)?'Standart oranlar':'Özel oranlar')+'. Ses düzeltmesi '+fineMs+' milisaniye.')
 }
 document.activeElement?.blur?.();setup=null;controls();refresh();
 if(restoreFocus)$('settings').focus?.({preventScroll:true})
}
function setupControls(){
 const open=!!setup,odds=open&&setup.tab==='odds';
 $('settings').hidden=open||closed||filmStart!=null;$('settings').disabled=locked;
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
 $('pinOdds').title=pinned?'Sabitlemeyi kaldır':'Diğer yüzdeler değişirken bu oranı sabit tut';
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
   b.setAttribute('aria-label',(j+1)+'. yuva '+capText(j)+' '+pct(100*setup.draft[j]/total));
 }
}
function layoutSetup(){
 const h=mobile?1360:900,w=mobile?860:1600;
 const boxes=mobile?{
   settings:[305,17,222,76],tabOdds:[34,30,383,78],tabSound:[428,30,398,78],
   classicOdds:[43,202,370,64],equalOdds:[438,202,380,64],
   oddsPct:[343,889,174,68],pctDown:[244,889,83,68],pctUp:[533,889,83,68],oddsRange:[55,962,750,69],pinOdds:[641,889,174,68],
   faster:[42,819,377,86],slower:[441,819,377,86],autoSync:[42,938,776,72],tryBeat:[155,511,550,83],
   syncRange:[64,689,732,91],cancelSetup:[42,1234,273,90],saveSetup:[335,1234,483,90]
 }:{
   settings:[464,102,134,43],tabOdds:[552,82,231,55],tabSound:[798,82,233,55],
   classicOdds:[1030,190,166,44],equalOdds:[1207,190,168,44],
   oddsPct:[986,533,139,52],pctDown:[920,533,54,52],pctUp:[1137,533,54,52],oddsRange:[461,532,426,54],pinOdds:[1205,533,147,52],
   faster:[877,449,213,58],slower:[1102,449,216,58],autoSync:[877,523,441,48],tryBeat:[346,527,300,57],
   syncRange:[875,348,446,68],cancelSetup:[916,731,182,60],saveSetup:[1112,731,255,60]
 };
 for(let j=0;j<13;j++)boxes['chance'+j]=mobile?[44,286+43*j,772,42]:[225+j*89,269,81,212];
 for(const [id,[x,y,b,d]] of Object.entries(boxes)){
   Object.assign($(id).style,{left:x/w*100+'%',top:y/h*100+'%',width:b/w*100+'%',height:d/h*100+'%'});
 }
 $('oddsPct').style.fontSize=Math.max(16,(mobile?29:22)*Math.min(innerWidth/w,innerHeight/h))+'px';
 setupBoxes=boxes
}
let setupBoxes;
function syncFields(){
 const q=basis(setup.draft,setup.slot);
 $('oddsRange').max='10000';
 $('oddsPct').value=(q/100).toFixed(2).replace('.',',');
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
   s.error='0 ile '+(limit/100).toLocaleString('tr-TR')+' arasında, en fazla iki ondalık basamak gir.';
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
   setup.notice=!state.vol?'Ses kapalı. M ile sesi aç.':'Ses aygıtı kullanılamıyor.';refresh();return
 }
 setup.notice='';setup.test=startClock(setup.trim);
 for(let i=0;i<4;i++)cue('peg1',0,.4+i*.72,.9,setup.test.origin);
 refresh()
}
function bindSetup(){
 $('settings').onclick=()=>openSetup();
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
function panelButton(id,label,mode='plain',font=mobile?27:18){
 const [x,y,w,h]=setupBoxes[id],active=mode==='active',solid=mode==='solid',off=$(id).disabled;
 rr(x,y,w,h,Math.min(15,h/3),off?'#102629':solid?vert(y,h,'#99ffdf','#50dcb2'):active?'#14483f':'#0e2b30',active||solid?foam:'#34565a',1.4);
 text(label,x+w*.5,y+h*.5,font,off?'#7a918c':solid?'#05362c':active?foam:cream,'center',650)
}
function setupEntry(){
 const [x,y,w,h]=setupBoxes.settings,custom=!standardProfile(weights),ink=custom?gold:foam;
 rr(x,y,w,h,h/2,'#123634',custom?'#e7b267':'#4b8a7d',1.4);
 text(custom?'Özel · Ses':'Şans & Ses',x+w/2,y+h/2,mobile?26:17,locked?muted:ink,'center',650)
}
function track(id,fraction){
 const [x,y,w,h]=setupBoxes[id],u=x+w*fraction,m=y+h/2;
 rr(x,m-4,w,8,4,'#345657');if(fraction>0)rr(x,m-4,w*fraction,8,4,foam);
 halo(u,m,26,'#3dffc956');circ(u,m,mobile?14:10,cream,foam,2)
}
function paintSetup(t){
 drawTo(view,scale);
 const wide=!mobile,w=wide?1600:860,h=wide?900:1360;
 c.drawImage(imgs[1],0,0,w,h);rr(0,0,w,h,0,'#0212158a');
 const side=wide?166:9,top=wide?48:8;
 rr(side,top,w-2*side,h-2*top,31,vert(top,h,'#103437','#061b21','#07191c'),horiz(side,w-2*side,'#896035','#ebc984','#4c4430','#cd9d5c'),2.2);
 if(wide){brand(226,110,.98);text('PLINKO',1360,110,15,gold,'right',700,'Arial',3.5)}
 panelButton('tabOdds','Şans ayarları',setup.tab==='odds'?'active':'plain');
 panelButton('tabSound','Ses eşleme',setup.tab==='sound'?'active':'plain');
 seg([[side+40,wide?160:125],[w-side-40,wide?160:125]],'#54858165',1.2);
 if(setup.tab==='odds')paintOdds();
 else paintAudio(t);
 panelButton('cancelSetup','Vazgeç');
 panelButton('saveSetup','Uygula','solid',mobile?29:21);
 if(wide)text('Değişiklikler bu sayfa açık kaldığı sürece geçerli.',234,761,16,muted)
}
function paintOdds(){
 const a=setup.draft,idx=setup.slot,peak=Math.max(...a),stats=oddsStats(a,state.bet),wide=!mobile;
 if(wide){
   text('Yuva olasılıkları',229,202,30,cream,'left',700);
   text('Bir yuva seç. Sabitlediğin oranlar korunur, kalan pay diğer yuvalara dağıtılır.',230,240,17,muted)
 }else text('Bir yuva seç ve yüzdesini değiştir.',430,164,27,cream,'center');
 panelButton('classicOdds','Standart',standardProfile(a)?'active':'plain');
 panelButton('equalOdds','Eşit dağıt',a.every(x=>x===a[0])?'active':'plain');
 for(let i=0;i<13;i++){
   const [x,y,w,h]=setupBoxes['chance'+i],sel=i===idx,col=keycols[Math.min(i,12-i)],mid=x+w/2;
   const v=a[i]/peak,p=pct(100*a[i]/stats.total);
   rr(x,y,w,h,wide?12:8,sel?'#173f3c':'#041c22',sel?foam:'#1c3c42',sel?2:1);
   if(setup.pins.has(i))circ(wide?x+w-13:x+11,wide?y+20:y+21,wide?4:5,gold);
   if(wide){
     text(String(i+1).padStart(2,'0'),mid,y+20,13,sel?foam:muted,'center',600);
     const len=v*88;
     if(len>0)rr(mid-18,y+134-Math.max(2,len),36,Math.max(2,len),3,vert(y+134-len,len||1,col,col+'44'));
     text(p,mid,y+153,15,sel?cream:'#cde3dc','center',650);
     rr(x+7,y+171,w-14,33,7,col);text(capText(i),mid,y+187,17,'#082126','center',800)
   }else{
     text(String(i+1),x+34,y+21,20,muted,'center');rr(x+70,y+5,111,32,6,col);
     text(capText(i),x+125,y+21,21,'#082126','center',700);
     if(v>0)rr(x+202,y+14,Math.max(3,v*390),14,5,horiz(x+202,v*390,col+'56',col));
     text(p,x+w-16,y+21,22,cream,'right',650)
   }
 }
 const q=basis(a,idx);
 if(wide){
   rr(225,504,1149,110,17,'#0c292f','#315054');
   text((idx+1)+'. yuva   '+capText(idx),250,551,22,cream,'left',700);
   text('Olasılık (%)',250,579,16,muted)
 }else text((idx+1)+'. yuva   (%)',49,923,23,cream);
 panelButton('pctDown','−','plain',mobile?32:25);panelButton('pctUp','+','plain',mobile?32:24);
 const [x,y,w,h]=setupBoxes.oddsPct;
 rr(x,y,w,h,10,'#03171b',setup.error?'#f19277':'#7aa79a',1.4);
 text(pct(q/100),x+w/2,y+h/2,mobile?26:20,cream,'center',700);
 const pinned=setup.pins.has(idx),available=availableShare(a,setup.pins);
 panelButton('pinOdds',pinned?'Serbest bırak':'Sabitle',pinned?'active':'plain',mobile?22:17);
 track('oddsRange',clamp(q/(pinned?10000:Math.max(1,available))));
 const gap=wide?394:261;
 const rows=[['Top başına',money(state.bet)],['Net kazanç şansı',pct(stats.profit)],['Beklenen brüt',pct(stats.gross)]];
 rows.forEach(([tag,val],i)=>{
   const cx=(wide?405:169)+gap*i;
   text(tag,cx,wide?652:1067,wide?16:21,muted,'center');
   text(val,cx,wide?685:1111,wide?26:31,i===2?foam:cream,'center',700)
 });
 const note=setup.error||(setup.pins.size===12||available===0?'Değiştirmek için sabit bir yuvayı serbest bırak.':setup.pins.size?setup.pins.size+' yuva sabit. Dağıtılabilir pay '+pct(available/100)+'.':'Oranlar tek top içindir. Gösterilen yüzdeler yuvarlanır.');
 text(note,wide?800:430,wide?818:1177,wide?15:22,setup.error?'#ffa58d':muted,'center')
}
function paintAudio(t){
 const wide=!mobile,cx=wide?496:430,cy=wide?365:358;
 text('Ses ve temas',wide?231:430,wide?211:185,wide?32:38,cream,wide?'left':'center',700);
 let phase=-1,pulse=0;
 if(setup.test){
   const age=setup.test.read(t);
   phase=Math.floor((age-.4)/.72);
   if(phase>=0&&phase<4)pulse=1-clamp((age-.4-phase*.72)/.22);
   if(age<3.07)refresh();else{setup.test=null;phase=-1}
 }
 const r=wide?64:78;
 halo(cx,cy,r*2.3,phase<0?'#45e3c328':'#53efc64c');
 circ(cx,cy,r+16+24*(1-pulse),null,pulse>.04?foam:'#366055',1.7);
 circ(cx,cy,r,vert(cy-r,r*2,'#1a5350','#0f2c30'),gold,2);
 marble(cx,cy,26+14*pulse);
 for(let i=0;i<4;i++)circ(cx+(i-1.5)*30,cy+127,6,phase===i?gold:'#3b6964');
 panelButton('tryBeat',!state.vol?'Sesi aç ve dene':setup.test?'Baştan dene':'4 vuruşu dene','active');
 const trim=setup.trim,u=wide?1098:430;
 text((trim>0?'+':'')+trim+' ms',u,wide?302:648,wide?56:43,foam,'center',700);
 track('syncRange',(trim+150)/450);
 panelButton('faster','Ses geç geliyor');panelButton('slower','Ses erken geliyor');panelButton('autoSync','Otomatiğe dön');
 const lines=[setup.notice||(!state.vol?'Ses kapalı. M ile sesi aç.':'Işık ve tık sesi aynı anda gelmeli.'),'Fark duyarsan uygun düğmeyle 10 ms düzeltip tekrar dene.','Ayar, otomatik eşlemeye eklenir.'];
 lines.forEach((s,i)=>text(s,wide?800:430,(wide?620:1064)+i*(wide?29:48),wide?18:24,i?muted:cream,'center',i?500:650))
}

const fs=require('fs'),path=require('path');
process.chdir(path.resolve(__dirname,'..'));
const art='src/CandyLoader/Studio/Art/',sounds='src/CandyLoader/Studio/Sounds/';
const bytes=f=>fs.readFileSync(f).toString('base64');
const imgs=['data:image/jpeg;base64,'+bytes(art+'Table.jpg'),'data:image/png;base64,'+bytes(art+'Lounge.png')];
for(const name of ['Seven','Crown','Final'])imgs.push('data:image/png;base64,'+bytes(art+'Hoon'+name+'.png'));
const deck={trailer:bytes('.local/cinema/Trailer.wav')};
deck.orbit=bytes('src/CandyLoader/Studio/Music/Orbit.wav');
for(let s of fs.readdirSync(sounds).filter(s=>s.endsWith('.wav')))deck[s.slice(0,-4)]=bytes(sounds+s);
const buttons={less:'Decrease stake (←)',more:'Increase stake (→)',drop:'Drop ball (Space)',vol:'Sound (M)',out:'Close (Esc)',replay:'Replay last round in slow motion (R)',play:'Watch film (V)',full:'Fullscreen (F)',resume:'Resume',restart:'Reset preview',back:'Close  ×'};
buttons.motion='Visual effects';
buttons.music='Music (B)';
buttons.pinOdds='Lock selected slot probability';
Object.assign(buttons,{settings:'Odds and sound settings (A)',tabOdds:'Odds',tabSound:'Audio sync (S)',classicOdds:'Standard distribution',equalOdds:'Equal odds',pctDown:'Decrease by one percentage point',pctUp:'Increase by one percentage point',faster:'Sound is late. Advance by 10 ms',slower:'Sound is early. Delay by 10 ms',autoSync:'Reset sync',tryBeat:'Test four beats',cancelSetup:'Cancel',saveSetup:'Apply'});
for(let i=0;i<13;i++)buttons['chance'+i]=(i+1)+'. slot';
for(const n of [1,2,3,5,10])buttons['balls'+n]=n+' balls ('+(n===10?'0':n)+')';
buttons.soundSettings='Audio sync (S)';
buttons.out='Game menu (Esc)';
buttons.play='777 · 20× showcase (J), virtual balance unchanged';
const html=`<!doctype html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'">
<title>Orbit Arena · JACKPOT 777 — HOON</title>
<style>
*{box-sizing:border-box}
html,body,main{position:fixed;inset:0;margin:0;overflow:hidden;overscroll-behavior:none;background:#08091b;color:#f0edff;font:16px "Segoe UI",Arial,sans-serif}
main{isolation:isolate;user-select:none;touch-action:manipulation}
canvas{display:block;position:absolute;inset:0;width:100%;height:100%;pointer-events:none}
[hidden]{display:none!important}
button,input{position:absolute;margin:0;outline:none;border:0;padding:0;background:transparent;color:transparent;cursor:pointer;-webkit-tap-highlight-color:transparent;touch-action:manipulation;appearance:none}
button:disabled,input:disabled{cursor:default}
input[type=range]{opacity:0;touch-action:none}
input[type=range]::-webkit-slider-thumb{appearance:none;width:var(--thumb);height:var(--thumb)}
input[type=range]::-moz-range-thumb{width:var(--thumb);height:var(--thumb);border:0}
#oddsPct{padding:0 2px;text-align:center;font-weight:bold;cursor:text;opacity:0}
#oddsPct:focus{background:#161333;color:#fff6ea;opacity:1;outline:2px solid #aa9cff;user-select:text}
#state{position:absolute;overflow:hidden;clip-path:inset(50%);width:1px;height:1px}
</style></head>
<body><main id="hud" aria-label="Candy Arcade · Plinko · offline preview"><canvas aria-label="Twelve-row Plinko board" id="view"></canvas>
${Object.entries(buttons).map(([i,t])=>'<button type="button" hidden id="'+i+'" title="'+t+'" aria-label="'+t+'">'+(i=='back'?t:'')+'</button>').join('')}
<input id="oddsPct" hidden type="text" maxlength="6" inputmode="decimal" autocomplete="off" aria-label="Selected slot probability, percent">
<input id="oddsRange" hidden type="range" min="0" max="10000" step="1" aria-label="Selected slot percentage">
<input id="syncRange" hidden type="range" min="-150" max="300" step="5" aria-label="Audio correction, milliseconds">
<span id="state" role="status" aria-live="polite">Virtual balance $1,250. Select ball count with 1, 2, 3, 5 or 0. Left and right arrows change stake per ball. Space to drop. J showcase, M sound, B music, R replay, V film, F fullscreen, A odds, S audio sync.</span></main>
<script>(()=>{'use strict';const ART=${JSON.stringify(imgs)},FOLEY=${JSON.stringify(deck)};
${['StudioArt','StudioMotion','StudioMovie','StudioPulse','StudioOdds','StudioSync','StudioMulti','OrbitSky','OrbitField','OrbitAudience','HoonPyro','Hoon','OrbitMusic','OrbitSetup','OrbitStage','OrbitCabinet','OrbitPlayer'].map(p=>fs.readFileSync('tools/'+p+'.js','utf8')).join('\n')}
})();</script></body></html>`;
fs.writeFileSync('Studio/CandyLoader-Hoon-777-EN.html',html);
console.log('Standalone bytes',Buffer.byteLength(html));

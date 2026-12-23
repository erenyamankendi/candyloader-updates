const fs=require('fs'),path=require('path');
process.chdir(path.resolve(__dirname,'..'));
const art='src/CandyLoader/Studio/Art/',sounds='src/CandyLoader/Studio/Sounds/';
const bytes=f=>fs.readFileSync(f).toString('base64');
const imgs=['data:image/jpeg;base64,'+bytes(art+'Table.jpg'),'data:image/png;base64,'+bytes(art+'Lounge.png')];
const deck={trailer:bytes('.local/cinema/Trailer.wav')};
for(let s of fs.readdirSync(sounds).filter(s=>s.endsWith('.wav')))deck[s.slice(0,-4)]=bytes(sounds+s);
const buttons={less:'Bahsi azalt (←)',more:'Bahsi artır (→)',drop:'Topu bırak (Boşluk)',vol:'Ses (M)',out:'Kapat (Esc)',replay:'Son turu yavaş çekimde izle (R)',play:'Filmi izle (V)',full:'Tam ekran (F)',resume:'Devam et',restart:'Önizlemeyi sıfırla',back:'Kapat  ×'};
buttons.motion='Canlı efektler';
buttons.pinOdds='Seçili yuvanın yüzdesini sabitle';
Object.assign(buttons,{settings:'Şans ve ses ayarları (A)',tabOdds:'Şans ayarları',tabSound:'Ses eşleme (S)',classicOdds:'Standart dağılım',equalOdds:'Eşit dağıt',pctDown:'Bir yüzde puan azalt',pctUp:'Bir yüzde puan artır',faster:'Ses geç geliyor. Sesi 10 ms öne al',slower:'Ses erken geliyor. Sesi 10 ms geciktir',autoSync:'Otomatiğe dön',tryBeat:'Dört vuruşu dene',cancelSetup:'Vazgeç',saveSetup:'Uygula'});
for(let i=0;i<13;i++)buttons['chance'+i]=(i+1)+'. yuva';
for(const n of [1,2,3,5,10])buttons['balls'+n]=n+' top seç ('+(n===10?'0':n)+')';
const html=`<!doctype html>
<html lang="tr">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'">
<title>Plinko · Candy Arcade — Şans ve ses ayarları</title>
<style>
*{box-sizing:border-box}html,body{margin:0;width:100%;height:100%;overflow:hidden;background:#031012;color:#f9efce;font:16px 'Segoe UI',sans-serif}body{display:grid;place-items:center}main{position:relative;user-select:none}canvas{display:block;width:100%;height:100%}
button{position:absolute;border:0;background:transparent;cursor:pointer;padding:0;border-radius:12px;touch-action:manipulation;-webkit-tap-highlight-color:transparent;transition:background .12s,box-shadow .12s}
#vol,#out,#play,#back{border-radius:99px}button:hover:not(:disabled),button:focus-visible{box-shadow:inset 0 0 0 1.5px #ffebad7d,0 0 18px #79ffd735;background:#ffe9b213}button:focus-visible{outline:2px solid #fee6ac;outline-offset:2px}
button:active:not(:disabled){background:#02272752}button:disabled{cursor:default}#back{background:#07272ae0;font:bold clamp(14px,1.1vw,28px) 'Segoe UI';color:#fbebd4;border:1px solid #ba9c63;transition:opacity .25s}
#back.fade{opacity:0}main:hover #back.fade,#back.fade:focus-visible{opacity:.8}#state{position:absolute;overflow:hidden;clip-path:inset(50%);width:1px;height:1px} @media (pointer:coarse){#back.fade{opacity:.85}}@media (prefers-reduced-motion:reduce){button{transition:none}}
input{position:absolute;margin:0;opacity:0;padding:0;cursor:pointer;touch-action:pan-y}
input:focus-visible{opacity:1;accent-color:#72efce;outline:2px solid #ffd88b;outline-offset:2px}
input[type=range]:focus-visible{appearance:none;background:transparent;border-radius:8px}
input[type=range]::-webkit-slider-thumb{appearance:none;width:1px;height:1px}
input[type=range]::-moz-range-thumb,input[type=range]::-moz-range-track{opacity:0}
#oddsPct{border:1px solid #88ffe0;border-radius:8px;background:#03171b;text-align:center;font-weight:bold;color:#fff4d5;cursor:text}
#oddsPct:focus{opacity:1}
</style></head>
<body><main id="hud" aria-label="Candy Arcade · Plinko · çevrimdışı önizleme"><canvas aria-label="On iki sıralı Plinko tahtası" id="view"></canvas>
${Object.entries(buttons).map(([i,t])=>'<button type="button" hidden id="'+i+'" title="'+t+'" aria-label="'+t+'">'+(i=='back'?t:'')+'</button>').join('')}
<input id="oddsPct" hidden type="text" maxlength="6" inputmode="decimal" autocomplete="off" aria-label="Seçili yuva olasılığı, yüzde">
<input id="oddsRange" hidden type="range" min="0" max="10000" step="1" aria-label="Seçilen yuvanın yüzdesi">
<input id="syncRange" hidden type="range" min="-150" max="300" step="5" aria-label="Ses düzeltmesi, milisaniye">
<span id="state" role="status" aria-live="polite">Sanal bakiye 1.250. 1, 2, 3, 5 veya 0 ile top sayısını seç. Sol ve sağ okla top başına tutarı değiştir. Boşluk tuşuyla bırak. M ses, R son turu izle, V film, F tam ekran, A şans ayarları, S ses eşleme.</span></main>
<script>(()=>{'use strict';const ART=${JSON.stringify(imgs)},FOLEY=${JSON.stringify(deck)};
${['StudioArt','StudioMotion','StudioMovie','StudioPulse','StudioOdds','StudioSync','StudioMulti','StudioSetup','StudioPlayer'].map(p=>fs.readFileSync('tools/'+p+'.js','utf8')).join('\n')}
})();</script></body></html>`;
fs.writeFileSync('Studio/CandyLoader-Mixer.html',html);
console.log('Standalone bytes',Buffer.byteLength(html));

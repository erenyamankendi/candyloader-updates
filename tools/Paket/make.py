import zipfile,os
src='pkg-upd/'; bat='tekupd/CandyLoader Kur.bat'; out='tekupd/CandyLoader-Kur-Tam.zip'
ps=open(src+'dosyalar/kurulum-betigi.ps1','rb').read()
def rep(a,b):
    global ps
    a,b=a.encode(),b.encode(); assert ps.count(a)==1,a; ps=ps.replace(a,b)
rep("$logFile = Join-Path (Split-Path -Parent $here) 'kurulum-gunlugu.txt'","$logFile = Join-Path $env:TEMP 'CandyLoader-kurulum-gunlugu.txt'")
rep("Zip dosyasını yeniden indirip tamamını bir klasöre çıkar.","Zip dosyasını yeniden indirip tekrar dene.")
ps=ps.replace("Zip dosyasını yeniden indir, yeniden çıkar ve tekrar dene.".encode(),"Zip dosyasını yeniden indirip tekrar dene.".encode())
boot=("$ErrorActionPreference='Stop'; $c=2; $t=Join-Path $env:TEMP ('CandyLoader-'+[guid]::NewGuid().ToString('N')); "
"if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') { Write-Host '  KURULUM OLMADI: Akilli Uygulama Denetimi kurulumu kisitliyor.' -ForegroundColor Red; exit 2 }; "
"try { Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::ExtractToDirectory($env:CANDY_SELF,$t); "
"& (Join-Path $t 'kurulum-betigi.ps1'); $c=$LASTEXITCODE } "
"catch { Write-Host ('  KURULUM OLMADI: Dosya eksik ya da bozuk inmis, yeniden indir. ('+$_.Exception.Message+')') -ForegroundColor Red } "
"finally { if (Test-Path -LiteralPath $t) { Remove-Item -LiteralPath $t -Recurse -Force -ErrorAction SilentlyContinue } }; exit $c")
assert '"' not in boot and '%' not in boot
head=['@echo off','setlocal DisableDelayedExpansion','title CandyLoader Kurulum','set "CANDY_SELF=%~f0"','echo.','echo  Hazirlaniyor, bekle...',
'powershell -NoProfile -ExecutionPolicy Bypass -Command "'+boot+'"','set "CANDY_CODE=%errorlevel%"','echo.',
'if not "%CANDY_CODE%"=="0" echo  Bu pencerenin fotografini dosyayi gonderen kisiye at.',
"echo  Bu pencereyi kapatabilirsin: sag ustteki X'e bas.",'pause >nul','exit /b %CANDY_CODE%','']
open(bat,'wb').write('\r\n'.join(head).encode('ascii'))
with zipfile.ZipFile(bat,'a',zipfile.ZIP_STORED) as z:
    z.writestr('kurulum-betigi.ps1',ps)
    z.write(src+'OKU.txt','OKU.txt')
    for n in ('CandyLoader.dll','CandyUpdater.dll','MelonLoader.x64.zip','dotnet-runtime-6.0.36-win-x64.zip'): z.write(src+'dosyalar/'+n,n)
with zipfile.ZipFile(out,'w',zipfile.ZIP_DEFLATED) as z: z.write(bat,'CandyLoader Kur.bat')
print(zipfile.ZipFile(out).testzip(),zipfile.ZipFile(out).namelist(),os.path.getsize(out))

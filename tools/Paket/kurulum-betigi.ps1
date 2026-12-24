if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') {
    Write-Host ''
    Write-Host '  KURULUM OLMADI' -ForegroundColor Red
    Write-Host '  Bu bilgisayarda bir Windows güvenlik ayarı (Akıllı Uygulama Denetimi) kurulumu kısıtlıyor.' -ForegroundColor Red
    Write-Host '  Bu pencerenin fotoğrafını sana zip''i gönderen kişiye at.'
    exit 2
}
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$AppId = '3164500'
$LoaderVersion = '0.7.3'
$LoaderZip = 'MelonLoader.x64.zip'
$LoaderSha = '5B2B2F3D1CD42B59EC886C5BDC2663EDAE87A0097A4F4A8F58C0965A99DDA416'
$LoaderUrl = "https://github.com/LavaGang/MelonLoader/releases/download/v$LoaderVersion/MelonLoader.x64.zip"
$DotnetZip = 'dotnet-runtime-6.0.36-win-x64.zip'
$DotnetSha = 'C077CCC342C5571CEB7A3C06D1DFBC99B989ED5A6E0F3A0B0B450531C1259615'
$DotnetUrl = 'https://builds.dotnet.microsoft.com/dotnet/Runtime/6.0.36/dotnet-runtime-6.0.36-win-x64.zip'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$logFile = Join-Path (Split-Path -Parent $here) 'kurulum-gunlugu.txt'
$transcript = $false
try { Start-Transcript -LiteralPath $logFile -Force | Out-Null; $transcript = $true } catch { }

function Step($text) { Write-Host ''; Write-Host $text -ForegroundColor Cyan }
function Remove-IfThere($path) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }

# Paketteki dosyayı verir; pakette yoksa resmi adresinden indirir. Bozuk dosyayla kurulum yapılmaz.
function Get-Package($name, $sha, $url, $label, $megabytes) {
    $local = Join-Path $here $name
    if (-not (Test-Path -LiteralPath $local)) {
        $local = Join-Path $env:TEMP $name
        Write-Host "  $label pakette yok, internetten indiriliyor (yaklaşık $megabytes MB)..."
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        try { Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $local }
        catch { throw "$label indirilemedi. İnternet bağlantını kontrol edip yeniden dene." }
    }
    if ((Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash -ne $sha) {
        throw "$name dosyası bozuk inmiş. Zip dosyasını yeniden indir, yeniden çıkar ve tekrar dene."
    }
    return $local
}

# Önce geçici bir klasöre tamamını çıkarır; yarıda kalan bir çıkarma asla "kurulu" sayılmaz.
function Expand-Fresh($zip, $target) {
    Remove-IfThere $target
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $target)
}

$exitCode = 0
try {
    Write-Host ''
    Write-Host '  CandyLoader kurulumu - Schedule I (Steam)' -ForegroundColor White
    Write-Host '  Yeşil KURULUM TAMAM yazısı çıkana kadar bekle, pencereyi kapatma. Bir iki dakika sürebilir.'

    $dll = Join-Path $here 'CandyLoader.dll'
    if (-not (Test-Path -LiteralPath $dll)) { throw 'Paket eksik: CandyLoader.dll yok. Zip dosyasını yeniden indirip tamamını bir klasöre çıkar.' }

    $updater = Join-Path $here 'CandyUpdater.dll'
    if (-not (Test-Path -LiteralPath $updater)) { throw 'Paket eksik: CandyUpdater.dll yok. Zip dosyasını yeniden indir, yeniden çıkar ve tekrar dene.' }

    Step '[1/5] Oyun aranıyor...'
    $game = $env:CANDY_GAME
    $branch = ''
    if (-not $game) {
        $steam = $null
        foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
            $p = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
            if ($p) {
                $candidate = if ($p.SteamPath) { $p.SteamPath } else { $p.InstallPath }
                if ($candidate -and (Test-Path -LiteralPath $candidate)) { $steam = $candidate; break }
            }
        }
        if (-not $steam) { throw 'Steam bu bilgisayarda bulunamadı. Önce Steam''i ve Schedule I oyununu kur.' }

        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw -Encoding UTF8), '"path"\s+"([^"]+)"')) { $libs += $m.Groups[1].Value.Replace('\\', '\') }
        }
        foreach ($lib in ($libs | Select-Object -Unique)) {
            # Takılı olmayan bir diskteki kütüphaneyi atla.
            if (-not (Test-Path -LiteralPath $lib)) { continue }
            $manifest = Join-Path $lib "steamapps\appmanifest_$AppId.acf"
            if (-not (Test-Path -LiteralPath $manifest)) { continue }
            $text = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8
            $dir = [regex]::Match($text, '"installdir"\s+"([^"]+)"').Groups[1].Value
            if (-not $dir) { continue }
            $candidate = Join-Path $lib "steamapps\common\$dir"
            if (Test-Path -LiteralPath (Join-Path $candidate 'Schedule I.exe')) {
                $game = $candidate
                $branch = [regex]::Match($text, '"BetaKey"\s+"([^"]*)"').Groups[1].Value
                break
            }
        }
        if (-not $game) { throw 'Schedule I bu bilgisayarda kurulu değil. Steam''den oyunu kur, bir kez açıp kapat, sonra Kur dosyasını yeniden çalıştır.' }
    }
    $game = (Resolve-Path -LiteralPath $game).ProviderPath.TrimEnd('\')
    Write-Host "  Oyun bulundu: $game"

    $open = Get-Process 'Schedule I' -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path.StartsWith($game, [StringComparison]::OrdinalIgnoreCase) }
    if ($open) { throw 'Oyun şu an açık. Oyunu kapat, sonra Kur dosyasını yeniden çalıştır.' }

    if (-not (Test-Path -LiteralPath (Join-Path $game 'GameAssembly.dll'))) {
        throw "Oyun bu modun çalışmadığı 'alternate' sürümünde. Steam'de Schedule I'e sağ tıkla > Özellikler > Oyun Sürümleri ve Betalar > 'Yok' (Default Public Version) seç. İndirme bitince Kur dosyasını yeniden çalıştır."
    }
    if ($branch -and $branch -ne 'public') {
        Write-Host "  ! Oyunun '$branch' sürümündesin. Arkadaşların normal sürümdeyse birlikte oynayamazsınız:" -ForegroundColor Yellow
        Write-Host "    Steam'de Schedule I'e sağ tıkla > Özellikler > Oyun Sürümleri ve Betalar > 'Yok' seç." -ForegroundColor Yellow
    }
    if ((Test-Path -LiteralPath (Join-Path $game 'BepInEx')) -or (Test-Path -LiteralPath (Join-Path $game 'doorstop_config.ini'))) {
        throw 'Bu oyunda başka bir mod yükleyici (BepInEx) kurulu. İkisi birlikte çalışmaz; bu pencerenin fotoğrafını sana zip''i gönderen kişiye at.'
    }
    $drive = Get-PSDrive -Name ([IO.Path]::GetPathRoot($game).Substring(0, 1)) -ErrorAction SilentlyContinue
    if ($drive -and $drive.Free -lt 400MB) { throw 'Oyunun olduğu diskte yer kalmamış. En az 400 MB boş yer aç, sonra yeniden dene.' }

    Step '[2/5] Mod yükleyici (MelonLoader) kuruluyor...'
    $mlDir = Join-Path $game 'MelonLoader'
    $mlDll = Join-Path $mlDir 'net6\MelonLoader.dll'
    # MelonLoader'ın oyunla birlikte yüklenen küçük dosyası winhttp.dll adıyla kurulur: güncel Windows 11'de
    # version.dll adı bazen hiç yüklenmiyor (MelonLoader sorun #1181). 0.7.3 bu adı da destekliyor.
    $proxy = Join-Path $game 'winhttp.dll'
    $installed = if (Test-Path -LiteralPath $mlDll) { (Get-Item -LiteralPath $mlDll).VersionInfo.FileVersion } else { '' }
    $proxyInfo = if (Test-Path -LiteralPath $proxy) { (Get-Item -LiteralPath $proxy).VersionInfo } else { $null }
    $proxyOk = $proxyInfo -and $proxyInfo.ProductName -eq 'MelonLoader.Bootstrap' -and $proxyInfo.FileVersion -and $proxyInfo.FileVersion.StartsWith($LoaderVersion)
    if ($installed -and $installed.StartsWith($LoaderVersion) -and $proxyOk -and -not (Test-Path -LiteralPath (Join-Path $game 'version.dll'))) {
        Write-Host "  MelonLoader $LoaderVersion zaten kurulu."
    } else {
        $zip = Get-Package $LoaderZip $LoaderSha $LoaderUrl 'MelonLoader' 20
        $tmp = Join-Path $game 'MelonLoader.yeni'
        Expand-Fresh $zip $tmp
        # Bu adlardaki dosyaları oyun kendisi getirmez; MelonLoader klasörü varsa bunlar eski kurulumdan kalmadır.
        foreach ($name in 'version.dll', 'winhttp.dll') {
            $old = Join-Path $game $name
            if (-not (Test-Path -LiteralPath $old)) { continue }
            $product = (Get-Item -LiteralPath $old).VersionInfo.ProductName
            if ($product -eq 'MelonLoader.Bootstrap' -or (-not $product -and (Test-Path -LiteralPath $mlDir))) { Remove-Item -LiteralPath $old -Force }
            else { Remove-IfThere $tmp; throw "Oyun klasöründe başka bir programa ait $name var. Bu pencerenin fotoğrafını sana zip'i gönderen kişiye at." }
        }
        if (Test-Path -LiteralPath $mlDir) {
            if ($installed) { Write-Host "  Önceki MelonLoader ($installed) kaldırılıyor..." }
            Remove-Item -LiteralPath $mlDir -Recurse -Force
        }
        Move-Item -LiteralPath (Join-Path $tmp 'MelonLoader') -Destination $mlDir
        Move-Item -LiteralPath (Join-Path $tmp 'version.dll') -Destination $proxy
        Remove-IfThere $tmp
        Write-Host "  MelonLoader $LoaderVersion kuruldu."
    }
    # Bu oyun sürümünde 0.7.3 açılışta bazen çöküyor (MelonLoader sorun #1241); bu iki ayar çözüyor.
    $rc = Join-Path $mlDir 'net6\MelonLoader.runtimeconfig.json'
    $j = Get-Content -LiteralPath $rc -Raw | ConvertFrom-Json
    foreach ($k in 'System.Runtime.TieredCompilation', 'System.Runtime.TieredPGO') {
        $j.runtimeOptions.configProperties | Add-Member -NotePropertyName $k -NotePropertyValue $false -Force
    }
    [IO.File]::WriteAllText($rc, ($j | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding $false))
    # Oyun sürümü değiştiyse eski ara dosyalar yenileriyle karışmasın; bu klasör açılışta yeniden üretilir.
    Remove-IfThere (Join-Path $mlDir 'Dependencies\Il2CppAssemblyGenerator\Cpp2IL\cpp2il_out')

    Step '[3/5] .NET 6 (Microsoft) kuruluyor...'
    # MelonLoader önce bu klasöre bakar; burada durunca bilgisayara ayrıca .NET kurmak ve yönetici izni gerekmez.
    $dotnet = Join-Path $mlDir 'Dependencies\dotnet'
    $fxr = Join-Path $dotnet 'host\fxr\6.0.36\hostfxr.dll'
    $core = Join-Path $dotnet 'shared\Microsoft.NETCore.App\6.0.36\coreclr.dll'
    $last = Join-Path $dotnet 'shared\Microsoft.NETCore.App\6.0.36\WindowsBase.dll'
    if ((Test-Path -LiteralPath $fxr) -and (Test-Path -LiteralPath $core) -and (Test-Path -LiteralPath $last)) {
        Write-Host '  .NET 6 zaten yerinde.'
    } else {
        $zip = Get-Package $DotnetZip $DotnetSha $DotnetUrl '.NET 6' 32
        $tmp = $dotnet + '.yeni'
        Expand-Fresh $zip $tmp
        Remove-IfThere $dotnet
        Move-Item -LiteralPath $tmp -Destination $dotnet
        Write-Host '  .NET 6 oyun klasörüne kuruldu.'
    }

    Step '[4/5] CandyLoader modu kuruluyor...'
    $mods = Join-Path $game 'Mods'
    New-Item -ItemType Directory -Force -Path $mods | Out-Null
    $modFile = Join-Path $mods 'CandyLoader.dll'
    Copy-Item -LiteralPath $dll -Destination $modFile -Force
    Write-Host '  CandyLoader kuruldu.'
    # Yeni sürümleri oyun açılırken indirip kuran küçük eklenti. Yalnızca imzası doğru olan dosyayı kurar.
    $plugins = Join-Path $game 'Plugins'
    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    $updaterFile = Join-Path $plugins 'CandyUpdater.dll'
    Copy-Item -LiteralPath $updater -Destination $updaterFile -Force
    Write-Host '  Candy Güncelleyici kuruldu.'

    Step '[5/5] Kontrol ediliyor...'
    # İnternetten inen dosyalardaki "engelli" işaretini kaldır; Windows yüklenmelerini engellemesin.
    Get-ChildItem -LiteralPath $proxy, $mlDir, $mods, $plugins -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue
    foreach ($need in $proxy, $mlDll, $fxr, $core, $last, $modFile, $updaterFile) {
        if (-not (Test-Path -LiteralPath $need)) { throw "Kurulum eksik kaldı: $need yok. Antivirüs programı dosyayı silmiş olabilir; bu pencerenin fotoğrafını sana zip'i gönderen kişiye at." }
    }
    # Antivirüs bir dosyayı sonradan engellerse dosya yerinde durur ama açılamaz; birkaç saniye bekleyip açmayı dene.
    Start-Sleep -Seconds 4
    foreach ($need in $proxy, $mlDll, $modFile, $updaterFile) {
        try { $stream = [IO.File]::OpenRead($need); $stream.Close() }
        catch { throw "Antivirüs programı (Windows Güvenliği ya da McAfee gibi) şu dosyayı engelledi: $need. Mod bu haliyle çalışmaz; bu pencerenin fotoğrafını sana zip'i gönderen kişiye at." }
    }
    Write-Host '  Her şey yerinde.'

    Write-Host ''
    Write-Host '  ==========================================' -ForegroundColor Green
    Write-Host '   KURULUM TAMAM' -ForegroundColor Green
    Write-Host '  ==========================================' -ForegroundColor Green
    Write-Host ''
    Write-Host '  Şimdi:'
    Write-Host '  1. İnternet açıkken oyunu Steam''den aç.'
    Write-Host '  2. Oyunla birlikte siyah bir yazı penceresi de açılır. Bu normal, her açılışta gelir.'
    Write-Host '     O pencereyi KAPATMA, kapatırsan oyun da kapanır.'
    Write-Host '     İLK açılışta oyun ekranı gelmeden önce orada birkaç dakika yazılar akar. Bekle.'
    Write-Host '  3. Ana menü gelince Shift+Tab''a bas ve arkadaşının Steam davetini kabul et.'
    Write-Host '  Oyunda F8 tuşu telefonda CandyLoader uygulamasını açar.'
} catch {
    $exitCode = 2
    $e = $_.Exception
    while ($e.InnerException) { $e = $e.InnerException }
    $message = $e.Message
    if ($e -is [UnauthorizedAccessException] -or $message -match 'denied|engellendi|reddedildi') {
        $message = 'Windows bir dosyaya yazmaya izin vermedi. Kur dosyasına SAĞ tıkla > "Yönetici olarak çalıştır" de, çıkan soruda "Evet"e bas. Yine olmazsa bir antivirüs programı engelliyor olabilir. (' + $message + ')'
    } elseif ($message -match 'being used|kullanıyor|kullanılıyor') {
        $message = 'Bir program oyunun dosyalarını kullanıyor. Oyunu kapat, bilgisayarı yeniden başlat ve Kur''u yeniden çalıştır. (' + $message + ')'
    }
    Write-Host ''
    Write-Host '  ==========================================' -ForegroundColor Red
    Write-Host '   KURULUM OLMADI' -ForegroundColor Red
    Write-Host '  ==========================================' -ForegroundColor Red
    Write-Host ''
    Write-Host ('  ' + $message) -ForegroundColor Red
    Write-Host ''
    Write-Host '  Çözemezsen bu pencerenin fotoğrafını sana zip''i gönderen kişiye at.'
}
if ($transcript) { try { Stop-Transcript | Out-Null } catch { } }
exit $exitCode

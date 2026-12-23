# CandyLoader

Schedule I için kumarhane modu: ayarlanabilir slot bahisleri, Plinko makinesi, telefondan yönetim, roller ve çevrimiçi oda yönetimi.

Bu depoda hem **kaynak kod** hem de **hazır sürümler** var. Hazır sürümler [Releases](../../releases) sayfasında. **Candy Güncelleyici** yeni sürümü oyun açılırken oradan alır; elle indirmen gerekmez.

- Her sürüm imzalıdır. Güncelleyici, imzası ya da özeti tutmayan dosyayı kurmaz.
- `CandyLoader-0.4.7.dll`: Steam'deki 0.4.7 oyun sürümü için.
- Oyunun kendi dosyalarını içermez. Resmi değildir; oyunun yapımcısı TVGS ile bağlantısı yoktur.

## Klasörler

| Klasör | İçerik |
|---|---|
| `src/CandyLoader` | Modun kendisi. `Logic` oyundan bağımsız kurallar, `Net` çevrimiçi bağlantı, `Access` roller ve oda yönetimi, `Phone` telefon uygulaması, `Studio` Plinko ekranı. |
| `src/CandyUpdater` | Oyun açılırken yeni sürümü kuran MelonLoader eklentisi. |
| `src/CandyPublish` | Sürümü imzalayan küçük araç. Gizli anahtar bu depoda yoktur. |
| `tests/CandyLoader.Tests` | Testler. Oyun gerekmez. |
| `tools` | Resim ve sesleri üreten betikler, kurulum paketi. |

## Testler

.NET 8 SDK gerekir.

```powershell
dotnet test tests/CandyLoader.Tests
```

## Derleme

Oyun ve MelonLoader 0.7.3 kurulu olmalı, oyun da MelonLoader ile en az bir kez açılmış olmalı.

```powershell
dotnet build src/CandyLoader -c Release "-p:GameDir=C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
```

```powershell
dotnet build src/CandyUpdater -c Release "-p:GameDir=C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
```

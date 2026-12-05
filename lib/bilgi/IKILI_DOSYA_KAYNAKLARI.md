# İkili Dosya Kaynakları ve Doğrulama

Bu paket üçüncü taraf GoodbyeDPI ve WinDivert ikili dosyalarını içerir. Bu
belge, pakette bulunan dosyaların sürüm bilgisini ve SHA-256 özetlerini kayıt
altına alır.

## GoodbyeDPI

- Proje: `ValdikSS/GoodbyeDPI`
- Yerel ikilideki sürüm işareti: `GoodbyeDPI v0.2.3rc3`
- Resmî sürüm: <https://github.com/ValdikSS/GoodbyeDPI/releases/tag/0.2.3rc3>
- Kaynak kodu: <https://github.com/ValdikSS/GoodbyeDPI/tree/0.2.3rc3>
- Lisans: Apache License 2.0
- Lisans metni: <https://github.com/ValdikSS/GoodbyeDPI/blob/0.2.3rc3/LICENSE>

| Dosya | Boyut | SHA-256 |
|---|---:|---|
| `x86/goodbyedpi.exe` | 100864 | `66E202C9FCE9E769E2BC791B7FD6F56F21EAB59F607F4ED0724E0C68C430DD1F` |
| `x86_64/goodbyedpi.exe` | 101888 | `8D412B094BB9C137FF25BA9A794D1122ECC84BB776DEBFF6C249723A13CC31CD` |

GoodbyeDPI yürütülebilirleri Authenticode ile imzalı değildir. Sürüm,
ikili içindeki sürüm metniyle doğrulanmıştır. Yukarıdaki hashler bu paket
kopyasından yerel olarak hesaplanmıştır; upstream sürüm sayfası dosya bazında
hash yayımlamadığı için resmî arşivle byte-byte eşleşme iddiası taşımaz.

## WinDivert

- Proje: `basil00/WinDivert`
- Yerel sürücü dosyası sürümü: `2.2`
- DLL sürümü/hash eşleşmesi: WinDivert 2.2.0 ailesi
- Resmî sürümler: <https://github.com/basil00/WinDivert/releases>
- 2.2.0 etiketi: <https://github.com/basil00/WinDivert/releases/tag/v2.2.0>
- Kaynak kodu: <https://github.com/basil00/WinDivert/tree/v2.2.0>
- Lisans: LGPL v3 veya GPL v2 seçenekli çift lisans
- Lisans metni: <https://github.com/basil00/WinDivert/blob/v2.2.0/LICENSE>

| Dosya | Boyut | SHA-256 | Authenticode |
|---|---:|---|---|
| `x86/WinDivert.dll` | 43008 | `625FFDD95BFABFF32D0E8A95BEABCD303C01C8BBA73B90402D4E84D6E15DD8E5` | İmzasız |
| `x86/WinDivert32.sys` | 77784 | `29CA5CEB59C9C6993A349E82B1FD46078E6F8A302764153AB84FA22E382FCDCA` | Geçerli |
| `x86/WinDivert64.sys` | 92120 | `E69B5BA3F0CD6CFB2983E442636E7F0B342B61B15264B0328317D4559C82CF50` | Geçerli |
| `x86_64/WinDivert.dll` | 47104 | `6110BFA44667405179C3E15E12AF1B62037E447ED59B054B19042032995E6C7E` | İmzasız |
| `x86_64/WinDivert64.sys` | 92120 | `E69B5BA3F0CD6CFB2983E442636E7F0B342B61B15264B0328317D4559C82CF50` | Geçerli |

Sürücülerin geçerli imzası `Cloudveil Technology Inc.` adına düzenlenmiştir.

## Yerel doğrulama

PowerShell'de paket ana klasöründeyken:

```powershell
Get-ChildItem .\lib\x86, .\lib\x86_64 -File |
    Get-FileHash -Algorithm SHA256

Get-ChildItem .\lib\x86, .\lib\x86_64 -File |
    Get-AuthenticodeSignature |
    Select-Object Path, Status, SignerCertificate
```

Hashlerden biri bu belgeyle eşleşmiyorsa dosyayı çalıştırmayın ve paketi güvenilir
kaynaktan yeniden oluşturun.

## Dağıtım notu

Arkadaşlara veya üçüncü kişilere dağıtırken bu belgeyi paket içinde tutun.
GoodbyeDPI ve WinDivert lisans koşulları ayrıca geçerlidir; resmî LICENSE
metinlerini de dağıtım arşivine eklemek önerilir. `discord_log.txt` yerel dosya
yolları içerebilir ve `discord_strategy.json` yalnızca kalibrasyon yapılan
bilgisayar için geçerlidir; temiz dağıtım hazırlanırken ikisi sıfırlanmalıdır.

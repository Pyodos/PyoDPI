# Discord Smart Bypass — Nasıl Çalışıyor

Bu paket Windows üzerindeki Discord erişim sorunlarını üç katmanda ele alır.
VPN değildir ve ağ bağdaştırıcısının DNS sunucusunu değiştirmez.

## 1. DPI katmanı

`goodbyedpi.exe`, WinDivert sürücüsünü kullanarak yalnızca
`discord_domains.txt` içindeki alan adlarına ait trafiğe seçilen DPI aşma
stratejisini uygular. Paket 12 hazır strateji içerir.

Başlangıç ve kapanış temizliği dosya yoluna göre sınırlandırılmıştır:

- Yalnızca bu paketteki `goodbyedpi.exe` yolundan çalışan işlem kapatılır.
- Başka klasörden çalışan GoodbyeDPI işlemleri korunur.
- Başka GoodbyeDPI çalışıyorsa ikinci bir ağ filtresi başlatılmaz; kullanıcıdan
  diğer oturumu kapatması istenir.
- WinDivert sürücü yolu bu pakete aitse GoodbyeDPI kapatıldıktan sonra servis
  `sc stop` ile zorla durdurulur ve servis kaydı silinir.
- Başka bir dosya yoluna ait WinDivert servisi kesinlikle durdurulmaz veya
  silinmez.

## 2. Güvenli hosts yönetimi

Discord alan adlarının IPv4 adresleri Cloudflare DNS-over-HTTPS üzerinden
alınır. Her cevap gerçek bir IPv4 adresi olarak doğrulanır. Bütün zorunlu
alan adları başarıyla çözülmeden `hosts` dosyası değiştirilmez.

Başarılı çözümden sonra kayıtlar şu işaretli blok içinde atomik olarak yazılır:

```text
# BEGIN Discord Smart Bypass (managed)
# Updated: ...
...
# END Discord Smart Bypass (managed)
```

Güncelleme ve kaldırma yalnızca bu bloğu hedefler. Kullanıcının yorumları ve
diğer host kayıtları korunur. Eski sürümden geçişte eski sürümün bilinen
başlığı veya güçlü parmak izi (en az beş bilinen alan adı ile birlikte
`discord.com` ve `updates.discord.com`) bulunursa yalnızca kesin uygulama alan
adları temizlenir. Tekil kullanıcı Discord kayıtları eski sürüm sayılmaz.

`updates.discord.com`, `discord.com` için doğrulanmış Cloudflare edge IPv4
adresine yönlendirilir. Yeni çözümleme başarısız olursa çalışan eski blok
silinmez.

## 3. Kalibrasyon ve sağlık kontrolü

Hızlı kalibrasyon iki aşamalıdır. Önce 12 stratejinin her biri şu üç hedefte
birer kez taranır:

- Discord API: `https://discord.com/api/v10/gateway`
- Discord updater: `https://updates.discord.com/`
- Discord CDN: `https://cdn.discordapp.com/`

Hızlı taramayı geçen en iyi üç strateji, her hedefte ikişer ek istekle yeniden
doğrulanır. HTTP hata kodu alınması ağ/TLS erişiminin kurulduğunu gösterdiği
için bağlantı başarılı sayılır; DNS, TCP veya TLS hataları başarısız sayılır.
Final doğrulamasında her hedefin iki isteği de geçmesi gerekir.

Seçim sırası:

1. En yüksek başarılı deneme sayısı
2. En düşük medyan gecikme
3. En düşük gecikme dalgalanması

Kaydedilen stratejinin adı ve argümanları her açılışta izin verilen strateji
listesiyle karşılaştırılır. Kayıt ayrıca SHA-256 ile anonimleştirilmiş bir
makine bağı içerir; başka bilgisayara kopyalanan paket o bilgisayarda yeniden
kalibre edilir. Ham Windows MachineGuid değeri dosyaya yazılmaz. Daha sonra API, updater ve CDN ikişer kez yeniden
kontrol edilir. Kayıtlı strateji başarısızsa fallback denenir; iki seçenek de
başarısızsa Discord açılmaz.

## Discord başlatma

- Discord zaten çalışıyorsa zorla kapatılmaz ve ikinci kopya açılmaz.
- Çalışmıyorsa `app-*` klasörleri metin olarak değil gerçek sürüm numarasıyla
  sıralanır ve en yeni `Discord.exe` başlatılır.
- Discord işleminin gerçekten oluşması 15 saniyeye kadar beklenir.
- Başlatma doğrulanmadan başarı mesajı yazılmaz.

## Kaldırma

`DiscorDPI_Uninstall.cmd`, `lib/uninstall.ps1` dosyasını yönetici olarak açar.
Kaldırıcı:

1. Yalnızca bu paketin GoodbyeDPI işlemini kapatır.
2. Yalnızca bu pakete ait, durmuş WinDivert servis kaydını kaldırır.
3. Yalnızca işaretli hosts bloğunu kaldırıp DNS önbelleğini temizler.
4. Bu paketin `lib` klasörünü ve dört kök dosyasını siler.
5. Paket klasöründe başka dosya veya klasör varsa onları ve ana klasörü korur.

## Dosyalar

- `discord_smart.ps1`: ana akış, DNS çözümleme, kalibrasyon ve Discord başlatma
- `discord_common.ps1`: kapsamlı işlem/sürücü ve güvenli hosts yardımcıları
- `uninstall.ps1`: güvenli kaldırma
- `discord_domains.txt`: GoodbyeDPI alan adı listesi
- `discord_strategy.json`: bu bilgisayara ait kalibrasyon sonucu
- `discord_log.txt`: çalışma günlüğü
- `test_startup_cleanup.ps1`: sözdizimi, kapsam ve hosts güvenliği testleri
- `IKILI_DOSYA_KAYNAKLARI.md`: üçüncü taraf ikili kaynakları ve hash değerleri

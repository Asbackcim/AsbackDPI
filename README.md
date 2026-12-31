<div align="center">
  <img src="AsbackDPI.Wpf/assets/logo.png" alt="AsbackDPI" width="96" />
  <h1>AsbackDPI</h1>
  <p><strong>Windows için .NET tabanlı DPI yardımcı uygulaması</strong></p>
  <p><em>Developed by AsbackDEV</em></p>

  <p>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-2563EB?style=flat-square&logo=windows" alt="Platform: Windows" />
    <img src="https://img.shields.io/badge/Version-v3.1.1-10B981?style=flat-square" alt="Version: 3.1.1" />
    <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
  </p>

  <p>
    <a href="https://github.com/Asbackcim/AsbackDPI/releases/latest"><strong>⬇️ Setup.exe indir</strong></a>
    ·
    <a href="https://github.com/Asbackcim/AsbackDPI/raw/refs/heads/main/downloads/AsbackDPI_v3.1_Kurulum.zip"><strong>Kurulum ZIP’ini indir</strong></a>
  </p>
</div>

---

## Kurulum

### Hazır Setup

1. [Son sürümün Setup.exe dosyasını](https://github.com/Asbackcim/AsbackDPI/releases/latest) indirin.
2. Dosyayı çalıştırıp Windows yönetici iznini onaylayın.
3. Kurulum tamamlanınca masaüstündeki **AsbackDPI v3.1** kısayolunu açın.

Uygulama açıldığında otomatik bağlanma ayarı açıktır. DPI motoru Windows ağ sürücüsünü kullanır; başlatırken yönetici izni gerekir. Bilgisayar, güvenlik yazılımı ve internet sağlayıcısına göre bağlantı ve performans değişebilir.

### Kurulum ZIP’i

Repo içindeki `downloads/AsbackDPI_v3.1_Kurulum.zip` dosyasını indirin, çıkarın ve `install.cmd` dosyasını çalıştırın. ZIP paketinde uygulamanın çalışması için gereken dosyalar bulunur.

## Özellikler

- WPF tabanlı Windows masaüstü arayüzü
- DPI motoru için WinDivert ve GoodbyeDPI bileşenleri
- DPI hedef profilleri ve ağ tanılama araçları
- Ayarları yerel uygulama verilerinde saklama

## Mobil Hotspot / Vodafone & 4G Modem Notları

- **NAT uyumlu `--native-frag` profili:** Vodafone ve telefon hotspot / 4G modem bağlantılarında `-9 --auto-ttl` veya düşük TTL yerine `-p -r -s -f 2 -e 2 --native-frag` profili (`Vodafone / Mobil` ve `Mobil Hotspot / 4G Modem`) kullanılır. Global `UDP:443` engelleyen `-q` bayrağı, EA Javelin Anticheat gibi QUIC/UDP tabanlı anti-cheat servislerini bozmamak için kaldırıldı.
- **Güvenli `AutoDetect` başlangıç senkronizasyonu:** Otomatik ISS algılama `config.json` içindeki `AutoDetect` tercihini ezmez; açılışta algılamanın tamamlanmasını bekler ve gerekirse çalışan WinDivert motorunu doğru profille yeniden başlatır.
- **Genişletilmiş Discord / Roblox listesi:** `blacklist.txt` çıktısı tekrar eden satırlardan arındırılır; varsayılan paketlere `*.discordcdn.com`, `*.rbxtrk.com`, `*.rbxinfra.net` ve `*.rbxinfra.com` eklendi.
- **DNS ve IPv6 uyarısı:** Düz UDP:53 DNS sorgularını yönlendiren (`195.175.254.2` vb.) veya link-local IPv6 DNS dağıtan modem/hotspot ağlarında ağ bağdaştırıcısında Cloudflare (`1.1.1.1` / `1.0.0.1`) + Windows DoH kullanılması ve gerçek IPv6 internet rotası yoksa ilgili bağdaştırıcıda IPv6'nın kapatılması önerilir. `HasActiveIPv6()` artık IPv6 ağ geçidi olmayan ve yalnızca ULA (`fc00::/7`) adresi taşıyan adaptörleri küresel IPv6 saymaz.

### Ağ / DNS / Güvenlik Duvarı Yardımcı Betiği

Yönetici PowerShell'de isteğe bağlı olarak çalıştırılabilecek geri alınabilir yardımcı betik `tools/Optimize-NetworkAndDns.ps1`:

```powershell
# Uygula (aktif adaptöre Cloudflare DoH + DNS yönlendirme ve 195.175.254.2 engel kuralları)
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Optimize-NetworkAndDns.ps1 -DisableIPv6OnActive

# Geri al (DHCP DNS, IPv6 ve güvenlik duvarı kurallarını varsayılana döndürür)
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Optimize-NetworkAndDns.ps1 -Revert
```

## Geliştirici kurulumu

Windows x64 ve .NET 10 SDK gerekir.

```powershell
dotnet restore .\AsbackDPI.slnx
dotnet build .\AsbackDPI.slnx -c Release
dotnet publish .\AsbackDPI.Wpf\AsbackDPI.Wpf.csproj -c Release -r win-x64 --self-contained true -o .\publish
```

## Proje yapısı

| Klasör | İçerik |
| --- | --- |
| `AsbackDPI.Core` | Ağ motoru, kurallar, ayarlar ve tanılama kodu |
| `AsbackDPI.Wpf` | Windows masaüstü arayüzü ve uygulama varlıkları |
| `downloads` | Arkadaşa gönderilebilen kurulum paketi |
| `licenses` | Dağıtılan üçüncü taraf bileşenlerin lisans metinleri |

## Üçüncü taraf bileşenler

Uygulama GoodbyeDPI ve WinDivert bileşenlerini kullanır. İlgili lisans metinleri [`licenses`](licenses/) klasöründedir.

- [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI)
- [WinDivert](https://github.com/basil00/WinDivert)

## Lisans

Bu repodaki AsbackDPI kaynak kodunun lisans durumu ayrıca belirtilmemiştir. `licenses/` klasöründeki metinler yalnızca ilgili üçüncü taraf bileşenlere aittir.

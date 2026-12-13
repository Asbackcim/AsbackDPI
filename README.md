<div align="center">
  <img src="AsbackDPI.Wpf/assets/logo.png" alt="AsbackDPI" width="96" />
  <h1>AsbackDPI</h1>
  <p><strong>Windows için .NET tabanlı DPI yardımcı uygulaması</strong></p>
  <p><em>Developed by AsbackDEV</em></p>

  <p>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-2563EB?style=flat-square&logo=windows" alt="Platform: Windows" />
    <img src="https://img.shields.io/badge/Version-v3.1-10B981?style=flat-square" alt="Version: 3.1" />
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

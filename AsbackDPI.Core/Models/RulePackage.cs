using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace AsbackDPI.Core.Models
{
    public enum RuleCategory
    {
        Banking,       // Türk Bankaları ve Finans (Doğrudan/Muaf - Sıfır DPI)
        GamingCdn,     // Xbox, Steam, Epic Games CDN (Doğrudan/Muaf)
        Government,    // e-Devlet ve Resmi Kamu Portalları (Doğrudan/Muaf)
        DiscordSuite,  // Discord Ses & Metin Ekosistemi (DPI Bypass)
        RobloxPlatform,// Roblox & Sanal Oyun Servisleri (DPI Bypass)
        MediaSocial,   // Medya, Pastebin, Imgur, Wattpad (DPI Bypass)
        AiServices,    // Yapay Zeka ve Geliştirici Servisleri (DPI Bypass)
        Custom         // Kullanıcı Özel Paketi
    }

    public class RulePackage : INotifyPropertyChanged
    {
        private bool _isEnabled = true;
        private bool _isExpanded = false;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string TagCode { get; set; } = "CORE";
        public string Description { get; set; } = "";
        public RuleCategory Category { get; set; } = RuleCategory.Custom;
        
        // true: Korumalı Doğrudan (Banka / Xbox CDN - Kesinlikle DPI UYGULANMAZ)
        // false: DPI Atlatma Uygulanacak (Discord, Roblox, vb.)
        public bool IsDirect { get; set; } = true;

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (_isEnabled != value)
                {
                    _isEnabled = value;
                    OnPropertyChanged();
                }
            }
        }

        [JsonIgnore]
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    OnPropertyChanged();
                }
            }
        }

        private ObservableCollection<string> _domains = new();

        public ObservableCollection<string> Domains
        {
            get => _domains;
            set
            {
                if (_domains != null) _domains.CollectionChanged -= OnDomainsChanged;
                _domains = value ?? new ObservableCollection<string>();
                _domains.CollectionChanged += OnDomainsChanged;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DomainCount));
            }
        }

        public RulePackage()
        {
            _domains.CollectionChanged += OnDomainsChanged;
        }

        private void OnDomainsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            OnPropertyChanged(nameof(DomainCount));
        }

        [JsonIgnore]
        public int DomainCount => Domains.Count;

        [JsonIgnore]
        public string BadgeText => IsDirect ? "DOĞRUDAN // 0 DOKUNUŞ" : "DPI BYPASS // AKTİF";
        [JsonIgnore]
        public string BadgeColor => IsDirect ? "#34D399" : "#FB7185";
        [JsonIgnore]
        public string BadgeBackground => IsDirect ? "#064E3B" : "#3B0A18";

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public static ObservableCollection<RulePackage> GetDefaultPackages()
        {
            var packages = new ObservableCollection<RulePackage>();

            // 1. TÜRK BANKALARI & FİNANS (DOĞRUDAN / MUAF)
            var bankPkg = new RulePackage
            {
                Id = "banks",
                Name = "Türk Bankaları & Finansal Sistemler",
                TagCode = "BANK",
                Category = RuleCategory.Banking,
                IsDirect = true,
                IsEnabled = true,
                Description = "VakıfBank, Ziraat, İş Bankası, Garanti BBVA vb. 25+ banka. WAF engellerine takılmadan %100 doğrudan bağlanır."
            };
            string[] banks = {
                "*.vakifbank.com.tr", "*.vakifkatilim.com.tr",
                "*.ziraatbank.com.tr", "*.ziraatkatilim.com.tr",
                "*.isbank.com.tr", "*.garantibbva.com.tr",
                "*.akbank.com.tr", "*.yapikredi.com.tr",
                "*.qnb.com.tr", "*.qnbfinansbank.com",
                "*.denizbank.com", "*.denizbank.com.tr",
                "*.teb.com.tr", "*.halkbank.com.tr",
                "*.fibabanka.com.tr", "*.enpara.com",
                "*.papara.com", "*.param.com.tr",
                "*.turkiyefinans.com.tr", "*.kuveytturk.com.tr",
                "*.albaraka.com.tr", "*.odeabank.com.tr",
                "*.ing.com.tr", "*.sekerbank.com.tr",
                "*.anadolubank.com.tr", "*.burgan.com.tr",
                "*.bkm.com.tr", "*.bkmexpress.com.tr"
            };
            foreach (var b in banks) bankPkg.Domains.Add(b);
            packages.Add(bankPkg);

            // 2. XBOX & MICROSOFT DAĞITIM AĞI (DOĞRUDAN / MUAF)
            var xboxPkg = new RulePackage
            {
                Id = "xbox",
                Name = "Xbox Live & Microsoft CDN",
                TagCode = "XBOX",
                Category = RuleCategory.GamingCdn,
                IsDirect = true,
                IsEnabled = true,
                Description = "Xbox Live, Windows Mağazası ve Delivery Optimization indirme CDN'leri. Hız düşüşü ve indirme hatası yaşanmaz."
            };
            string[] xbox = {
                "*.xbox.com", "*.xboxlive.com", "*.microsoft.com",
                "*.windowsupdate.com", "*.delivery.mp.microsoft.com",
                "*.dl.delivery.mp.microsoft.com", "*.tlu.dl.delivery.mp.microsoft.com",
                "*.assets1.xboxlive.com", "*.assets2.xboxlive.com",
                "*.dlassets.xboxlive.com", "*.msecnd.net",
                "*.msftconnecttest.com", "*.trafficmanager.net",
                "*.footprint.net", "*.edgesuite.net",
                "*.akamai.net", "*.akamaized.net",
                "*.fastly.net", "*.globalcdn.co"
            };
            foreach (var x in xbox) xboxPkg.Domains.Add(x);
            packages.Add(xboxPkg);

            // 3. OYUN PLATFORMLARI & CDN (DOĞRUDAN / MUAF)
            var gamePkg = new RulePackage
            {
                Id = "games_cdn",
                Name = "Oyun İndirme CDN & Anti-Cheat",
                TagCode = "GAME",
                Category = RuleCategory.GamingCdn,
                IsDirect = true,
                IsEnabled = true,
                Description = "Steam, Epic Games, Riot Vanguard, Battle.net ve EA oyun indirme ve güvenlik ağları."
            };
            string[] games = {
                "*.steamcontent.com", "*.steamstatic.com", "*.steampowered.com",
                "*.epicgames.com", "*.unrealengine.com",
                "*.riotgames.com", "*.leagueoflegends.com", "*.pvp.net",
                "*.battle.net", "*.blizzard.com",
                "*.ea.com", "*.origin.com",
                "*.ubisoft.com", "*.gog.com"
            };
            foreach (var g in games) gamePkg.Domains.Add(g);
            packages.Add(gamePkg);

            // 4. e-DEVLET & KAMU HİZMETLERİ (DOĞRUDAN / MUAF)
            var govPkg = new RulePackage
            {
                Id = "gov",
                Name = "e-Devlet & Resmi Kamu Portalları",
                TagCode = "GOV",
                Category = RuleCategory.Government,
                IsDirect = true,
                IsEnabled = true,
                Description = "turkiye.gov.tr, GİB, MHRS, ÖSYM, MEB ve e-Nabız. Doğrudan ve güvenli bağlantı."
            };
            string[] gov = {
                "*.turkiye.gov.tr", "*.gib.gov.tr", "*.mhrs.gov.tr",
                "*.enabiz.gov.tr", "*.osym.gov.tr", "*.meb.gov.tr",
                "*.sgk.gov.tr", "*.uyap.gov.tr", "*.icisleri.gov.tr",
                "*.adalet.gov.tr"
            };
            foreach (var g in gov) govPkg.Domains.Add(g);
            packages.Add(govPkg);

            // 5. DISCORD EKOSİSTEMİ (DPI ATLATMA AKTİF)
            var discordPkg = new RulePackage
            {
                Id = "discord",
                Name = "Discord & Ses Kanalları (RTC Gateway)",
                TagCode = "VOICE",
                Category = RuleCategory.DiscordSuite,
                IsDirect = false,
                IsEnabled = true,
                Description = "Discord istemcisi, web sürümü, ses kanalları, görsel medya ve WebRTC ağ geçitleri."
            };
            string[] discord = {
                "*.discord.com", "*.discordapp.com", "*.discordapp.net",
                "*.discord.gg", "*.discord.media", "*.discordstatus.com",
                "*.gateway.discord.gg", "*.cdn.discordapp.com",
                "*.discordcdn.com"
            };
            foreach (var d in discord) discordPkg.Domains.Add(d);
            packages.Add(discordPkg);

            // 6. ROBLOX VE DİĞER ENGELLİ OYUNLAR (DPI ATLATMA AKTİF)
            var robloxPkg = new RulePackage
            {
                Id = "roblox",
                Name = "Roblox & Sanal Oyun Servisleri",
                TagCode = "ROBLOX",
                Category = RuleCategory.RobloxPlatform,
                IsDirect = false,
                IsEnabled = true,
                Description = "Roblox ana sayfası, API servisleri, içerik indirme CDN'leri ve oyun sunucuları."
            };
            string[] roblox = {
                "*.roblox.com",
                "roblox.com",
                "*.rbxcdn.com",
                "rbxcdn.com",
                "*.setup.roblox.com",
                "*.robloxlabs.com",
                "*.clientsettingscdn.roblox.com",
                "*.clientsettings.api.roblox.com",
                "*.arkoselabs.com",
                "*.funcaptcha.com",
                "*.arkoselabs.net",
                "*.rbx.com",
                "*.roblox.cn",
                "*.simulprod.com",
                "*.rbxtrk.com",
                "*.rbxinfra.net",
                "*.rbxinfra.com"
            };
            foreach (var r in roblox) robloxPkg.Domains.Add(r);
            packages.Add(robloxPkg);

            // 7. MEDYA & SOSYAL İÇERİK (DPI ATLATMA AKTİF)
            var mediaPkg = new RulePackage
            {
                Id = "media",
                Name = "Sosyal Platformlar & Medya Servisleri",
                TagCode = "MEDIA",
                Category = RuleCategory.MediaSocial,
                IsDirect = false,
                IsEnabled = true,
                Description = "Pastebin, Imgur, Wattpad ve Türkiye'de erişimi kısıtlanmış diğer medya platformları."
            };
            string[] media = {
                "*.pastebin.com", "*.wattpad.com", "*.imgur.com",
                "*.dailymotion.com", "*.archive.org"
            };
            foreach (var m in media) mediaPkg.Domains.Add(m);
            packages.Add(mediaPkg);

            // 8. YAPAY ZEKA VE GELİŞTİRİCİ ARAÇLARI (DPI ATLATMA AKTİF)
            var aiPkg = new RulePackage
            {
                Id = "ai",
                Name = "Yapay Zeka & Geliştirici Servisleri",
                TagCode = "NEURAL",
                Category = RuleCategory.AiServices,
                IsDirect = false,
                IsEnabled = true,
                Description = "OpenAI ChatGPT, Anthropic Claude, HuggingFace ve DeepSeek geliştirici API uç noktaları."
            };
            string[] ai = {
                "*.openai.com", "*.chatgpt.com", "*.anthropic.com",
                "*.claude.ai", "*.huggingface.co", "*.deepseek.com"
            };
            foreach (var a in ai) aiPkg.Domains.Add(a);
            packages.Add(aiPkg);

            return packages;
        }
    }
}

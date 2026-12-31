param(
    [string[]]$AdapterName,
    [switch]$DisableIPv6OnActive,
    [switch]$DisableUdpChecksumOffload,
    [switch]$Revert
)

$ErrorActionPreference = 'Continue'
$FwGroup = 'AsbackDPI Hardening'
$CloudflareV4 = @('1.1.1.1', '1.0.0.1')
$CloudflareV6 = @('2606:4700:4700::1111', '2606:4700:4700::1001')

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Error 'Bu betik yonetici (Administrator) yetkisiyle calistirilmalidir.'
    exit 1
}

if ($AdapterName -and $AdapterName.Count -gt 0) {
    $targets = foreach ($n in $AdapterName) {
        Get-NetAdapter -Name $n -ErrorAction SilentlyContinue
    }
} else {
    $targets = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' }
}

if (-not $targets) {
    Write-Warning 'Hedef ag bagdastiricisi bulunamadi.'
}

if (-not $Revert) {
    Write-Output '--- Cloudflare DNS & Windows DoH yapilandiriliyor ---'
    foreach ($ip in ($CloudflareV4 + $CloudflareV6)) {
        try {
            $existing = Get-DnsClientDohServerAddress -ServerAddress $ip -ErrorAction SilentlyContinue
            if ($existing) {
                Set-DnsClientDohServerAddress -ServerAddress $ip -AutoUpgrade $true -AllowFallbackToUdp $false -ErrorAction Stop
            } else {
                Add-DnsClientDohServerAddress -ServerAddress $ip -DohTemplate 'https://cloudflare-dns.com/dns-query' -AutoUpgrade $true -AllowFallbackToUdp $false -ErrorAction Stop
            }
            Write-Output "DoH aktif: $ip"
        } catch {
            Write-Warning "DoH ayarlanamadi ($ip): $($_.Exception.Message)"
        }
    }

    foreach ($nic in $targets) {
        try {
            if ($DisableIPv6OnActive) {
                Disable-NetAdapterBinding -Name $nic.Name -ComponentID 'ms_tcpip6' -ErrorAction Stop
                Set-DnsClientServerAddress -InterfaceAlias $nic.Name -ServerAddresses $CloudflareV4 -ErrorAction Stop
                Write-Output "$($nic.Name): IPv4 DNS=Cloudflare, IPv6=Kapali"
            } else {
                $v6Binding = Get-NetAdapterBinding -Name $nic.Name -ComponentID 'ms_tcpip6' -ErrorAction SilentlyContinue
                $dnsList = if ($v6Binding -and $v6Binding.Enabled) { $CloudflareV4 + $CloudflareV6 } else { $CloudflareV4 }
                Set-DnsClientServerAddress -InterfaceAlias $nic.Name -ServerAddresses $dnsList -ErrorAction Stop
                Write-Output "$($nic.Name): DNS=$($dnsList -join ', ')"
            }

            if ($DisableUdpChecksumOffload) {
                $prop = Get-NetAdapterAdvancedProperty -Name $nic.Name -RegistryKeyword '*UDPChecksumOffloadIPv4' -ErrorAction SilentlyContinue
                if ($prop) {
                    Set-NetAdapterAdvancedProperty -Name $nic.Name -RegistryKeyword '*UDPChecksumOffloadIPv4' -RegistryValue 0 -NoRestart -ErrorAction Stop
                    Restart-NetAdapter -Name $nic.Name -ErrorAction Stop
                    Write-Output "$($nic.Name): *UDPChecksumOffloadIPv4=0 (bagdastirici yeniden baslatildi)"
                }
            }
        } catch {
            Write-Warning "$($nic.Name) yapilandirilamadi: $($_.Exception.Message)"
        }
    }

    Write-Output '--- Windows Guvenlik Duvari kurallari yapilandiriliyor ---'
    try {
        $oldRules = Get-NetFirewallRule -Group $FwGroup -ErrorAction SilentlyContinue
        if ($oldRules) { $oldRules | Remove-NetFirewallRule -ErrorAction SilentlyContinue }

        New-NetFirewallRule -DisplayName 'AsbackDPI - Allow Redirected DNS Inbound' -Group $FwGroup -Direction Inbound -Action Allow -Protocol UDP -RemoteAddress @('208.67.222.222', '77.88.8.8') -RemotePort @('443', '1253') -Profile Any -Enabled True -ErrorAction Stop | Out-Null
        New-NetFirewallRule -DisplayName 'AsbackDPI - Block DNS Sinkhole 195.175.254.2' -Group $FwGroup -Direction Outbound -Action Block -Protocol Any -RemoteAddress '195.175.254.2' -Profile Any -Enabled True -ErrorAction Stop | Out-Null
        Write-Output 'Yonlendirilen DNS (UDP 443/1253) ve 195.175.254.2 engel kurallari eklendi.'

        $eaGameService = Join-Path $env:ProgramFiles 'EA\AC\EAAntiCheat.GameService.exe'
        if (Test-Path -LiteralPath $eaGameService) {
            New-NetFirewallRule -DisplayName 'AsbackDPI - Allow EAAntiCheat.GameService Out' -Group $FwGroup -Direction Outbound -Action Allow -Program $eaGameService -Profile Any -Enabled True -ErrorAction Stop | Out-Null
            New-NetFirewallRule -DisplayName 'AsbackDPI - Allow EAAntiCheat.GameService In' -Group $FwGroup -Direction Inbound -Action Allow -Program $eaGameService -Profile Any -Enabled True -ErrorAction Stop | Out-Null
            Write-Output 'EA Javelin Anticheat (EAAntiCheat.GameService.exe) guvenlik duvari izinleri eklendi.'
        }
    } catch {
        Write-Warning "Guvenlik duvari kurallari eklenemedi: $($_.Exception.Message)"
    }
} else {
    Write-Output '--- Degisiklikler geri aliniyor ---'
    foreach ($nic in $targets) {
        try {
            $v6Binding = Get-NetAdapterBinding -Name $nic.Name -ComponentID 'ms_tcpip6' -ErrorAction SilentlyContinue
            if ($v6Binding -and (-not $v6Binding.Enabled)) {
                Enable-NetAdapterBinding -Name $nic.Name -ComponentID 'ms_tcpip6' -ErrorAction Stop
                Write-Output "$($nic.Name): IPv6 tekrar acildi"
            }

            Set-DnsClientServerAddress -InterfaceAlias $nic.Name -ResetServerAddresses -ErrorAction Stop
            Write-Output "$($nic.Name): DNS DHCP varsayilanina sifirlandi"

            $prop = Get-NetAdapterAdvancedProperty -Name $nic.Name -RegistryKeyword '*UDPChecksumOffloadIPv4' -ErrorAction SilentlyContinue
            if ($prop -and ($prop.RegistryValue -contains '0')) {
                Set-NetAdapterAdvancedProperty -Name $nic.Name -RegistryKeyword '*UDPChecksumOffloadIPv4' -RegistryValue 3 -NoRestart -ErrorAction Stop
                Restart-NetAdapter -Name $nic.Name -ErrorAction Stop
                Write-Output "$($nic.Name): *UDPChecksumOffloadIPv4=3 olarak geri alindi"
            }
        } catch {
            Write-Warning "$($nic.Name) geri alinamadi: $($_.Exception.Message)"
        }
    }

    try {
        $oldRules = Get-NetFirewallRule -Group $FwGroup -ErrorAction SilentlyContinue
        if ($oldRules) {
            $oldRules | Remove-NetFirewallRule -ErrorAction Stop
            Write-Output "'$FwGroup' guvenlik duvari kurallari kaldirildi."
        }
    } catch {
        Write-Warning "Guvenlik duvari kurallari kaldirilamadi: $($_.Exception.Message)"
    }
}

try {
    Clear-DnsClientCache -ErrorAction Stop
    Write-Output 'DNS onbellegi temizlendi.'
} catch {
    Write-Warning "DNS onbellegi temizlenemedi: $($_.Exception.Message)"
}
exit 0

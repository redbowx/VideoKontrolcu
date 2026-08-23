<#
    Video Kontrolcu - GitHub Release.

    Eski GitHub Release'lerini (indirme dosyalarini) siler, su anki surumu
    dist\ klasorunden yeni Release olarak yukler. Git gecmisi silinmez;
    yalnizca GitHub'daki indirme paketi degisir.

    Onkosul:
      - GitHub CLI (gh) kurulu ve `gh auth login` yapilmis
      - VirusTotal API anahtari: proje klasorunde virustotal.key veya
        ortam degiskeni VIRUSTOTAL_API_KEY
      - Bu klasor bir git deposu ve origin GitHub'a bakiyor
      - dist\VideoKontrolcu-Kurulum-<surum>.exe mevcut (once build.ps1)

    Kullanim:
      Cift tikla:  publish.cmd
      powershell -ExecutionPolicy Bypass -File publish.ps1
      powershell -ExecutionPolicy Bypass -File publish.ps1 -Build
      powershell -ExecutionPolicy Bypass -File publish.ps1 -SkipVirusTotal

    VirusTotal: her Release notuna tablo + SHA-256 yazilir, ayni rapor
    dist\VirusTotal-<surum>.md olarak Release ekine de konur.
    Anahtar yoksa yayin durur (virustotal.key).
#>

param(
    [switch]$Build,
    [switch]$SkipVirusTotal
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $root) { $root = (Get-Location).Path }

function Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

function Get-VirusTotalApiKey {
    $file = Join-Path $root 'virustotal.key'
    if (Test-Path -LiteralPath $file) {
        $raw = (Get-Content -LiteralPath $file -Raw).Trim()
        if ($raw) { return $raw }
    }
    foreach ($name in @('VIRUSTOTAL_API_KEY', 'VT_API_KEY')) {
        $v = [Environment]::GetEnvironmentVariable($name, 'Process')
        if (-not $v) { $v = [Environment]::GetEnvironmentVariable($name, 'User') }
        if ($v) { return $v.Trim() }
    }
    return $null
}

function Invoke-VtGet([string]$ApiKey, [string]$Url) {
    $json = & curl.exe -sS --max-time 60 -H "x-apikey: $ApiKey" -H "accept: application/json" $Url
    if ($LASTEXITCODE -ne 0) { throw "VirusTotal istegi basarisiz: $Url" }
    return $json | ConvertFrom-Json
}

function Submit-VtFile([string]$ApiKey, [string]$Path) {
    $sizeMb = [math]::Round((Get-Item -LiteralPath $Path).Length / 1MB, 1)
    $uploadUrl = 'https://www.virustotal.com/api/v3/files'
    if ($sizeMb -ge 32) {
        $u = Invoke-VtGet $ApiKey 'https://www.virustotal.com/api/v3/files/upload_url'
        $uploadUrl = [string]$u.data
        if (-not $uploadUrl) { throw 'VirusTotal buyuk dosya adresi alinamadi.' }
    }

    Write-Host "    yukleniyor ($sizeMb MB): $(Split-Path $Path -Leaf)"
    $json = & curl.exe -sS --max-time 600 -H "x-apikey: $ApiKey" -H "accept: application/json" `
        -F "file=@$Path" $uploadUrl
    if ($LASTEXITCODE -ne 0) { throw "VirusTotal dosya yukleme hatasi: $Path" }
    $res = $json | ConvertFrom-Json
    $id = [string]$res.data.id
    if (-not $id) { throw "VirusTotal analiz kimligi yok. Yanit: $json" }
    return $id
}

function Wait-VtAnalysis([string]$ApiKey, [string]$AnalysisId) {
    $url = "https://www.virustotal.com/api/v3/analyses/$AnalysisId"
    $deadline = [DateTime]::UtcNow.AddMinutes(8)
    do {
        Start-Sleep -Seconds 20
        $r = Invoke-VtGet $ApiKey $url
        $status = [string]$r.data.attributes.status
        Write-Host "    tarama: $status"
        if ($status -eq 'completed') { return $r }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "VirusTotal taramasi zaman asimina ugradi ($AnalysisId)."
}

function Get-VtFileReport([string]$ApiKey, [string]$Sha256) {
    $json = & curl.exe -sS --max-time 60 -H "x-apikey: $ApiKey" -H "accept: application/json" `
        "https://www.virustotal.com/api/v3/files/$Sha256"
    if ($LASTEXITCODE -ne 0) { return $null }
    $obj = $json | ConvertFrom-Json
    if ($obj.error) { return $null }
    if (-not $obj.data) { return $null }
    return $obj
}

function Invoke-VirusTotalScan([string]$ApiKey, [string]$Path) {
    $sha = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    $name = Split-Path $Path -Leaf
    $gui = "https://www.virustotal.com/gui/file/$sha"

    $existing = Get-VtFileReport $ApiKey $sha

    if ($existing -and $existing.data) {
        Write-Host "    VT'de kayit var, yeniden yuklenmiyor: $name"
    }
    else {
        $analysisId = Submit-VtFile $ApiKey $Path
        Wait-VtAnalysis $ApiKey $analysisId | Out-Null
        Start-Sleep -Seconds 8
        $existing = Get-VtFileReport $ApiKey $sha
    }

    $stats = $existing.data.attributes.last_analysis_stats
    $mal = [int]$stats.malicious
    $sus = [int]$stats.suspicious
    $und = [int]$stats.undetected
    $harm = [int]$stats.harmless
    $engines = $mal + $sus + $und + $harm
    return [pscustomobject]@{
        Name       = $name
        Sha256     = $sha
        Malicious  = $mal
        Suspicious = $sus
        Engines    = $engines
        Url        = $gui
        Summary    = "$mal / $engines tespit"
    }
}

function Write-VirusTotalAsset([string]$Version, $VtReports) {
    $nl = "`n"
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("# VirusTotal — Video Kontrolcu $Version$nl$nl")
    [void]$sb.Append("Tarama, GitHub Release yuklenmeden hemen once yapilir. Linkler VirusTotal'daki kalici rapordur.$nl$nl")
    [void]$sb.Append("| Dosya | Zararli | Supheli | Motor | Rapor |$nl")
    [void]$sb.Append("|---|---|---|---|---|$nl")
    foreach ($r in @($VtReports)) {
        [void]$sb.Append("| $($r.Name) | $($r.Malicious) | $($r.Suspicious) | $($r.Engines) | $($r.Url) |$nl")
    }
    [void]$sb.Append("$nl## SHA-256$nl$nl")
    foreach ($r in @($VtReports)) {
        [void]$sb.Append("- ``$($r.Sha256)`` — $($r.Name)$nl")
    }
    $path = Join-Path $root "dist\VirusTotal-$Version.md"
    Set-Content -LiteralPath $path -Value $sb.ToString() -Encoding utf8
    return $path
}

function New-ReleaseNotes([string]$Version, $VtReports) {
    $nl = "`n"
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("## Indirme$nl")
    [void]$sb.Append("- Kurulum: ``VideoKontrolcu-Kurulum-$Version.exe``$nl")
    [void]$sb.Append("- Tasinabilir: ``VideoKontrolcu-Tasinabilir-$Version.exe``$nl$nl")
    [void]$sb.Append("Kurulum yonetici yetkisi istemez. Program tepsiye yerlesir; oynaticinin sure cubugunu acmaz.$nl$nl")
    [void]$sb.Append("## Bu surum$nl")
    [void]$sb.Append("- Spotify acikken sarma filme/videoya gider; tepside hangi oturum yazilir.$nl")
    [void]$sb.Append("- Tam ekran oyunlarda (Steam/Epic/Xbox/Riot) kisayollar durur.$nl")
    [void]$sb.Append("- Tam ekran tarayicida Windows medya oturumu varsa kendi sarma suresi ve ses.$nl")
    [void]$sb.Append("- Yazi kutusundayken Space ve oklar yutulmaz.$nl")
    [void]$sb.Append("- Yenilikler otomatik acilmaz; tepsi bildiriminden bakilir.$nl$nl")

    if ($VtReports -and @($VtReports).Count -gt 0) {
        [void]$sb.Append("## VirusTotal$nl$nl")
        [void]$sb.Append("Kurulum ve tasinabilir dosya yayin oncesi tarandi. Ayrinti ``VirusTotal-$Version.md`` ekindedir.$nl$nl")
        [void]$sb.Append("| Dosya | Zararli | Supheli | Motor | Rapor |$nl")
        [void]$sb.Append("|---|---|---|---|---|$nl")
        foreach ($r in $VtReports) {
            [void]$sb.Append("| $($r.Name) | $($r.Malicious) | $($r.Suspicious) | $($r.Engines) | [rapor]($($r.Url)) |$nl")
        }
        [void]$sb.Append("$nlSHA-256:$nl")
        foreach ($r in $VtReports) {
            [void]$sb.Append("- ``$($r.Sha256)``  ($($r.Name))$nl")
        }
        [void]$sb.Append("$nl")
    }
    else {
        [void]$sb.Append("## VirusTotal$nl$nl")
        [void]$sb.Append("Bu yayinda tarama atlandi (``-SkipVirusTotal``).$nl$nl")
    }

    return $sb.ToString()
}

$buildScript = Join-Path $root 'build.ps1'
if (-not (Test-Path $buildScript)) { throw "build.ps1 bulunamadi: $buildScript" }

$buildText = Get-Content -LiteralPath $buildScript -Raw
if ($buildText -notmatch '(?m)^\$version = ''([^'']+)''') {
    throw "build.ps1 icinde surum satiri bulunamadi."
}
$version = $Matches[1]
$tag = "v$version"

$setupExe = Join-Path $root "dist\VideoKontrolcu-Kurulum-$version.exe"
$portableExe = Join-Path $root "dist\VideoKontrolcu-Tasinabilir-$version.exe"

if ($Build) {
    Step "Once derleniyor ($version)"
    powershell -ExecutionPolicy Bypass -File $buildScript
    if ($LASTEXITCODE -ne 0) { throw 'Derleme basarisiz.' }
}

if (-not (Test-Path -LiteralPath $setupExe)) {
    throw "Kurulum dosyasi yok. Once build.ps1 calistirin: $setupExe"
}
if (-not (Test-Path -LiteralPath $portableExe)) {
    throw "Tasinabilir dosya yok: $portableExe"
}

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw "GitHub CLI (gh) bulunamadi. https://cli.github.com adresinden kurun, sonra: gh auth login"
}

gh auth status 2>$null
if ($LASTEXITCODE -ne 0) { throw 'GitHub oturumu yok. Calistirin: gh auth login' }

$vtReports = @()
$vtKey = $null
if (-not $SkipVirusTotal) {
    $vtKey = Get-VirusTotalApiKey
    if (-not $vtKey) {
        throw @"
VirusTotal API anahtari yok. Her Release tarama sonucuyla yayinlanir.

1) https://www.virustotal.com/gui/my-apikey adresinden ucretsiz anahtar alin
2) Proje klasorune virustotal.key dosyasi koyup anahtari tek satira yazin
   (bu dosya GitHub'a gitmez)

Gecici atlamak icin: publish.ps1 -SkipVirusTotal
"@
    }
}

Push-Location $root
try {
    $remote = git remote get-url origin 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($remote)) {
        throw "git origin yok. Once GitHub deposunu olusturup origin olarak ekleyin."
    }

    Step "Eski Release'ler siliniyor (varsa)"
    $json = gh release list --limit 50 --json tagName | ConvertFrom-Json
    foreach ($rel in $json) {
        $oldTag = $rel.tagName
        if ([string]::IsNullOrWhiteSpace($oldTag)) { continue }
        Write-Host "    siliniyor: $oldTag"
        gh release delete $oldTag --yes --cleanup-tag
        if ($LASTEXITCODE -ne 0) {
            throw "Release silinemedi: $oldTag"
        }
    }

    $vtReports = @()
    if ($SkipVirusTotal) {
        Step "VirusTotal atlandi (-SkipVirusTotal)"
    }
    else {
        Step "VirusTotal taramasi"
        $vtReports += Invoke-VirusTotalScan $vtKey $setupExe
        Start-Sleep -Seconds 16
        $vtReports += Invoke-VirusTotalScan $vtKey $portableExe
        foreach ($r in $vtReports) {
            Write-Host "    $($r.Name): $($r.Summary)  $($r.Url)"
            if ($r.Malicious -gt 0 -or $r.Suspicious -gt 0) {
                Write-Host "    UYARI: tespit var, Release yine de olusturulacak." -ForegroundColor Yellow
            }
        }
    }

    $notesPath = Join-Path $root "dist\release-notes-$version.md"
    $notes = New-ReleaseNotes $version $vtReports
    Set-Content -LiteralPath $notesPath -Value $notes -Encoding utf8

    $vtAsset = $null
    if (@($vtReports).Count -gt 0) {
        $vtAsset = Write-VirusTotalAsset $version $vtReports
        Step "VirusTotal raporu: $vtAsset"
    }

    Step "Yeni Release yukleniyor ($tag)"
    $upload = @($setupExe, $portableExe)
    if ($vtAsset) { $upload += $vtAsset }
    gh release create $tag `
        --title "Video Kontrolcu $version" `
        --notes-file $notesPath `
        --latest `
        @upload
    if ($LASTEXITCODE -ne 0) { throw 'Release olusturulamadi.' }

    $url = gh release view $tag --json url --jq .url
    Write-Host ''
    Write-Host 'Yayin tamamlandi.' -ForegroundColor Green
    Write-Host "  $url"
}
finally {
    Pop-Location
}

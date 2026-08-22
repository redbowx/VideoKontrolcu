<#
    Video Kontrolcu - GitHub Release.

    Eski GitHub Release'lerini (indirme dosyalarini) siler, su anki surumu
    dist\ klasorunden yeni Release olarak yukler. Git gecmisi silinmez;
    yalnizca GitHub'daki indirme paketi degisir.

    Onkosul:
      - GitHub CLI (gh) kurulu ve `gh auth login` yapilmis
      - Bu klasor bir git deposu ve origin GitHub'a bakiyor
      - dist\VideoKontrolcu-Kurulum-<surum>.exe mevcut (once build.ps1)

    Kullanim:
      powershell -ExecutionPolicy Bypass -File publish.ps1
      powershell -ExecutionPolicy Bypass -File publish.ps1 -Build
#>

param(
    [switch]$Build
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $root) { $root = (Get-Location).Path }

function Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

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

    Step "Yeni Release yukleniyor ($tag)"
    gh release create $tag `
        --title "Video Kontrolcu $version" `
        --notes "Kurulum: VideoKontrolcu-Kurulum-$version.exe`nTasinabilir: VideoKontrolcu-Tasinabilir-$version.exe" `
        --latest `
        $setupExe `
        $portableExe
    if ($LASTEXITCODE -ne 0) { throw 'Release olusturulamadi.' }

    $url = gh release view $tag --json url --jq .url
    Write-Host ''
    Write-Host 'Yayin tamamlandi.' -ForegroundColor Green
    Write-Host "  $url"
}
finally {
    Pop-Location
}

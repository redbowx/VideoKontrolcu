<#
    Video Kontrolcu - tam derleme zinciri.

      1) Uygulamayi tek dosya, kendi kendine yeterli olarak yayinlar
         (hedef bilgisayarda .NET kurulu olmasi gerekmez)
      2) Ciktiyi payload.zip olarak paketler
      3) Kurulum programini derler (payload.zip gomulur)
      4) Sonucu dist\ klasorune kopyalar

    Kullanim:  powershell -ExecutionPolicy Bypass -File build.ps1
#>

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $root) { $root = (Get-Location).Path }

$appProject   = Join-Path $root 'src\VideoKontrolcu\VideoKontrolcu.csproj'
$setupProject = Join-Path $root 'src\Setup\Setup.csproj'
$appPublish   = Join-Path $root 'build\app'
$setupPublish = Join-Path $root 'build\setup'
$payloadZip   = Join-Path $root 'src\Setup\payload.zip'
$dist         = Join-Path $root 'dist'

$version = '1.0.15'

function Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

# Calisan ornek dosyalari kilitler (tasinabilir surum de dahil).
Get-Process -ErrorAction SilentlyContinue |
    Where-Object { $_.ProcessName -like 'VideoKontrolcu*' } | ForEach-Object {
    Step "Calisan surum kapatiliyor (PID $($_.Id))"
    try { $_.Kill(); $_.WaitForExit(5000) } catch {}
}

# ---------------------------------------------------------------- 1) uygulama
Step 'Uygulama yayinlaniyor (tek dosya, kendi kendine yeterli)'
if (Test-Path $appPublish) { Remove-Item $appPublish -Recurse -Force }

dotnet publish $appProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -p:GenerateDocumentationFile=false `
    -o $appPublish `
    --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Uygulama yayinlanamadi.' }

$appExe = Join-Path $appPublish 'VideoKontrolcu.exe'
if (-not (Test-Path $appExe)) { throw "Beklenen cikti bulunamadi: $appExe" }
$appSizeMb = [math]::Round((Get-Item $appExe).Length / 1MB, 1)
Write-Host "    VideoKontrolcu.exe : $appSizeMb MB"

# ---------------------------------------------------------- 1b) kaldirma exe
Step 'Kaldirma programi derleniyor'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe bulunamadi: $csc" }
$kaldirCs = Join-Path $root 'src\Kaldir\Kaldir.cs'
$icon = Join-Path $root 'src\VideoKontrolcu\Resources\app.ico'
$kaldirTmp = Join-Path $appPublish 'Kaldir.exe'
$kaldirOut = Join-Path $appPublish 'Kaldır.exe'
& $csc /nologo /target:winexe /optimize+ /win32icon:"$icon" /r:System.dll /out:"$kaldirTmp" "$kaldirCs"
if ($LASTEXITCODE -ne 0) { throw 'Kaldirma programi derlenemedi.' }
Move-Item -LiteralPath $kaldirTmp -Destination $kaldirOut -Force
$kaldirKb = [math]::Round((Get-Item -LiteralPath $kaldirOut).Length / 1KB, 1)
Write-Host "    Kaldır.exe         : $kaldirKb KB"

# ------------------------------------------------------------- 2) payload.zip
Step 'Kurulum paketi hazirlaniyor'
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Compress-Archive -Path (Join-Path $appPublish '*') -DestinationPath $payloadZip -CompressionLevel Optimal
$zipSizeMb = [math]::Round((Get-Item $payloadZip).Length / 1MB, 1)
Write-Host "    payload.zip        : $zipSizeMb MB"

# ------------------------------------------------------------------ 3) kurulum
Step 'Kurulum programi derleniyor'
if (Test-Path $setupPublish) { Remove-Item $setupPublish -Recurse -Force }

dotnet publish $setupProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -o $setupPublish `
    --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Kurulum programi derlenemedi.' }

# ---------------------------------------------------------------------- 4) dist
Step 'dist klasorune kopyalaniyor'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$setupSource = Join-Path $setupPublish 'VideoKontrolcu-Kurulum.exe'
$setupTarget = Join-Path $dist "VideoKontrolcu-Kurulum-$version.exe"
Copy-Item $setupSource $setupTarget -Force

# Kurmak istemeyenler icin tasinabilir surum de birakilir.
Copy-Item $appExe (Join-Path $dist "VideoKontrolcu-Tasinabilir-$version.exe") -Force

$setupSizeMb = [math]::Round((Get-Item $setupTarget).Length / 1MB, 1)

Write-Host ''
Write-Host 'Derleme tamamlandi.' -ForegroundColor Green
Write-Host "  Kurulum     : $setupTarget  ($setupSizeMb MB)"
Write-Host "  Tasinabilir : $(Join-Path $dist "VideoKontrolcu-Tasinabilir-$version.exe")  ($appSizeMb MB)"

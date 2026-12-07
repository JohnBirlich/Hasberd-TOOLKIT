<#
.SYNOPSIS
    Сборка, тестирование и публикация HASBERD TOOLKIT (Self-contained Single File, win-x64).
.EXAMPLE
    .\scripts\publish.ps1
    .\scripts\publish.ps1 -OutputDir "E:\PortableLauncher" -SkipTests
#>
[CmdletBinding()]
param(
    [string]$OutputDir = "",
    [switch]$SkipTests,
    [switch]$PreserveExistingConfig
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src\HasberdLauncher\HasberdLauncher.csproj"
$testProject = Join-Path $repoRoot "tests\HasberdLauncher.Tests\HasberdLauncher.Tests.csproj"
$templateDir = Join-Path $repoRoot "usb-template\PortableLauncher"

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "dist\PortableLauncher"
}

Write-Host "=== HASBERD TOOLKIT — Publish (win-x64 Single-File) ===" -ForegroundColor Cyan

# Проверка наличия .NET SDK
$dotnetVersion = & dotnet --version
Write-Host "Обнаружен .NET SDK: $dotnetVersion" -ForegroundColor Gray

if (-not $dotnetVersion.StartsWith("10.")) {
    Write-Warning "Рекомендуется .NET 10 SDK (обнаружена версия $dotnetVersion)."
}

# 1. Запуск модульных тестов ядра
if (-not $SkipTests) {
    Write-Host "`n[1/3] Запуск модульных тестов HasberdLauncher.Tests..." -ForegroundColor Yellow
    & dotnet test $testProject -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Тесты завершились с ошибкой (код $LASTEXITCODE)."
    }
}
else {
    Write-Host "`n[1/3] Тесты пропущены (-SkipTests)." -ForegroundColor DarkGray
}

# 2. Публикация Self-contained Single-File HASBERD.exe
$stagingDir = Join-Path $repoRoot "dist\_staging"
if (Test-Path $stagingDir) {
    Remove-Item $stagingDir -Recurse -Force
}

Write-Host "`n[2/3] Публикация HASBERD.exe (net10.0-windows, win-x64, self-contained, single-file)..." -ForegroundColor Yellow
& dotnet publish $appProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $stagingDir `
    --nologo

if ($LASTEXITCODE -ne 0) {
    throw "Публикация завершилась с ошибкой (код $LASTEXITCODE)."
}

# 3. Сборка готового каталога PortableLauncher/
Write-Host "`n[3/3] Подготовка каталога: $OutputDir" -ForegroundColor Yellow
$dataDir = Join-Path $OutputDir "Data"
$logsDir = Join-Path $dataDir "Logs"
New-Item -ItemType Directory -Path $logsDir -Force | Out-Null

$exeSrc = Join-Path $stagingDir "HASBERD.exe"
$exeDst = Join-Path $OutputDir "HASBERD.exe"
Copy-Item -Path $exeSrc -Destination $exeDst -Force

$appsDst = Join-Path $OutputDir "apps.json"
if (-not ($PreserveExistingConfig -and (Test-Path $appsDst))) {
    Copy-Item -Path (Join-Path $templateDir "apps.json") -Destination $appsDst -Force
}

$settingsDst = Join-Path $dataDir "Settings.json"
if (-not ($PreserveExistingConfig -and (Test-Path $settingsDst))) {
    Copy-Item -Path (Join-Path $templateDir "Data\Settings.json") -Destination $settingsDst -Force
}

Copy-Item -Path (Join-Path $templateDir "README.txt") -Destination (Join-Path $OutputDir "README.txt") -Force

Remove-Item $stagingDir -Recurse -Force

$exeSizeMb = [Math]::Round((Get-Item $exeDst).Length / 1MB, 2)
Write-Host "`nГотово! HASBERD.exe успешно собран ($exeSizeMb МБ)." -ForegroundColor Green
Write-Host "Результат: $OutputDir" -ForegroundColor Cyan
Write-Host "Скопируйте папку PortableLauncher в корень USB-флешки Ventoy." -ForegroundColor Gray

<#
.SYNOPSIS
    Сборка, тестирование и публикация Luma-ToolKit (Self-contained Single File, win-x64).
    Версия автоматически считывается из Directory.Build.props.
.EXAMPLE
    .\scripts\publish.ps1
    .\scripts\publish.ps1 -OutputDir "E:\PortableLauncher" -PreserveExistingConfig -SkipTests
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
$propsPath = Join-Path $repoRoot "Directory.Build.props"
$appProject = Join-Path $repoRoot "src\LumaToolKit\LumaToolKit.csproj"
$testProject = Join-Path $repoRoot "tests\LumaToolKit.Tests\LumaToolKit.Tests.csproj"
$templateDir = Join-Path $repoRoot "usb-template\PortableLauncher"

if (-not (Test-Path $propsPath)) {
    throw "Не найден файл единого источника версии: $propsPath"
}
[xml]$propsXml = Get-Content -Path $propsPath -Encoding UTF8
$toolkitVersion = ($propsXml.Project.PropertyGroup.ToolkitVersion | Select-Object -First 1).Trim()
if ([string]::IsNullOrWhiteSpace($toolkitVersion)) {
    throw "Не удалось прочитать свойство <ToolkitVersion> из Directory.Build.props."
}

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "dist\PortableLauncher"
}

Write-Host "=== Luma-ToolKit v$toolkitVersion — Publish (win-x64 Single-File) ===" -ForegroundColor Cyan

# Проверка наличия .NET SDK
$dotnetVersion = & dotnet --version
Write-Host "Обнаружен .NET SDK: $dotnetVersion" -ForegroundColor Gray

if (-not $dotnetVersion.StartsWith("10.")) {
    Write-Warning "Рекомендуется .NET 10 SDK (обнаружена версия $dotnetVersion)."
}

# 1. Запуск модульных тестов ядра
if (-not $SkipTests) {
    Write-Host "`n[1/3] Запуск модульных тестов LumaToolKit.Tests..." -ForegroundColor Yellow
    & dotnet test $testProject -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Тесты завершились с ошибкой (код $LASTEXITCODE)."
    }
}
else {
    Write-Host "`n[1/3] Тесты пропущены (-SkipTests)." -ForegroundColor DarkGray
}

# 2. Публикация Self-contained Single-File Luma-ToolKit.exe
$stagingDir = Join-Path $repoRoot "dist\_staging"
if (Test-Path $stagingDir) {
    Remove-Item $stagingDir -Recurse -Force
}

Write-Host "`n[2/3] Публикация Luma-ToolKit.exe (net10.0-windows, win-x64, self-contained, single-file)..." -ForegroundColor Yellow
& dotnet publish $appProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:PublishReadyToRun=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $stagingDir `
    --nologo

if ($LASTEXITCODE -ne 0) {
    throw "Публикация завершилась с ошибкой (код $LASTEXITCODE)."
}

# 3. Сборка готового каталога PortableLauncher/ (без сторонних программ и коммерческих файлов)
Write-Host "`n[3/3] Подготовка каталога: $OutputDir" -ForegroundColor Yellow
$dataDir = Join-Path $OutputDir "Data"
$logsDir = Join-Path $dataDir "Logs"
$backupsDir = Join-Path $dataDir "Backups"
$cacheDir = Join-Path $dataDir "Cache"
New-Item -ItemType Directory -Path $logsDir, $backupsDir, $cacheDir -Force | Out-Null

$exeSrc = Join-Path $stagingDir "Luma-ToolKit.exe"
$exeDst = Join-Path $OutputDir "Luma-ToolKit.exe"
Copy-Item -Path $exeSrc -Destination $exeDst -Force

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"

function Copy-ConfigSafe {
    param(
        [string]$SourcePath,
        [string]$DestPath,
        [string]$BackupName
    )

    if ($PreserveExistingConfig -and (Test-Path $DestPath)) {
        Write-Host "  Сохранена существующая конфигурация: $DestPath" -ForegroundColor DarkGray
        return
    }

    if (Test-Path $DestPath) {
        $backupTarget = Join-Path $backupsDir "$BackupName.backup-$timestamp.json"
        Copy-Item -Path $DestPath -Destination $backupTarget -Force
        Write-Host "  Создана резервная копия: $backupTarget" -ForegroundColor DarkGray
    }

    Copy-Item -Path $SourcePath -Destination $DestPath -Force
}

Copy-ConfigSafe (Join-Path $templateDir "apps.json") (Join-Path $OutputDir "apps.json") "apps"
Copy-ConfigSafe (Join-Path $templateDir "profiles.json") (Join-Path $OutputDir "profiles.json") "profiles"
Copy-ConfigSafe (Join-Path $templateDir "sources.json") (Join-Path $OutputDir "sources.json") "sources"
Copy-ConfigSafe (Join-Path $templateDir "Data\Settings.json") (Join-Path $dataDir "Settings.json") "Settings"

Copy-Item -Path (Join-Path $templateDir "README.txt") -Destination (Join-Path $OutputDir "README.txt") -Force
$licenseSrc = Join-Path $repoRoot "LICENSE"
if (Test-Path $licenseSrc) {
    Copy-Item -Path $licenseSrc -Destination (Join-Path $OutputDir "LICENSE") -Force
}

Remove-Item $stagingDir -Recurse -Force

$exeSizeMb = [Math]::Round((Get-Item $exeDst).Length / 1MB, 2)
Write-Host "`nГотово! Luma-ToolKit.exe v$toolkitVersion успешно собран ($exeSizeMb МБ)." -ForegroundColor Green
Write-Host "Результат: $OutputDir" -ForegroundColor Cyan
Write-Host "В комплект включены только Luma-ToolKit.exe, JSON-конфиги, README.txt и LICENSE (без сторонних программ)." -ForegroundColor Gray
Write-Host "При обновлении с предыдущей версии замените Luma-ToolKit.exe (с флагом -PreserveExistingConfig); apps.json мигрирует автоматически с бэкапом." -ForegroundColor Gray

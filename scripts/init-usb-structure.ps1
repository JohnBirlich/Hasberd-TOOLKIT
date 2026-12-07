<#
.SYNOPSIS
    Создаёт стандартную структуру папок HASBERD TOOLKIT v2.0.0 на USB-флешке Ventoy.
    Существующие файлы, ISO-образы, legacy v1 папки и конфигурации НЕ перезаписываются и НЕ удаляются.
.EXAMPLE
    .\scripts\init-usb-structure.ps1 -DriveLetter E
    .\scripts\init-usb-structure.ps1 -DriveLetter E -CopyCompiledLauncher
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z]:?\\?$')]
    [string]$DriveLetter,

    [switch]$CopyCompiledLauncher
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$letter = $DriveLetter.Substring(0, 1).ToUpperInvariant()
$usbRoot = "${letter}:\"

if (-not (Test-Path $usbRoot)) {
    throw "Диск $usbRoot не найден. Проверьте подключение USB-накопителя."
}

$driveInfo = Get-CimInstance -ClassName Win32_LogicalDisk -Filter "DeviceID='${letter}:'" -ErrorAction SilentlyContinue
if ($null -ne $driveInfo) {
    $fs = $driveInfo.FileSystem
    $freeGb = [Math]::Round($driveInfo.FreeSpace / 1GB, 2)
    $sizeGb = [Math]::Round($driveInfo.Size / 1GB, 2)
    Write-Host "Целевой диск: $usbRoot ($($driveInfo.VolumeName)) | ФС: $fs | Свободно: $freeGb / $sizeGb ГБ" -ForegroundColor Cyan
    if ($driveInfo.DriveType -ne 2) {
        Write-Warning "Диск $usbRoot не помечен Windows как съёмный (DriveType=$($driveInfo.DriveType)). Убедитесь, что указали верную букву USB."
    }
}

$folders = @(
    "PortableLauncher",
    "PortableLauncher\Data",
    "PortableLauncher\Data\Logs",
    "PortableLauncher\Data\Backups",
    "PortableLauncher\Data\Cache",
    "Programs",
    "Programs\Shared",
    "Programs\Shared\Browsers",
    "Programs\Shared\Utilities",
    "Programs\Shared\Network",
    "Programs\Shared\Other",
    "Programs\Basic",
    "Programs\Basic\Utilities",
    "Programs\Basic\Archives",
    "Programs\Advanced",
    "Programs\Advanced\Utilities",
    "Programs\Advanced\Network",
    "Programs\Advanced\Development",
    "Programs\Advanced\Diagnostics",
    "Programs\Advanced\Other",
    "Runtimes",
    "Runtimes\Visual-C-Runtimes-All-in-One-Jul-2025",
    "Drivers",
    "Drivers\WiFi",
    "Drivers\Bluetooth",
    "Drivers\Chipset",
    "Drivers\Audio",
    "Drivers\GPU",
    "Drivers\Other",
    "Scripts"
)

$created = 0
foreach ($rel in $folders) {
    $full = Join-Path $usbRoot $rel
    if (-not (Test-Path $full)) {
        New-Item -ItemType Directory -Path $full -Force | Out-Null
        $created++
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$templateLauncher = Join-Path $repoRoot "usb-template\PortableLauncher"
$targetLauncher = Join-Path $usbRoot "PortableLauncher"

foreach ($relFile in @("apps.json", "profiles.json", "sources.json", "README.txt", "Data\Settings.json")) {
    $dst = Join-Path $targetLauncher $relFile
    if (-not (Test-Path $dst)) {
        Copy-Item (Join-Path $templateLauncher $relFile) $dst
        Write-Host "Скопирован шаблон: $relFile" -ForegroundColor Gray
    }
    else {
        Write-Host "Сохранён существующий файл: $relFile" -ForegroundColor DarkGray
    }
}

if ($CopyCompiledLauncher) {
    $compiledExe = Join-Path $repoRoot "dist\PortableLauncher\HASBERD.exe"
    if (-not (Test-Path $compiledExe)) {
        throw "Файл $compiledExe не найден. Сначала выполните .\scripts\publish.ps1"
    }
    Copy-Item $compiledExe (Join-Path $targetLauncher "HASBERD.exe") -Force
    Write-Host "Скопирован HASBERD.exe -> $targetLauncher\HASBERD.exe" -ForegroundColor Green
}

Write-Host "`nГотово! Создано новых папок v2.0.0: $created. Существующие файлы и ISO не затронуты." -ForegroundColor Green

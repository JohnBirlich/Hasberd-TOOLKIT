<#
.SYNOPSIS
    Создаёт стандартную структуру папок HASBERD TOOLKIT на USB-флешке Ventoy.
    Существующие файлы, ISO-образы и конфигурации НЕ перезаписываются.
.EXAMPLE
    .\scripts\init-usb-structure.ps1 -DriveLetter E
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
    "Programs",
    "Programs\Browsers",
    "Programs\Utilities",
    "Programs\Diagnostics",
    "Programs\Multimedia",
    "Programs\Development",
    "Programs\Network",
    "Programs\Archives",
    "Programs\Other",
    "Drivers",
    "Drivers\WiFi",
    "Drivers\Bluetooth",
    "Drivers\Chipset",
    "Drivers\Other"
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

$appsTarget = Join-Path $targetLauncher "apps.json"
if (-not (Test-Path $appsTarget)) {
    Copy-Item (Join-Path $templateLauncher "apps.json") $appsTarget
    Write-Host "Скопирован шаблон: apps.json" -ForegroundColor Gray
}

$settingsTarget = Join-Path $targetLauncher "Data\Settings.json"
if (-not (Test-Path $settingsTarget)) {
    Copy-Item (Join-Path $templateLauncher "Data\Settings.json") $settingsTarget
    Write-Host "Скопирован шаблон: Data\Settings.json" -ForegroundColor Gray
}

$readmeTarget = Join-Path $targetLauncher "README.txt"
if (-not (Test-Path $readmeTarget)) {
    Copy-Item (Join-Path $templateLauncher "README.txt") $readmeTarget
    Write-Host "Скопирован файл: README.txt" -ForegroundColor Gray
}

if ($CopyCompiledLauncher) {
    $compiledExe = Join-Path $repoRoot "dist\PortableLauncher\HASBERD.exe"
    if (-not (Test-Path $compiledExe)) {
        throw "Файл $compiledExe не найден. Сначала выполните .\scripts\publish.ps1"
    }
    Copy-Item $compiledExe (Join-Path $targetLauncher "HASBERD.exe") -Force
    Write-Host "Скопирован HASBERD.exe -> $targetLauncher\HASBERD.exe" -ForegroundColor Green
}

Write-Host "`nГотово! Создано новых папок: $created. Существующие файлы не затронуты." -ForegroundColor Green

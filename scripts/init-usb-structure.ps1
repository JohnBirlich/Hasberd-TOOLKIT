<#
.SYNOPSIS
    Создаёт и проверяет полную структуру папок HASBERD TOOLKIT (версия из Directory.Build.props) на USB-накопителе
    или на указанном диске (например C:\ или G:\), не удаляя и не перезаписывая существующие файлы.

.DESCRIPTION
    По умолчанию создаёт все 52 канонических папки программ (Shared / Basic / Advanced с подпапками
    Installer, Portable, Package), Runtimes\Visual-C-Runtimes-All-in-One-Jul-2025, Drivers\{WiFi,
    Bluetooth,Chipset,Audio,GPU,Other}, Scripts, PortableLauncher\Data\{Logs,Backups,Cache}
    и копирует HOW_TO_ADD_APPS.txt (если файла ещё нет).

    При указании -ScanAllDrives проверяет все подключённые диски Windows и автоматически
    досоздаёт недостающие подпапки ТОЛЬКО на дисках, где уже существует папка Programs\.

.EXAMPLE
    .\scripts\init-usb-structure.ps1 -TargetRoot "G:\"
.EXAMPLE
    .\scripts\init-usb-structure.ps1 -ScanAllDrives
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$TargetRoot = "",

    [switch]$ScanAllDrives,

    [switch]$CopyDefaultConfigs
)

$ErrorActionPreference = "Stop"

$CanonicalFolders = @(
    # PortableLauncher data folders
    "PortableLauncher\Data\Logs",
    "PortableLauncher\Data\Backups",
    "PortableLauncher\Data\Cache",

    # Shared -> Browsers (6)
    "Programs\Shared\Browsers\YandexBrowser\Installer",
    "Programs\Shared\Browsers\Firefox\Installer",
    "Programs\Shared\Browsers\DuckDuckGo\Installer",
    "Programs\Shared\Browsers\TorBrowser\Installer",
    "Programs\Shared\Browsers\Brave\Installer",
    "Programs\Shared\Browsers\Chrome\Installer",

    # Shared -> Utilities (1)
    "Programs\Shared\Utilities\MemReduct\Portable",

    # Shared -> Network (3)
    "Programs\Shared\Network\StarDesk\Installer",
    "Programs\Shared\Network\qBittorrent\Installer",
    "Programs\Shared\Network\Telegram\Portable",

    # Shared -> Other (2)
    "Programs\Shared\Other\OfficeProPlus\Package",
    "Programs\Shared\Other\Steam\Installer",

    # Basic (2)
    "Programs\Basic\Utilities\Happ\Installer",
    "Programs\Basic\Archives\WinRAR\Installer",

    # Advanced -> Utilities (11)
    "Programs\Advanced\Utilities\Rufus\Portable",
    "Programs\Advanced\Utilities\TinyTask\Portable",
    "Programs\Advanced\Utilities\ADBAppControl\Portable",
    "Programs\Advanced\Utilities\DDU\Package",
    "Programs\Advanced\Utilities\MSIAfterburner\Installer",
    "Programs\Advanced\Utilities\ProcessHacker\Portable",
    "Programs\Advanced\Utilities\NvidiaProfileInspector\Portable",
    "Programs\Advanced\Utilities\RevoUninstallerPro\Package",
    "Programs\Advanced\Utilities\TotalCommander\Package",
    "Programs\Advanced\Utilities\Recuva\Portable",
    "Programs\Advanced\Utilities\DrWeb\Portable",

    # Advanced -> Network (3)
    "Programs\Advanced\Network\Happ\Installer",
    "Programs\Advanced\Network\WinSCP\Portable",
    "Programs\Advanced\Network\FileZilla\Installer",

    # Advanced -> Development (1)
    "Programs\Advanced\Development\VSCode\Installer",

    # Advanced -> Diagnostics (9)
    "Programs\Advanced\Diagnostics\CrystalDiskInfo\Portable",
    "Programs\Advanced\Diagnostics\Speccy\Portable",
    "Programs\Advanced\Diagnostics\ValiDrive\Portable",
    "Programs\Advanced\Diagnostics\H2testw\Portable",
    "Programs\Advanced\Diagnostics\HeavenBenchmark\Installer",
    "Programs\Advanced\Diagnostics\GPU-Z\Portable",
    "Programs\Advanced\Diagnostics\CPU-Z\Portable",
    "Programs\Advanced\Diagnostics\HWiNFO\Portable",
    "Programs\Advanced\Diagnostics\3DMark11\Installer",

    # Advanced -> Other (2)
    "Programs\Advanced\Other\Obsidian\Installer",
    "Programs\Advanced\Other\MuMuPlayer\Installer",

    # Advanced -> Additional Utilities (v2.2.0) (5)
    "Programs\Advanced\Utilities\Windhawk\Installer",
    "Programs\Advanced\Utilities\OracleVirtualBox\Installer",
    "Programs\Advanced\Utilities\AccentPDFPasswordRecovery\Installer",
    "Programs\Advanced\Utilities\AccentZPR\Installer",
    "Programs\Advanced\Utilities\PasscoverySuite\Installer",

    # Advanced -> Additional Network (v2.2.0) (1)
    "Programs\Advanced\Network\TgWsProxy\Portable",

    # Advanced -> Additional Diagnostics (v2.2.0) (4)
    "Programs\Advanced\Diagnostics\Victoria\Portable",
    "Programs\Advanced\Diagnostics\AIDA64Extreme\Installer",
    "Programs\Advanced\Diagnostics\OCCT\Portable",
    "Programs\Advanced\Diagnostics\Cinebench\Package",

    # Advanced -> Multimedia (v2.2.0) (2)
    "Programs\Advanced\Multimedia\OBSStudio\Installer",
    "Programs\Advanced\Multimedia\HandBrake\Installer",

    # Runtimes / Drivers / Scripts
    "Runtimes\Visual-C-Runtimes-All-in-One-Jul-2025",
    "Drivers\WiFi",
    "Drivers\Bluetooth",
    "Drivers\Chipset",
    "Drivers\Audio",
    "Drivers\GPU",
    "Drivers\Other",
    "Scripts"
)

$RepoRoot = Split-Path -Parent $PSScriptRoot
$PropsFile = Join-Path $RepoRoot "Directory.Build.props"
$ToolkitVersion = "2.3.1"
if (Test-Path $PropsFile) {
    [xml]$propsXml = Get-Content -Path $PropsFile -Encoding UTF8
    $parsedVer = ($propsXml.Project.PropertyGroup.HasberdVersion | Select-Object -First 1)
    if (-not [string]::IsNullOrWhiteSpace($parsedVer)) {
        $ToolkitVersion = $parsedVer.Trim()
    }
}
$TemplateGuide = Join-Path $RepoRoot "usb-template\Programs\HOW_TO_ADD_APPS.txt"
$DefaultsDir = Join-Path $RepoRoot "src\HasberdLauncher\Defaults"

function Ensure-RootStructure {
    param(
        [string]$RootPath,
        [bool]$SkipLauncherData = $false
    )

    $created = 0
    foreach ($rel in $CanonicalFolders) {
        if ($SkipLauncherData -and $rel.StartsWith("PortableLauncher\", [System.StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        $full = Join-Path $RootPath $rel
        if (-not (Test-Path -LiteralPath $full)) {
            New-Item -ItemType Directory -Path $full -Force | Out-Null
            $created++
        }
    }

    $destGuide = Join-Path $RootPath "Programs\HOW_TO_ADD_APPS.txt"
    if ((Test-Path -LiteralPath $TemplateGuide) -and (-not (Test-Path -LiteralPath $destGuide))) {
        Copy-Item -LiteralPath $TemplateGuide -Destination $destGuide
        Write-Host "  [+] Создана инструкция: $destGuide" -ForegroundColor Cyan
    }

    if ($CopyDefaultConfigs -and (-not $SkipLauncherData) -and (Test-Path -LiteralPath $DefaultsDir)) {
        $launcherDir = Join-Path $RootPath "PortableLauncher"
        foreach ($name in @("apps.json", "profiles.json", "sources.json", "README.txt")) {
            $src = Join-Path $DefaultsDir $name
            $dst = Join-Path $launcherDir $name
            if ((Test-Path -LiteralPath $src) -and (-not (Test-Path -LiteralPath $dst))) {
                Copy-Item -LiteralPath $src -Destination $dst
                Write-Host "  [+] Скопирован конфиг: $dst" -ForegroundColor Cyan
            }
        }
    }

    Write-Host "[OK] $RootPath — создано недостающих папок: $created (все существующие файлы сохранены)." -ForegroundColor Green
}

if ($ScanAllDrives) {
    $drives = [System.IO.DriveInfo]::GetDrives() | Where-Object { $_.IsReady }
    $found = 0
    foreach ($d in $drives) {
        $programsPath = Join-Path $d.RootDirectory.FullName "Programs"
        if (Test-Path -LiteralPath $programsPath -PathType Container) {
            $found++
            Write-Host "Обнаружена папка: $programsPath — проверка подпапок v$ToolkitVersion..." -ForegroundColor Yellow
            Ensure-RootStructure -RootPath $d.RootDirectory.FullName -SkipLauncherData $true
        }
    }
    if ($found -eq 0) {
        Write-Host "Папка Programs\ не найдена ни на одном подключённом диске. Укажите -TargetRoot для создания новой структуры." -ForegroundColor Gray
    }
    exit 0
}

if ([string]::IsNullOrWhiteSpace($TargetRoot)) {
    Write-Host "Использование:" -ForegroundColor Yellow
    Write-Host "  .\scripts\init-usb-structure.ps1 -TargetRoot `"G:\`" [-CopyDefaultConfigs]"
    Write-Host "  .\scripts\init-usb-structure.ps1 -ScanAllDrives"
    exit 1
}

if (-not (Test-Path -LiteralPath $TargetRoot)) {
    New-Item -ItemType Directory -Path $TargetRoot -Force | Out-Null
}

Write-Host "Инициализация структуры HASBERD TOOLKIT v$ToolkitVersion в: $TargetRoot" -ForegroundColor Cyan
Ensure-RootStructure -RootPath $TargetRoot -SkipLauncherData $false

<#
.SYNOPSIS
    Создаёт полную каноническую структуру папок Luma-ToolKit на USB/диске.
    Автономный скрипт: работает после распаковки релиза (не требует usb-template/src).

.DESCRIPTION
    - Создаёт только отсутствующие папки (существующие файлы/папки не переименовывает и не удаляет).
    - Источник структуры: каноническая иерархия Luma-ToolKit (UsbHierarchyCatalog).
    - По умолчанию использует диск/корень, где расположен скрипт (или текущий диск).

.EXAMPLE
    .\scripts\init-usb-structure.ps1 -TargetRoot "E:\"
.EXAMPLE
    .\scripts\init-usb-structure.ps1 -ScanAllDrives
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$TargetRoot = "",

    [switch]$ScanAllDrives
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$CanonicalFolders = @(
    'PortableLauncher/Data/Logs'
    'PortableLauncher/Data/Backups'
    'PortableLauncher/Data/Cache'
    'Programs'
    'Programs/AI'
    'Programs/AndroidTools'
    'Programs/Archives'
    'Programs/Automation'
    'Programs/AudioProduction'
    'Programs/Benchmarks'
    'Programs/BootTools'
    'Programs/Browsers'
    'Programs/Codecs'
    'Programs/Communication'
    'Programs/ControllerTools'
    'Programs/DesignTools'
    'Programs/Development'
    'Programs/Diagnostics'
    'Programs/DiskImages'
    'Programs/Documents'
    'Programs/DriverManagement'
    'Programs/Emulators'
    'Programs/FileManagement'
    'Programs/FileTransfer'
    'Programs/Gaming'
    'Programs/HardwareControl'
    'Programs/Multimedia'
    'Programs/Network'
    'Programs/NetworkDiagnostics'
    'Programs/P2P'
    'Programs/PasswordRecovery'
    'Programs/Personalization'
    'Programs/Productivity'
    'Programs/Recovery'
    'Programs/RemoteAccess'
    'Programs/ScientificSoftware'
    'Programs/Security'
    'Programs/SoftwareManagement'
    'Programs/Storage'
    'Programs/SystemTools'
    'Programs/Virtualization'
    'Programs/AI/ChatGPT'
    'Programs/AI/ChatGPT/Installer'
    'Programs/AI/Claude'
    'Programs/AI/Claude/Installer'
    'Programs/AI/Gemini'
    'Programs/AI/Gemini/Installer'
    'Programs/AI/Grok'
    'Programs/AI/Grok/Installer'
    'Programs/AI/LM Studio'
    'Programs/AI/LM Studio/Installer'
    'Programs/AI/Qwen'
    'Programs/AI/Qwen/Installer'
    'Programs/AndroidTools/ADB AppControl'
    'Programs/AndroidTools/ADB AppControl/Installer'
    'Programs/AndroidTools/ADB AppControl/Portable'
    'Programs/Archives/7-Zip'
    'Programs/Archives/7-Zip/Installer'
    'Programs/Archives/7-Zip/Portable'
    'Programs/Archives/WinRAR'
    'Programs/Archives/WinRAR/Installer'
    'Programs/Automation/AutoHotkey'
    'Programs/Automation/AutoHotkey/Installer'
    'Programs/Automation/AutoHotkey/Portable'
    'Programs/Automation/GS Auto Clicker'
    'Programs/Automation/GS Auto Clicker/Installer'
    'Programs/Automation/Natro Macro'
    'Programs/Automation/Natro Macro/Portable'
    'Programs/Automation/OP Auto Clicker'
    'Programs/Automation/OP Auto Clicker/Installer'
    'Programs/Automation/Revolution Macro'
    'Programs/Automation/Revolution Macro/Portable'
    'Programs/Automation/TinyTask'
    'Programs/Automation/TinyTask/Portable'
    'Programs/AudioProduction/FL Studio'
    'Programs/AudioProduction/FL Studio/Installer'
    'Programs/Benchmarks/3DMark11'
    'Programs/Benchmarks/3DMark11/Installer'
    'Programs/Benchmarks/Cinebench'
    'Programs/Benchmarks/Cinebench/Portable'
    'Programs/Benchmarks/FurMark'
    'Programs/Benchmarks/FurMark/Installer'
    'Programs/Benchmarks/FurMark/Portable'
    'Programs/Benchmarks/HeavenBenchmark'
    'Programs/Benchmarks/HeavenBenchmark/Installer'
    'Programs/Benchmarks/OCCT'
    'Programs/Benchmarks/OCCT/Installer'
    'Programs/Benchmarks/OCCT/Portable'
    'Programs/BootTools/EasyBCD'
    'Programs/BootTools/EasyBCD/Installer'
    'Programs/BootTools/Rufus'
    'Programs/BootTools/Rufus/Portable'
    'Programs/BootTools/Ventoy'
    'Programs/BootTools/Ventoy/Portable'
    'Programs/Browsers/Brave'
    'Programs/Browsers/Brave/Installer'
    'Programs/Browsers/Chrome'
    'Programs/Browsers/Chrome/Installer'
    'Programs/Browsers/Comet'
    'Programs/Browsers/Comet/Installer'
    'Programs/Browsers/DuckDuckGo'
    'Programs/Browsers/DuckDuckGo/Installer'
    'Programs/Browsers/Edge'
    'Programs/Browsers/Edge/Installer'
    'Programs/Browsers/Firefox'
    'Programs/Browsers/Firefox/Installer'
    'Programs/Browsers/Opera'
    'Programs/Browsers/Opera/Installer'
    'Programs/Browsers/Tor'
    'Programs/Browsers/Tor/Portable'
    'Programs/Browsers/Yandex'
    'Programs/Browsers/Yandex/Installer'
    'Programs/Codecs/K-Lite Codec Pack 2020 Full'
    'Programs/Codecs/K-Lite Codec Pack 2020 Full/Installer'
    'Programs/Codecs/K-Lite Codec Pack 2020 Standard'
    'Programs/Codecs/K-Lite Codec Pack 2020 Standard/Installer'
    'Programs/Communication/Discord'
    'Programs/Communication/Discord/Installer'
    'Programs/Communication/AyuGram'
    'Programs/Communication/AyuGram/Installer'
    'Programs/Communication/Telegram'
    'Programs/Communication/Telegram/Installer'
    'Programs/Communication/Telegram/Portable'
    'Programs/ControllerTools/JoyToKey'
    'Programs/ControllerTools/JoyToKey/Portable'
    'Programs/DesignTools/Color Mania'
    'Programs/DesignTools/Color Mania/Installer'
    'Programs/DesignTools/Color Mania/Portable'
    'Programs/Development/Git For Windows'
    'Programs/Development/Git For Windows/Installer'
    'Programs/Development/Java'
    'Programs/Development/Java/Installer'
    'Programs/Development/MSYS2'
    'Programs/Development/MSYS2/Installer'
    'Programs/Development/Notepad++'
    'Programs/Development/Notepad++/Installer'
    'Programs/Development/PowerShell'
    'Programs/Development/PowerShell/Installer'
    'Programs/Development/PyCharm'
    'Programs/Development/PyCharm/Installer'
    'Programs/Development/Python'
    'Programs/Development/Python/Installer'
    'Programs/Development/VSCode'
    'Programs/Development/VSCode/Installer'
    'Programs/Diagnostics/AIDA64Extreme'
    'Programs/Diagnostics/AIDA64Extreme/Installer'
    'Programs/Diagnostics/AIDA64Extreme/Portable'
    'Programs/Diagnostics/App Crash View'
    'Programs/Diagnostics/App Crash View/Portable'
    'Programs/Diagnostics/Battery Info View'
    'Programs/Diagnostics/Battery Info View/Portable'
    'Programs/Diagnostics/BIOS Beep Codes'
    'Programs/Diagnostics/BIOS Beep Codes/Installer'
    'Programs/Diagnostics/Blue Screen View'
    'Programs/Diagnostics/Blue Screen View/Portable'
    'Programs/Diagnostics/CPU-Z'
    'Programs/Diagnostics/CPU-Z/Installer'
    'Programs/Diagnostics/CPU-Z/Portable'
    'Programs/Diagnostics/GPU-Z'
    'Programs/Diagnostics/GPU-Z/Installer'
    'Programs/Diagnostics/GPU-Z/Portable'
    'Programs/Diagnostics/HWiNFO'
    'Programs/Diagnostics/HWiNFO/Installer'
    'Programs/Diagnostics/HWiNFO/Portable'
    'Programs/Diagnostics/Speccy'
    'Programs/Diagnostics/Speccy/Installer'
    'Programs/Diagnostics/Speccy/Portable'
    'Programs/DiskImages/UltraISO'
    'Programs/DiskImages/UltraISO/Installer'
    'Programs/Documents/Adobe Acrobat Reader DC'
    'Programs/Documents/Adobe Acrobat Reader DC/Installer'
    'Programs/Documents/CoolReader'
    'Programs/Documents/CoolReader/Installer'
    'Programs/Documents/CoolReader/Portable'
    'Programs/Documents/DjVu Reader'
    'Programs/Documents/DjVu Reader/Installer'
    'Programs/Documents/SumatraPDF'
    'Programs/Documents/SumatraPDF/Installer'
    'Programs/Documents/SumatraPDF/Portable'
    'Programs/Documents/WinEdt'
    'Programs/Documents/WinEdt/Installer'
    'Programs/DriverManagement/DDU'
    'Programs/DriverManagement/DDU/Portable'
    'Programs/Emulators/BlueStacks'
    'Programs/Emulators/BlueStacks/Installer'
    'Programs/Emulators/LDPlayer9'
    'Programs/Emulators/LDPlayer9/Installer'
    'Programs/Emulators/LDPlayer10'
    'Programs/Emulators/LDPlayer10/Installer'
    'Programs/Emulators/LDPlayer14'
    'Programs/Emulators/LDPlayer14/Installer'
    'Programs/Emulators/MuMuPlayer'
    'Programs/Emulators/MuMuPlayer/Installer'
    'Programs/FileManagement/Everything'
    'Programs/FileManagement/Everything/Installer'
    'Programs/FileManagement/Everything/Portable'
    'Programs/FileManagement/FolderSizes'
    'Programs/FileManagement/FolderSizes/Installer'
    'Programs/FileManagement/IObit Unlocker'
    'Programs/FileManagement/IObit Unlocker/Installer'
    'Programs/FileManagement/IObit Unlocker/Portable'
    'Programs/FileManagement/MiniBin'
    'Programs/FileManagement/MiniBin/Portable'
    'Programs/FileManagement/TotalCommander'
    'Programs/FileManagement/TotalCommander/Installer'
    'Programs/FileTransfer/FileZilla'
    'Programs/FileTransfer/FileZilla/Installer'
    'Programs/FileTransfer/FileZilla/Portable'
    'Programs/FileTransfer/WinSCP'
    'Programs/FileTransfer/WinSCP/Installer'
    'Programs/FileTransfer/WinSCP/Portable'
    'Programs/Gaming/FACEIT'
    'Programs/Gaming/FACEIT/Installer'
    'Programs/Gaming/ReShade'
    'Programs/Gaming/ReShade/Installer'
    'Programs/Gaming/Roblox'
    'Programs/Gaming/Roblox/Installer'
    'Programs/Gaming/Steam'
    'Programs/Gaming/Steam/Installer'
    'Programs/Gaming/Wand'
    'Programs/Gaming/Wand/Installer'
    'Programs/HardwareControl/GIGABYTE Control Center'
    'Programs/HardwareControl/GIGABYTE Control Center/Installer'
    'Programs/HardwareControl/MSI Afterburner'
    'Programs/HardwareControl/MSI Afterburner/Installer'
    'Programs/HardwareControl/NvidiaProfileInspector'
    'Programs/HardwareControl/NvidiaProfileInspector/Installer'
    'Programs/HardwareControl/NvidiaProfileInspector/Portable'
    'Programs/HardwareControl/OpenRGB'
    'Programs/HardwareControl/OpenRGB/Portable'
    'Programs/HardwareControl/Thunder Master'
    'Programs/HardwareControl/Thunder Master/Installer'
    'Programs/Multimedia/AIMP'
    'Programs/Multimedia/AIMP/Installer'
    'Programs/Multimedia/AIMP/Portable'
    'Programs/Multimedia/Audacity'
    'Programs/Multimedia/Audacity/Installer'
    'Programs/Multimedia/Audacity/Portable'
    'Programs/Multimedia/HandBrake'
    'Programs/Multimedia/HandBrake/Installer'
    'Programs/Multimedia/HandBrake/Portable'
    'Programs/Multimedia/iTunes'
    'Programs/Multimedia/iTunes/Installer'
    'Programs/Multimedia/MPC-HC'
    'Programs/Multimedia/MPC-HC/Installer'
    'Programs/Multimedia/MPC-HC/Portable'
    'Programs/Multimedia/OBS Studio'
    'Programs/Multimedia/OBS Studio/Installer'
    'Programs/Multimedia/OBS Studio/Portable'
    'Programs/Multimedia/Spotify'
    'Programs/Multimedia/Spotify/Installer'
    'Programs/Multimedia/VLC'
    'Programs/Multimedia/VLC/Installer'
    'Programs/Multimedia/VLC/Portable'
    'Programs/Network/Cloudflare WARP'
    'Programs/Network/Cloudflare WARP/Installer'
    'Programs/Network/DNS Jumper'
    'Programs/Network/DNS Jumper/Portable'
    'Programs/Network/Hamachi'
    'Programs/Network/Hamachi/Installer'
    'Programs/Network/Happ'
    'Programs/Network/Happ/Installer'
    'Programs/Network/TgWsProxy'
    'Programs/Network/TgWsProxy/Portable'
    'Programs/NetworkDiagnostics/Nmap'
    'Programs/NetworkDiagnostics/Nmap/Installer'
    'Programs/NetworkDiagnostics/Nmap/Portable'
    'Programs/NetworkDiagnostics/Wireshark'
    'Programs/NetworkDiagnostics/Wireshark/Installer'
    'Programs/NetworkDiagnostics/Wireshark/Portable'
    'Programs/NetworkDiagnostics/WinMTR'
    'Programs/NetworkDiagnostics/WinMTR/Portable'
    'Programs/P2P/qBittorrent'
    'Programs/P2P/qBittorrent/Installer'
    'Programs/P2P/Zona'
    'Programs/P2P/Zona/Installer'
    'Programs/PasswordRecovery/AccentEPR'
    'Programs/PasswordRecovery/AccentEPR/Installer'
    'Programs/PasswordRecovery/AccentOPR'
    'Programs/PasswordRecovery/AccentOPR/Installer'
    'Programs/PasswordRecovery/AccentPDFPasswordRecovery'
    'Programs/PasswordRecovery/AccentPDFPasswordRecovery/Installer'
    'Programs/PasswordRecovery/AccentPPR'
    'Programs/PasswordRecovery/AccentPPR/Installer'
    'Programs/PasswordRecovery/AccentRPR'
    'Programs/PasswordRecovery/AccentRPR/Installer'
    'Programs/PasswordRecovery/AccentWRP'
    'Programs/PasswordRecovery/AccentWRP/Installer'
    'Programs/PasswordRecovery/AccentZPR'
    'Programs/PasswordRecovery/AccentZPR/Installer'
    'Programs/PasswordRecovery/PasscoverySuite'
    'Programs/PasswordRecovery/PasscoverySuite/Installer'
    'Programs/Personalization/SeelenUI'
    'Programs/Personalization/SeelenUI/Installer'
    'Programs/Personalization/StardockFences'
    'Programs/Personalization/StardockFences/Installer'
    'Programs/Personalization/Windhawk'
    'Programs/Personalization/Windhawk/Installer'
    'Programs/Personalization/Windhawk/Portable'
    'Programs/Productivity/Obsidian'
    'Programs/Productivity/Obsidian/Installer'
    'Programs/Productivity/Office Pro Plus 2007'
    'Programs/Productivity/Office Pro Plus 2007/Installer'
    'Programs/Productivity/Office Pro Plus 2016'
    'Programs/Productivity/Office Pro Plus 2016/Installer'
    'Programs/Productivity/Office Pro Plus 2024'
    'Programs/Productivity/Office Pro Plus 2024/Installer'
    'Programs/Recovery/DM Disk Editor'
    'Programs/Recovery/DM Disk Editor/Installer'
    'Programs/Recovery/DM Disk Editor/Portable'
    'Programs/Recovery/Hetman Partition Recovery'
    'Programs/Recovery/Hetman Partition Recovery/Installer'
    'Programs/Recovery/Recuva'
    'Programs/Recovery/Recuva/Installer'
    'Programs/Recovery/Recuva/Portable'
    'Programs/Recovery/Test Disk Photo Rec'
    'Programs/Recovery/Test Disk Photo Rec/Portable'
    'Programs/RemoteAccess/PuTTY'
    'Programs/RemoteAccess/PuTTY/Installer'
    'Programs/RemoteAccess/RustDesk'
    'Programs/RemoteAccess/RustDesk/Installer'
    'Programs/RemoteAccess/StarDesk'
    'Programs/RemoteAccess/StarDesk/Installer'
    'Programs/RemoteAccess/UltraViewer'
    'Programs/RemoteAccess/UltraViewer/Installer'
    'Programs/ScientificSoftware/Maple2021'
    'Programs/ScientificSoftware/Maple2021/Installer'
    'Programs/Security/Malwarebytes'
    'Programs/Security/Malwarebytes/Installer'
    'Programs/Security/DrWeb'
    'Programs/Security/DrWeb/Portable'
    'Programs/SoftwareManagement/Revo Uninstaller Pro'
    'Programs/SoftwareManagement/Revo Uninstaller Pro/Installer'
    'Programs/Storage/CrystalDiskInfo'
    'Programs/Storage/CrystalDiskInfo/Portable'
    'Programs/Storage/CrystalDiskMark'
    'Programs/Storage/CrystalDiskMark/Portable'
    'Programs/Storage/H2testw'
    'Programs/Storage/H2testw/Portable'
    'Programs/Storage/MiniTool Partition Wizard'
    'Programs/Storage/MiniTool Partition Wizard/Installer'
    'Programs/Storage/ValiDrive'
    'Programs/Storage/ValiDrive/Portable'
    'Programs/Storage/Victoria'
    'Programs/Storage/Victoria/Portable'
    'Programs/SystemTools/DISM++'
    'Programs/SystemTools/DISM++/Portable'
    'Programs/SystemTools/MemReduct'
    'Programs/SystemTools/MemReduct/Portable'
    'Programs/SystemTools/SysinternalsSuite'
    'Programs/SystemTools/SysinternalsSuite/Portable'
    'Programs/SystemTools/SystemInformer'
    'Programs/SystemTools/SystemInformer/Portable'
    'Programs/Virtualization/Oracle VirtualBox'
    'Programs/Virtualization/Oracle VirtualBox/Installer'
    'Drivers'
    'Drivers/AMD'
    'Drivers/AMD/Laptop'
    'Drivers/AMD/Desktop'
    'Drivers/NVIDIA'
    'Drivers/NVIDIA/Laptop'
    'Drivers/NVIDIA/Desktop'
    'Runtimes'
    'Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025'
    'Scripts'
)

function Get-TargetRootDefault {
    if (-not [string]::IsNullOrWhiteSpace($PSScriptRoot)) {
        $scriptDrive = [System.IO.Path]::GetPathRoot($PSScriptRoot)
        if (-not [string]::IsNullOrWhiteSpace($scriptDrive)) { return $scriptDrive }
    }
    $cwdDrive = [System.IO.Path]::GetPathRoot((Get-Location).Path)
    if (-not [string]::IsNullOrWhiteSpace($cwdDrive)) { return $cwdDrive }
    throw "Не удалось определить корень диска. Укажите -TargetRoot, например -TargetRoot 'E:\'"
}

function Ensure-StructureAtRoot([string]$Root) {
    $resolved = [System.IO.Path]::GetFullPath($Root)
    if (-not (Test-Path -LiteralPath $resolved -PathType Container)) {
        throw "Корень не найден: $resolved"
    }

    $created = 0
    $existing = 0
    foreach ($rel in $CanonicalFolders) {
        $full = Join-Path $resolved ($rel -replace '/', '\')
        if (Test-Path -LiteralPath $full -PathType Container) {
            $existing++
            continue
        }
        New-Item -ItemType Directory -Path $full -Force | Out-Null
        Write-Host "[CREATE] $rel" -ForegroundColor Green
        $created++
    }

    [pscustomobject]@{
        Root     = $resolved
        Created  = $created
        Existing = $existing
        Total    = $CanonicalFolders.Count
    }
}

$results = @()
if ($ScanAllDrives) {
    $drives = Get-CimInstance Win32_LogicalDisk -ErrorAction SilentlyContinue |
        Where-Object { $_.DriveType -eq 2 -or $_.DriveType -eq 3 } # Removable or Local (includes USB fixed)
    foreach ($d in $drives) {
        $root = $d.DeviceID + '\'
        try {
            $hasPrograms = Test-Path -LiteralPath (Join-Path $root 'Programs') -PathType Container
            $hasPortable = Test-Path -LiteralPath (Join-Path $root 'PortableLauncher') -PathType Container
            if (-not $hasPrograms -and -not $hasPortable) { continue }
            $results += Ensure-StructureAtRoot -Root $root
        }
        catch {
            Write-Host "[SKIP] $root :: $($_.Exception.Message)" -ForegroundColor DarkYellow
        }
    }
}
else {
    if ([string]::IsNullOrWhiteSpace($TargetRoot)) {
        $TargetRoot = Get-TargetRootDefault
    }
    $results += Ensure-StructureAtRoot -Root $TargetRoot
}

Write-Host ""
Write-Host "=== Luma-ToolKit: структура проверена ===" -ForegroundColor Cyan
foreach ($r in $results) {
    Write-Host ("{0}  создано: {1}  уже было: {2}  всего: {3}" -f $r.Root, $r.Created, $r.Existing, $r.Total)
}
Write-Host "Существующие файлы и имена папок не изменялись." -ForegroundColor Gray

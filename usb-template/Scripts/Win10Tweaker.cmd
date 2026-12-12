<# : batch
@echo off
chcp 65001 >nul
fltmc >nul 2>&1 || (powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "try { Start-Process -FilePath '%~f0' -Verb RunAs } catch { Write-Host $_ -ForegroundColor Red; Read-Host 'Enter для выхода' }" & exit /b)
title Win10Tweaker
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$f='%~f0'; try { iex ([IO.File]::ReadAllText($f,[Text.Encoding]::UTF8)) } catch { Write-Host $_ -ForegroundColor Red; Read-Host 'Enter для выхода' }"
exit /b
#>
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'
$Host.UI.RawUI.WindowTitle = 'Win10Tweaker — настройки Windows 10'

$script:BackupDir = Join-Path $env:LOCALAPPDATA 'Win10Tweaker'
$script:BackupPath = Join-Path $script:BackupDir 'backup.json'
$script:AdvancedStatePath = Join-Path $script:BackupDir 'advanced-state.json'
$script:AdvancedState = @{}
if (-not (Test-Path -LiteralPath $script:BackupDir)) {
    New-Item -ItemType Directory -Path $script:BackupDir -Force | Out-Null
}
if (Test-Path -LiteralPath $script:AdvancedStatePath) {
    try {
        $stateObj = Get-Content -LiteralPath $script:AdvancedStatePath -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($prop in $stateObj.PSObject.Properties) { $script:AdvancedState[$prop.Name] = $prop.Value }
    } catch { Write-Host 'Не удалось прочитать advanced-state.json; опасные переключатели будут недоступны.' -ForegroundColor Red; Read-Host 'Enter' | Out-Null; exit 1 }
}
$script:BackupItems = @()
if (Test-Path -LiteralPath $script:BackupPath) {
    try {
        $raw = Get-Content -LiteralPath $script:BackupPath -Raw -Encoding UTF8
        if (-not [string]::IsNullOrWhiteSpace($raw)) { $script:BackupItems = @($raw | ConvertFrom-Json) }
    } catch {
        Write-Host "Не удалось прочитать резервную копию: $script:BackupPath" -ForegroundColor Red
        Write-Host 'Скрипт остановлен, чтобы не перезаписать повреждённый файл.' -ForegroundColor Red
        Read-Host 'Нажмите Enter для выхода' | Out-Null
        exit 1
    }
}

function Save-BackupFile {
    $json = ConvertTo-Json -InputObject @($script:BackupItems) -Depth 8
    [System.IO.File]::WriteAllText($script:BackupPath, $json, (New-Object System.Text.UTF8Encoding($false)))
}

function Save-AdvancedState {
    [System.IO.File]::WriteAllText($script:AdvancedStatePath, (ConvertTo-Json -InputObject $script:AdvancedState -Depth 5), (New-Object System.Text.UTF8Encoding($false)))
}

function Save-AdvancedOriginal {
    param([string]$Name, $Value)
    if (-not $script:AdvancedState.ContainsKey($Name)) {
        $script:AdvancedState[$Name] = $Value
        Save-AdvancedState
    }
}

function Get-TestSigningState {
    try {
        $lines = & bcdedit.exe /enum '{current}' 2>&1
        if ($LASTEXITCODE -ne 0) { return $null }
        return [bool]($lines | Select-String 'testsigning\s+Yes')
    } catch { return $null }
}

function Set-TestSigningState {
    param([bool]$Enabled)
    $state = if ($Enabled) { 'on' } else { 'off' }
    & bcdedit.exe /set testsigning $state
    if ($LASTEXITCODE -ne 0) { throw 'BCDEdit отказал. Secure Boot может блокировать тестовый режим; проверь настройки безопасной загрузки.' }
}

function Get-BcdNoIntegrityState {
    try {
        $lines = & bcdedit.exe /enum '{current}' 2>&1
        if ($LASTEXITCODE -ne 0) { return $null }
        return [bool]($lines | Select-String 'nointegritychecks\s+Yes')
    } catch { return $null }
}

function Set-BcdNoIntegrityState {
    param([bool]$Enabled)
    $state = if ($Enabled) { 'on' } else { 'off' }
    & bcdedit.exe /set nointegritychecks $state
    if ($LASTEXITCODE -ne 0) { throw 'BCDEdit отказал. Secure Boot или конфигурация загрузки могут запрещать изменение.' }
}

function Get-RegValue {
    param([Parameter(Mandatory=$true)][string]$Path, [Parameter(Mandatory=$true)][string]$Name)
    try { return (Get-ItemProperty -LiteralPath $Path -Name $Name -ErrorAction Stop).$Name }
    catch { return $null }
}

function Save-RegOriginal {
    param([string]$Path, [string]$Name)
    $key = $Path + '|' + $Name
    foreach ($item in $script:BackupItems) {
        if (($item.Path + '|' + $item.Name) -ieq $key) { return }
    }
    $exists = $false
    $kind = 'String'
    $value = $null
    try {
        $rk = Get-Item -LiteralPath $Path -ErrorAction Stop
        if ($rk.GetValueNames() -contains $Name) {
            $exists = $true
            $kind = [string]$rk.GetValueKind($Name)
            $value = $rk.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if ($value -is [byte[]]) { $value = [Convert]::ToBase64String($value) }
            elseif ($value -is [string[]]) { $value = @($value) }
        }
    } catch { }
    $script:BackupItems += [pscustomobject]@{ Path=$Path; Name=$Name; Exists=$exists; Kind=$kind; Value=$value }
    Save-BackupFile
}

function Set-RegValue {
    param(
        [Parameter(Mandatory=$true)][string]$Path,
        [Parameter(Mandatory=$true)][string]$Name,
        [Parameter(Mandatory=$true)]$Value,
        [ValidateSet('DWord','String','ExpandString','MultiString','Binary','QWord')][string]$Kind = 'DWord'
    )
    Save-RegOriginal -Path $Path -Name $Name
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -Path $Path -Force | Out-Null }
    New-ItemProperty -LiteralPath $Path -Name $Name -Value $Value -PropertyType $Kind -Force | Out-Null
}

function Restore-OriginalValue {
    param([string]$Path, [string]$Name)
    $key = $Path + '|' + $Name
    $item = $script:BackupItems | Where-Object { (($_.Path + '|' + $_.Name) -ieq $key) } | Select-Object -First 1
    if (-not $item) { return }
    if ($item.Exists) {
        if (-not (Test-Path -LiteralPath $item.Path)) { New-Item -Path $item.Path -Force | Out-Null }
        $kind = [string]$item.Kind
        $value = $item.Value
        switch ($kind) {
            'DWord'       { $value = [int]$value }
            'QWord'       { $value = [long]$value }
            'String'      { $value = [string]$value }
            'ExpandString'{ $value = [string]$value }
            'MultiString' { $value = [string[]]@($value) }
            'Binary'      { $value = [Convert]::FromBase64String([string]$value) }
        }
        if ([string]::IsNullOrEmpty([string]$Name)) {
            $rk = Get-Item -LiteralPath $Path -ErrorAction Stop
            $rk.SetValue('', $value, [Microsoft.Win32.RegistryValueKind]$kind)
        } else {
            New-ItemProperty -LiteralPath $item.Path -Name $item.Name -Value $value -PropertyType $kind -Force | Out-Null
        }
    } else {
        if ([string]::IsNullOrEmpty([string]$Name)) {
            try { (Get-Item -LiteralPath $Path -ErrorAction Stop).DeleteValue('', $false) } catch { }
        } else {
            Remove-ItemProperty -LiteralPath $item.Path -Name $item.Name -Force -ErrorAction SilentlyContinue
        }
    }
}

function Restore-RegOriginalOrRemove {
    param([string]$Path, [string]$Name)
    $key = $Path + '|' + $Name
    $item = $script:BackupItems | Where-Object { (($_.Path + '|' + $_.Name) -ieq $key) } | Select-Object -First 1
    if ($item) { Restore-OriginalValue -Path $Path -Name $Name }
    else { Remove-ItemProperty -LiteralPath $Path -Name $Name -Force -ErrorAction SilentlyContinue }
}

function Restore-RegOriginalOrSet {
    param([string]$Path, [string]$Name, $DefaultValue, [ValidateSet('DWord','String','ExpandString','MultiString','Binary','QWord')][string]$Kind = 'DWord')
    $key = $Path + '|' + $Name
    $item = $script:BackupItems | Where-Object { (($_.Path + '|' + $_.Name) -ieq $key) } | Select-Object -First 1
    if ($item) { Restore-OriginalValue -Path $Path -Name $Name }
    else { Set-RegValue -Path $Path -Name $Name -Value $DefaultValue -Kind $Kind }
}

function Restore-ServiceStartup {
    param([string]$ServiceName, [ValidateSet('Automatic','Manual')][string]$DefaultStartupType = 'Manual')
    $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if (-not $service) { return }
    $path = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
    Restore-OriginalValue -Path $path -Name 'Start'
    $key = $path + '|Start'
    $item = $script:BackupItems | Where-Object { (($_.Path + '|' + $_.Name) -ieq $key) } | Select-Object -First 1
    if (-not $item) {
        Set-Service -Name $ServiceName -StartupType $DefaultStartupType -ErrorAction Stop
        return
    }
    if (-not $item.Exists) { Set-Service -Name $ServiceName -StartupType $DefaultStartupType -ErrorAction Stop; return }
    $start = [int]$item.Value
    $startupType = switch ($start) { 2 { 'Automatic' } 3 { 'Manual' } 4 { 'Disabled' } default { $DefaultStartupType } }
    if ($startupType) { Set-Service -Name $ServiceName -StartupType $startupType -ErrorAction Stop }
}

function Restore-Backup {
    if ($script:BackupItems.Count -eq 0 -and $script:AdvancedState.Count -eq 0) {
        Write-Host 'Резервная копия пока пуста — изменённых настроек нет.' -ForegroundColor Yellow
        return
    }
    Write-Host "Будут восстановлены сохранённые исходные настройки из $script:BackupPath" -ForegroundColor Yellow
    if ((Read-Host 'Продолжить? (Д/н)').Trim().ToLower() -notin @('д','да','y','yes')) { return }
    $errors = 0
    foreach ($item in $script:BackupItems) {
        try { Restore-OriginalValue -Path ([string]$item.Path) -Name ([string]$item.Name) }
        catch {
            $errors++
            Write-Host "Не удалось восстановить $($item.Path) :: $($item.Name) — $($_.Exception.Message)" -ForegroundColor Red
        }
    }
    $serviceItems = @($script:BackupItems | Where-Object { $_.Name -eq 'Start' -and $_.Path -like 'HKLM:\SYSTEM\CurrentControlSet\Services\*' })
    foreach ($serviceItem in $serviceItems) {
        $serviceName = Split-Path -Path $serviceItem.Path -Leaf
        try { Restore-ServiceStartup -ServiceName $serviceName } catch { $errors++; Write-Host "Не удалось восстановить тип запуска ${serviceName}: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($script:AdvancedState.ContainsKey('DefenderRealtimeOriginal')) {
        try {
            Set-MpPreference -DisableRealtimeMonitoring ([bool]$script:AdvancedState['DefenderRealtimeOriginal']) -ErrorAction Stop
            $script:AdvancedState.Remove('DefenderRealtimeOriginal') | Out-Null
            Save-AdvancedState
        } catch { $errors++; Write-Host "Не удалось восстановить настройку Defender: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($script:AdvancedState.ContainsKey('BcdTestSigningOriginal')) {
        try {
            Set-TestSigningState -Enabled ([bool]$script:AdvancedState['BcdTestSigningOriginal'])
            $script:AdvancedState.Remove('BcdTestSigningOriginal') | Out-Null
            Save-AdvancedState
        } catch { $errors++; Write-Host "Не удалось восстановить test-signing: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($script:AdvancedState.ContainsKey('BcdNoIntegrityOriginal')) {
        try {
            Set-BcdNoIntegrityState -Enabled ([bool]$script:AdvancedState['BcdNoIntegrityOriginal'])
            $script:AdvancedState.Remove('BcdNoIntegrityOriginal') | Out-Null
            Save-AdvancedState
        } catch { $errors++; Write-Host "Не удалось восстановить nointegritychecks: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($script:AdvancedState.ContainsKey('PowerSchemeOriginal')) {
        try {
            Set-ActivePowerScheme ([string]$script:AdvancedState['PowerSchemeOriginal'])
            $script:AdvancedState.Remove('PowerSchemeOriginal') | Out-Null
            Save-AdvancedState
        } catch { $errors++; Write-Host "Не удалось восстановить схему питания: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($script:AdvancedState.ContainsKey('HibernateFileExisted')) {
        try {
            $state = if ([bool]$script:AdvancedState['HibernateFileExisted']) { 'on' } else { 'off' }
            & powercfg.exe /hibernate $state
            if ($LASTEXITCODE -ne 0) { throw 'PowerCfg вернул ошибку.' }
            $script:AdvancedState.Remove('HibernateFileExisted') | Out-Null
            Save-AdvancedState
        } catch { $errors++; Write-Host "Не удалось восстановить состояние гибернации: $($_.Exception.Message)" -ForegroundColor Red }
    }
    if ($errors -eq 0) {
        $script:BackupItems = @()
        $script:AdvancedState = @{}
        Save-BackupFile
        Save-AdvancedState
        Write-Host 'Исходные значения восстановлены. Для части настроек может понадобиться выйти из системы или перезагрузить ПК.' -ForegroundColor Green
    } else {
        Write-Host "Восстановление завершено с ошибками ($errors). Файл резервной копии сохранён для повторной попытки." -ForegroundColor Yellow
    }
}

function Test-ServiceDisabled {
    param([string]$ServiceName)
    $service=Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if (-not $service) { return $null }
    return ((Get-RegValue "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" 'Start') -eq 4)
}

function Set-ServiceDisabled {
    param([string]$ServiceName)
    $service=Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if (-not $service) { throw "Служба $ServiceName отсутствует." }
    Set-RegValue "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" 'Start' 4
    if ($service.Status -ne 'Stopped') { Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue }
    Set-Service -Name $ServiceName -StartupType Disabled -ErrorAction Stop
}

function Get-ActivePowerScheme {
    $result=& powercfg.exe /getactivescheme 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось прочитать активную схему питания.' }
    $match=[regex]::Match(($result -join ' '),'[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}')
    if (-not $match.Success) { throw 'Не удалось определить GUID схемы питания.' }
    return $match.Value.ToLowerInvariant()
}

function Set-ActivePowerScheme {
    param([string]$Guid)
    & powercfg.exe /setactive $Guid
    if ($LASTEXITCODE -ne 0) { throw "Не удалось активировать схему питания $Guid." }
}
$Tweaks = @(
    @{
        Name = 'Реклама, подсказки и рекомендации Windows'
        Hint = 'отключает рекламный ID, персонализированные советы и часть предложений в меню Пуск'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo' 'Enabled') -eq 0 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo' 'Enabled' 0
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Privacy' 'TailoredExperiencesWithDiagnosticDataEnabled' 0
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
            foreach ($n in @('SubscribedContent-338388Enabled','SubscribedContent-338389Enabled','SubscribedContent-353698Enabled','SystemPaneSuggestionsEnabled','SilentInstalledAppsEnabled','SoftLandingEnabled')) { Set-RegValue $p $n 0 }
        }
        Off = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo' 'Enabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Privacy' 'TailoredExperiencesWithDiagnosticDataEnabled' 1
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
            foreach ($n in @('SubscribedContent-338388Enabled','SubscribedContent-338389Enabled','SubscribedContent-353698Enabled','SystemPaneSuggestionsEnabled','SilentInstalledAppsEnabled','SoftLandingEnabled')) { Set-RegValue $p $n 1 }
        }
    },
    @{
        Name = 'Раздача обновлений другим ПК'
        Hint = 'запрещает peer-to-peer раздачу обновлений; получение обновлений Windows остаётся включённым'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode' 0 }
        Off = { Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' -Name 'DODownloadMode' -Force -ErrorAction SilentlyContinue }
    },
    @{
        Name = 'Фоновая работа приложений UWP'
        Hint = 'ограничивает фоновые приложения для текущего пользователя; уведомления отдельных приложений могут измениться'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled') -eq 1 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'BackgroundAppGlobalToggle' 0
        }
        Off = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled' 0
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'BackgroundAppGlobalToggle' 1
        }
    },
    @{
        Name = 'Игровая запись Xbox Game Bar / Game DVR'
        Hint = 'выключает фоновую запись и захват клипов; саму Game Bar не удаляет'
        Test = { (Get-RegValue 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled') -eq 0 }
        On = {
            Set-RegValue 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled' 0
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled' 0
        }
        Off = {
            Set-RegValue 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled' 1
        }
    },
    @{
        Name = 'Подсказки Bing в поиске Windows'
        Hint = 'убирает веб-предложения в поиске меню Пуск; локальный поиск остаётся доступен'
        Test = { (Get-RegValue 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' 1 }
        Off = { Remove-ItemProperty -LiteralPath 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' -Name 'DisableSearchBoxSuggestions' -Force -ErrorAction SilentlyContinue }
    },
    @{
        Name = 'Проводник: показывать расширения файлов'
        Hint = 'например, будет видно .txt, .exe и .jpg'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt' 0 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt' 1 }
    },
    @{
        Name = 'Проводник: открывать «Этот компьютер»'
        Hint = 'вместо раздела быстрого доступа'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo' 1 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo' 2 }
    },
    @{
        Name = 'Ускорить открытие меню'
        Hint = 'MenuShowDelay: 400 → 20 мс'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Desktop' 'MenuShowDelay') -eq '20' }
        On = { Set-RegValue 'HKCU:\Control Panel\Desktop' 'MenuShowDelay' '20' 'String' }
        Off = { Set-RegValue 'HKCU:\Control Panel\Desktop' 'MenuShowDelay' '400' 'String' }
    },
    @{
        Name = 'Тёмный режим Windows и приложений'
        Hint = 'переключает штатные темы Windows; может потребоваться перезапуск приложений'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'AppsUseLightTheme') -eq 0 }
        On = {
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
            Set-RegValue $p 'SystemUsesLightTheme' 0
            Set-RegValue $p 'AppsUseLightTheme' 0
        }
        Off = {
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
            Set-RegValue $p 'SystemUsesLightTheme' 1
            Set-RegValue $p 'AppsUseLightTheme' 1
        }
    },
    @{
        Name = 'Отключить анимацию сворачивания окон'
        Hint = 'не меняет драйверы, службы или параметры безопасности'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate') -eq '0' }
        On = { Set-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate' '0' 'String' }
        Off = { Set-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate' '1' 'String' }
    },
    @{
        Name = 'Проводник: показывать скрытые файлы'
        Hint = 'показывает скрытые элементы; защищённые системные файлы не раскрывает'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Hidden') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Hidden' 1 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Hidden' 2 }
    },
    @{
        Name = 'Проводник: скрыть недавние файлы и папки'
        Hint = 'убирает недавнее из быстрого доступа; историю файлов не удаляет'
        Test = {
            ((Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowRecent') -eq 0) -and
            ((Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowFrequent') -eq 0)
        }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowRecent' 0
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowFrequent' 0
        }
        Off = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowRecent' 1
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer' 'ShowFrequent' 1
        }
    },
    @{
        Name = 'Панель задач: отключить «Новости и интересы»'
        Hint = 'скрывает ленту Windows 10; применяется политикой для компьютера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh' 'AllowNewsAndInterests') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh' 'AllowNewsAndInterests' 0 }
        Off = { Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh' -Name 'AllowNewsAndInterests' -Force -ErrorAction SilentlyContinue }
    },
    @{
        Name = 'Отключить потребительские приложения Microsoft'
        Hint = 'уменьшает автоматические рекомендации и установку промо-приложений'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures' 1 }
        Off = { Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' -Name 'DisableWindowsConsumerFeatures' -Force -ErrorAction SilentlyContinue }
    },
    @{
        Name = 'Отключить прозрачность интерфейса'
        Hint = 'может немного снизить графические эффекты; меняет только оформление'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency' 0 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency' 1 }
    },
    @{
        Name = 'Отключить анимацию панели задач'
        Hint = 'выключает анимацию значков и элементов панели задач'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations' 0 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations' 1 }
    },
    @{
        Name = 'Отключить ускорение мыши'
        Hint = 'делает перемещение указателя более предсказуемым; может не подойти всем'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Mouse' 'MouseSpeed') -eq '0' }
        On = {
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseSpeed' '0' 'String'
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseThreshold1' '0' 'String'
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseThreshold2' '0' 'String'
        }
        Off = {
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseSpeed' '1' 'String'
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseThreshold1' '6' 'String'
            Set-RegValue 'HKCU:\Control Panel\Mouse' 'MouseThreshold2' '10' 'String'
        }
    },
    @{
        Name = 'Отключить советы Windows на экране блокировки'
        Hint = 'выключает контент Spotlight-подсказок на экране блокировки'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'RotatingLockScreenEnabled') -eq 0 }
        On = {
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
            Set-RegValue $p 'RotatingLockScreenEnabled' 0
            Set-RegValue $p 'RotatingLockScreenOverlayEnabled' 0
        }
        Off = {
            $p = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
            Set-RegValue $p 'RotatingLockScreenEnabled' 1
            Set-RegValue $p 'RotatingLockScreenOverlayEnabled' 1
        }
    },
    @{
        Name = 'Включить игровой режим Windows'
        Hint = 'штатный Game Mode; не обещает прирост FPS, проверяй на своей системе'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled') -eq 1 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AllowAutoGameMode' 1
        }
        Off = {
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 0
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AllowAutoGameMode' 0
        }
    },
    @{
        Name = 'Минимальный уровень диагностических данных'
        Hint = 'задаёт минимальный поддерживаемый уровень; телеметрию полностью не отключает'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry' 1 }
        Off = { Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' -Name 'AllowTelemetry' -Force -ErrorAction SilentlyContinue }
    },
    @{
        Name = 'Отключить синхронизацию журнала активности'
        Hint = 'ограничивает публикацию и передачу активности между устройствами'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities') -eq 0 }
        On = {
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities' 0
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'UploadUserActivities' 0
        }
        Off = {
            Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' -Name 'PublishUserActivities' -Force -ErrorAction SilentlyContinue
            Remove-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' -Name 'UploadUserActivities' -Force -ErrorAction SilentlyContinue
        }
    },
    @{
        Name = 'Отключить всплывающие уведомления Windows'
        Hint = 'выключает системные toast-уведомления; может скрыть полезные оповещения приложений'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled' 0 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled' 1 }
    },
    @{
        Name = 'Включить Контроль памяти (Storage Sense)'
        Hint = 'включает штатную функцию очистки; сроки удаления файлов можно настроить в Параметрах'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy' '01') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy' '01' 1 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy' '01' 0 }
    },
    @{
        Name = 'Проводник: полный путь в заголовке окна'
        Hint = 'показывает полный путь текущей папки в заголовке Проводника'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState' 'ShowFullPath') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState' 'ShowFullPath' 1 }
        Off = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState' 'ShowFullPath' 0 }
    },
    @{
        Name = 'Ограничить доступ приложений к диагностике'
        Hint = 'запрещает приложениям доступ к диагностическим данным текущего пользователя'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics' 'Value') -eq 'Deny' }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics' 'Value' 'Deny' 'String' }
        Off = { Remove-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics' -Name 'Value' -Force -ErrorAction SilentlyContinue }
    }
    ,@{
        Name = 'Запретить приложениям доступ к местоположению'
        Hint = 'отключает геолокацию для приложений текущего пользователя; может повлиять на карты и погоду'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location' 'Value') -eq 'Deny' }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location' 'Value' 'Deny' 'String' }
        Off = { Restore-RegOriginalOrRemove 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location' 'Value' }
        BulkApply = $false
    },
    @{
        Name = 'Отключить учёт запуска приложений в меню Пуск'
        Hint = 'ограничивает персонализацию списка часто используемых приложений'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackProgs') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackProgs' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackProgs' 1 }
    },
    @{
        Name = 'Game Bar: отключить стартовые подсказки'
        Hint = 'убирает приветственные подсказки Xbox Game Bar'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'ShowStartupPanel') -eq 0 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'ShowStartupPanel' 0
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'GamePanelStartupTipIndex' 3
        }
        Off = {
            Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\GameBar' 'ShowStartupPanel' 1
            Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\GameBar' 'GamePanelStartupTipIndex' 0
        }
    },
    @{
        Name = 'Визуальные эффекты: профиль максимальной производительности'
        Hint = 'отключает часть анимаций и эффектов; внешний вид Windows станет проще'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting') -eq 2 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting' 2 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting' 0 }
    },
    @{
        Name = 'Отключить Aero Peek'
        Hint = 'отключает предпросмотр рабочего стола при наведении на кнопку «Свернуть все окна»'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek' 1 }
    },
    @{
        Name = 'Отключить недавние документы в списках переходов'
        Hint = 'не сохраняет недавно открытые документы в Jump Lists'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackDocs') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackDocs' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackDocs' 1 }
    },
    @{
        Name = 'Проводник: скрыть уведомления поставщиков синхронизации'
        Hint = 'скрывает OneDrive и другие информационные сообщения в Проводнике'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications' 1 }
    },
    @{
        Name = 'Панель задач: скрыть поле поиска'
        Hint = 'скрывает поле поиска; поиск Windows остаётся доступен через Win+S'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' 2 }
    },
    @{
        Name = 'Отключить Search Highlights'
        Hint = 'убирает тематические подсказки в поиске Windows; локальный поиск остаётся доступен'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings' 'IsDynamicSearchBoxEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings' 'IsDynamicSearchBoxEnabled' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings' 'IsDynamicSearchBoxEnabled' 1 }
    },
    @{
        Name = 'Снизить частоту запросов обратной связи'
        Hint = 'ограничивает системные запросы Windows на отправку отзывов'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod' }
    },
    @{
        Name = 'Windows 11: скрыть кнопку Copilot'
        Hint = 'доступно только на Windows 11; скрывает кнопку на панели задач'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowCopilotButton') -eq 0 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Только Windows 11.' }; Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowCopilotButton' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowCopilotButton' 1 }
    },
    @{
        Name = 'Служба SysMain: отключить'
        Hint = 'экспериментально; отключение SysMain не гарантирует ускорения'
        Test = { Test-ServiceDisabled 'SysMain' }
        On = { Set-ServiceDisabled 'SysMain' }
        Off = { Restore-ServiceStartup -ServiceName 'SysMain' -DefaultStartupType 'Automatic' }
        BulkApply = $false
    },
    @{
        Name = 'Служба Windows Search: отключить индексирование'
        Hint = 'уменьшает индексирование, но ухудшает поиск в меню Пуск и Проводнике'
        Test = { Test-ServiceDisabled 'WSearch' }
        On = { Set-ServiceDisabled 'WSearch' }
        Off = { Restore-ServiceStartup -ServiceName 'WSearch' -DefaultStartupType 'Automatic' }
        BulkApply = $false
    },
    @{
        Name = 'DiagTrack: отключить службу телеметрии'
        Hint = 'может ограничить часть диагностики Windows; не отключает обновления'
        Test = { Test-ServiceDisabled 'DiagTrack' }
        On = { Set-ServiceDisabled 'DiagTrack' }
        Off = { Restore-ServiceStartup -ServiceName 'DiagTrack' -DefaultStartupType 'Manual' }
        BulkApply = $false
    },
    @{
        Name = 'Службы Xbox: отключить компоненты Xbox Live'
        Hint = 'может нарушить вход Xbox Live, синхронизацию сохранений и сетевые функции игр'
        Test = {
            $names=@('XblAuthManager','XblGameSave','XboxNetApiSvc')
            $found=@($names | Where-Object { Get-Service -Name $_ -ErrorAction SilentlyContinue })
            if ($found.Count -eq 0) { return $false }
            foreach ($name in $found) { if ((Test-ServiceDisabled $name) -ne $true) { return $false } }
            return $true
        }
        On = { foreach ($name in @('XblAuthManager','XblGameSave','XboxNetApiSvc')) { if (Get-Service -Name $name -ErrorAction SilentlyContinue) { Set-ServiceDisabled $name } } }
        Off = { foreach ($name in @('XblAuthManager','XblGameSave','XboxNetApiSvc')) { Restore-ServiceStartup -ServiceName $name -DefaultStartupType 'Manual' } }
        BulkApply = $false
    },
    @{
        Name = 'План питания: высокая производительность'
        Hint = 'на ноутбуке увеличивает расход энергии; эффект на FPS зависит от системы'
        Test = { (Get-ActivePowerScheme) -eq '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c' }
        On = {
            $current=Get-ActivePowerScheme
            Save-AdvancedOriginal 'PowerSchemeOriginal' $current
            Set-ActivePowerScheme '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'
        }
        Off = {
            if ($script:AdvancedState.ContainsKey('PowerSchemeOriginal')) {
                Set-ActivePowerScheme ([string]$script:AdvancedState['PowerSchemeOriginal'])
                $script:AdvancedState.Remove('PowerSchemeOriginal') | Out-Null
                Save-AdvancedState
            } else { Set-ActivePowerScheme '381b4222-f694-41f0-9685-ff5bb260df2e' }
        }
        BulkApply = $false
    },
    @{
        Name = 'Отключить гибернацию'
        Hint = 'удаляет hiberfil.sys; быстрый запуск также может перестать работать'
        Test = { -not (Test-Path -LiteralPath (Join-Path $env:SystemDrive 'hiberfil.sys')) }
        On = {
            Save-AdvancedOriginal 'HibernateFileExisted' ([bool](Test-Path -LiteralPath (Join-Path $env:SystemDrive 'hiberfil.sys')))
            & powercfg.exe /hibernate off
            if ($LASTEXITCODE -ne 0) { throw 'Не удалось отключить гибернацию.' }
        }
        Off = {
            $wasEnabled = $false
            if ($script:AdvancedState.ContainsKey('HibernateFileExisted')) { $wasEnabled = [bool]$script:AdvancedState['HibernateFileExisted'] }
            $state = if ($wasEnabled) { 'on' } else { 'off' }
            & powercfg.exe /hibernate $state
            if ($LASTEXITCODE -ne 0) { throw 'Не удалось восстановить исходное состояние гибернации.' }
            $script:AdvancedState.Remove('HibernateFileExisted') | Out-Null
            Save-AdvancedState
        }
        BulkApply = $false
    },
    @{
        Name = 'Отключить быстрый запуск Windows'
        Hint = 'может увеличить время загрузки; требует перезагрузки для полного эффекта'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled' 0 }
        Off = { Restore-RegOriginalOrSet 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled' 1 }
        BulkApply = $false
    },
    @{
        Name = 'Сеть: отключить multimedia throttling'
        Hint = 'экспериментальный MMCSS-параметр; сравни результаты до и после, ping может не измениться'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex') -eq -1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex' ([uint32]::MaxValue) }
        Off = { Restore-RegOriginalOrSet 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex' 10 }
        BulkApply = $false
    },
    @{
        Name = 'Сеть: MMCSS SystemResponsiveness = 10'
        Hint = 'меняет резерв CPU для мультимедийных задач; не является прямой настройкой ping'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness') -eq 10 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 10 }
        Off = { Restore-RegOriginalOrSet 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 20 }
        BulkApply = $false
    }
    ,@{
        Name = 'Буфер обмена: отключить историю'
        Confirm = $true
        Hint = 'отключает локальную историю скопированного; текущий буфер продолжит работать'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableClipboardHistory') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableClipboardHistory' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Clipboard' 'EnableClipboardHistory' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Буфер обмена: отключить синхронизацию между устройствами'
        Confirm = $true
        Hint = 'не передаёт элементы буфера обмена через учётную запись Microsoft'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableCloudClipboard') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableCloudClipboard' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Clipboard' 'EnableCloudClipboard' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить подсказки Windows Feedback'
        Confirm = $true
        Hint = 'убирает запросы на отправку отзывов; диагностические журналы не очищает'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'PeriodInNanoSeconds') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'PeriodInNanoSeconds' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKCU:\Software\Microsoft\Siuf\Rules' 'PeriodInNanoSeconds' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Recall (Windows 11, если доступно)'
        Confirm = $true
        Hint = 'политика Windows 11; не удаляет компонент и не затрагивает версии без Recall'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis') -eq 1 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Этот параметр предназначен для Windows 11.' }; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Click to Do (Windows 11, если доступно)'
        Confirm = $true
        Hint = 'политика ИИ-функции Windows 11; действие зависит от редакции и сборки'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo') -eq 1 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Этот параметр предназначен для Windows 11.' }; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить сбор Edge usage data через policy'
        Confirm = $true
        Hint = 'политики Microsoft Edge; применяются при установленном Edge и перезапуске браузера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'MetricsReportingEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'MetricsReportingEnabled' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'MetricsReportingEnabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Edge: отключить фоновые приложения и Startup Boost'
        Confirm = $true
        Hint = 'браузер может запускаться медленнее; политики применяются после перезапуска Edge'
        Test = { ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'BackgroundModeEnabled') -eq 0) -and ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'StartupBoostEnabled') -eq 0) }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'BackgroundModeEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'StartupBoostEnabled' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'BackgroundModeEnabled'; Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'StartupBoostEnabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить сбор usage statistics'
        Confirm = $true
        Hint = 'политика Google Chrome; если браузер установлен, применяется после его перезапуска'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'MetricsReportingEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'MetricsReportingEnabled' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'MetricsReportingEnabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Firefox: отключить telemetry policy'
        Confirm = $true
        Hint = 'политика Mozilla Firefox; применяется при установленном браузере'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' 'DisableTelemetry') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' 'DisableTelemetry' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' 'DisableTelemetry' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить сбор метаданных устройств и автопредложения ПО'
        Confirm = $true
        Hint = 'Windows не будет загружать часть сведений и приложений производителя устройств'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork' }
        BulkApply = $false
    }
    ,@{
        Name = 'Подробный статус входа и завершения работы'
        Confirm = $true
        Hint = 'показывает системные этапы; не ускоряет запуск'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'VerboseStatus') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'VerboseStatus' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'VerboseStatus' }
        BulkApply = $false
    }
    ,@{
        Name = 'Проводник Windows 11: компактный режим'
        Confirm = $true
        Hint = 'уменьшает интервалы между элементами Проводника; Windows 11'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'UseCompactMode') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'UseCompactMode' 1 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'UseCompactMode' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows 11: классическое контекстное меню Проводника'
        Confirm = $true
        Hint = 'возвращает расширенное меню правой кнопки; перезапусти Проводник'
        Test = { $k='HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'; try { (Get-Item -LiteralPath $k -ErrorAction Stop).GetValue('') -eq '' } catch { $false } }
        On = { $k='HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'; if (-not (Test-Path $k)) { New-Item -Path $k -Force | Out-Null }; Save-RegOriginal -Path $k -Name ''; Set-Item -LiteralPath $k -Value '' }
        Off = { Restore-OriginalValue -Path 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32' -Name '' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Snap Layouts при наведении на разворот'
        Confirm = $true
        Hint = 'меняет поведение привязки окон в Windows 11; остальные способы Snap остаются'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'EnableSnapAssistFlyout') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'EnableSnapAssistFlyout' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'EnableSnapAssistFlyout' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить советы и предложения Windows'
        Confirm = $true
        Hint = 'убирает всплывающие советы в Settings и меню Пуск'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'SoftLandingEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'SoftLandingEnabled' 0 }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'SoftLandingEnabled' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить CPU Power Throttling'
        Confirm = $true
        Hint = 'повышает активность фоновых приложений и расход энергии; тепловое ограничение не меняет'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff') -eq 1 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff' }
        BulkApply = $false
    }
    ,@{
        Name = 'Аппаратное планирование GPU (HAGS)'
        Confirm = $true
        Hint = 'Windows 10 2004+ и поддерживаемый GPU; требует перезагрузки, результаты зависят от драйвера'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode') -eq 2 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 19041) { throw 'Требуется Windows 10 версии 2004 или новее.' }; Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' 2 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Отключить MPO (Multi-Plane Overlay)'
        Confirm = $true
        Hint = 'диагностический обход мерцания/подёргивания на отдельных GPU; требует перезагрузки'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode') -eq 5 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode' 5 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode' }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'MMCSS: SystemResponsiveness = 0 (экспериментально)'
        Confirm = $true
        Hint = 'Microsoft округляет значения ниже 10 до 20; возможный эффект может быть малым'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 0 }
        Off = { Restore-RegOriginalOrSet 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 20 }
        BulkApply = $false
    }
    ,@{
        Name = 'Показать значок NumLock при входе'
        Confirm = $true
        Hint = 'начальное состояние клавиатуры; фактический эффект зависит от настроек профиля и устройства'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Keyboard' 'InitialKeyboardIndicators') -eq '2' }
        On = { Set-RegValue 'HKCU:\Control Panel\Keyboard' 'InitialKeyboardIndicators' '2' 'String' }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Control Panel\Keyboard' 'InitialKeyboardIndicators' '0' 'String' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить горячие клавиши специальных возможностей'
        Confirm = $true
        Hint = 'убирает всплывающие диалоги Sticky/Filter/Toggle Keys; доступность функций можно вернуть в Settings'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags') -eq '506' }
        On = { Set-RegValue 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags' '506' 'String'; Set-RegValue 'HKCU:\Control Panel\Accessibility\Keyboard Response' 'Flags' '122' 'String'; Set-RegValue 'HKCU:\Control Panel\Accessibility\ToggleKeys' 'Flags' '58' 'String' }
        Off = { Restore-RegOriginalOrSet 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags' '510' 'String'; Restore-RegOriginalOrSet 'HKCU:\Control Panel\Accessibility\Keyboard Response' 'Flags' '126' 'String'; Restore-RegOriginalOrSet 'HKCU:\Control Panel\Accessibility\ToggleKeys' 'Flags' '62' 'String' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу Insider Service (wisvc)'
        Confirm = $true
        Hint = 'только если устройство не участвует в Windows Insider; может влиять на получение сборок'
        Test = { Test-ServiceDisabled 'wisvc' }
        On = { Set-ServiceDisabled 'wisvc' }
        Off = { Restore-ServiceStartup -ServiceName 'wisvc' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу Fax'
        Confirm = $true
        Hint = 'отключай только если факс-модем/факс-службы не используются'
        Test = { Test-ServiceDisabled 'Fax' }
        On = { Set-ServiceDisabled 'Fax' }
        Off = { Restore-ServiceStartup -ServiceName 'Fax' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу карт MapsBroker'
        Confirm = $true
        Hint = 'отключает синхронизацию офлайн-карт; влияет на приложения, использующие карты офлайн'
        Test = { Test-ServiceDisabled 'MapsBroker' }
        On = { Set-ServiceDisabled 'MapsBroker' }
        Off = { Restore-ServiceStartup -ServiceName 'MapsBroker' -DefaultStartupType 'Automatic' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Delivery Optimization P2P service'
        Confirm = $true
        Hint = 'служба DoSvc управляет оптимизацией доставки; выключение может менять загрузку обновлений'
        Test = { Test-ServiceDisabled 'DoSvc' }
        On = { Set-ServiceDisabled 'DoSvc' }
        Off = { Restore-ServiceStartup -ServiceName 'DoSvc' -DefaultStartupType 'Automatic' }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Включить длинные пути Win32'
        Confirm = $true
        Hint = 'разрешает приложениям, поддерживающим long paths, открывать пути длиннее MAX_PATH'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled') -eq 1 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled' 1 }
        Off = { Restore-RegOriginalOrSet 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled' 0 }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Показать подробный фон входа в Windows'
        Confirm = $true
        Hint = 'отключает размытие фонового изображения экрана входа; Windows 10/11'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon' }
        BulkApply = $false
    }
    ,@{
        Name = 'Edge: отключить предзагрузку страниц'
        Confirm = $true
        Hint = 'может экономить память/трафик, но ссылки открываются медленнее; перезапусти Edge'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'NetworkPredictionOptions') -eq 2 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'NetworkPredictionOptions' 2 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'NetworkPredictionOptions' }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить фоновые приложения'
        Confirm = $true
        Hint = 'Chrome полностью завершается после закрытия окон; политика применяется после перезапуска'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'BackgroundModeEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'BackgroundModeEnabled' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'BackgroundModeEnabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить предварительную загрузку страниц'
        Confirm = $true
        Hint = 'экономит трафик/память; может замедлить переход по ссылкам; перезапусти Chrome'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'NetworkPredictionOptions') -eq 2 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'NetworkPredictionOptions' 2 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'NetworkPredictionOptions' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить аналитику Edge Discover/Copilot'
        Confirm = $true
        Hint = 'снижает сбор контекста страницы Edge; настройки policy зависят от версии браузера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'HubsSidebarEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'HubsSidebarEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'DiscoverPageContextEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'EdgeCopilotEnabled' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'HubsSidebarEnabled'; Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'DiscoverPageContextEnabled'; Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'EdgeCopilotEnabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Скрыть кнопку Chat на панели задач (Windows 10/11 build dependent)'
        Confirm = $true
        Hint = 'отключает только элемент UI; параметры политики могут не поддерживаться некоторыми сборками'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat' 'ChatIcon') -eq 3 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat' 'ChatIcon' 3 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat' 'ChatIcon' }
        BulkApply = $false
    }

    ,@{
        Name = 'Отключить dmwappushservice (WAP Push)'
        Confirm = $true
        Hint = 'Отключает WAP Push Routing; обычным домашним ПК обычно не нужен.'
        Test = { Test-ServiceDisabled 'dmwappushservice' }
        On = { Set-ServiceDisabled 'dmwappushservice' }
        Off = { Restore-ServiceStartup -ServiceName 'dmwappushservice' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить DPS (Diagnostic Policy Service)'
        Confirm = $true
        Hint = 'Уменьшает часть диагностических средств Windows; может усложнить автоматическое устранение неполадок.'
        Test = { Test-ServiceDisabled 'DPS' }
        On = { Set-ServiceDisabled 'DPS' }
        Off = { Restore-ServiceStartup -ServiceName 'DPS' -DefaultStartupType 'Automatic' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить WdiServiceHost'
        Confirm = $true
        Hint = 'Останавливает хост диагностических служб Windows.'
        Test = { Test-ServiceDisabled 'WdiServiceHost' }
        On = { Set-ServiceDisabled 'WdiServiceHost' }
        Off = { Restore-ServiceStartup -ServiceName 'WdiServiceHost' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить WdiSystemHost'
        Confirm = $true
        Hint = 'Останавливает системный хост диагностики Windows.'
        Test = { Test-ServiceDisabled 'WdiSystemHost' }
        On = { Set-ServiceDisabled 'WdiSystemHost' }
        Off = { Restore-ServiceStartup -ServiceName 'WdiSystemHost' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить PcaSvc (Program Compatibility Assistant)'
        Confirm = $true
        Hint = 'Может мешать подсказкам/исправлениям совместимости старых программ.'
        Test = { Test-ServiceDisabled 'PcaSvc' }
        On = { Set-ServiceDisabled 'PcaSvc' }
        Off = { Restore-ServiceStartup -ServiceName 'PcaSvc' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить PrintNotify'
        Confirm = $true
        Hint = 'Только уведомления принтера; печать обычно остаётся доступна.'
        Test = { Test-ServiceDisabled 'PrintNotify' }
        On = { Set-ServiceDisabled 'PrintNotify' }
        Off = { Restore-ServiceStartup -ServiceName 'PrintNotify' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить TabletInputService'
        Confirm = $true
        Hint = 'Может отключить экранную клавиатуру и рукописный ввод на сенсорных устройствах.'
        Test = { Test-ServiceDisabled 'TabletInputService' }
        On = { Set-ServiceDisabled 'TabletInputService' }
        Off = { Restore-ServiceStartup -ServiceName 'TabletInputService' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить QWAVE'
        Confirm = $true
        Hint = 'Может повлиять на QoS для потокового аудио/видео в сети.'
        Test = { Test-ServiceDisabled 'QWAVE' }
        On = { Set-ServiceDisabled 'QWAVE' }
        Off = { Restore-ServiceStartup -ServiceName 'QWAVE' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить SharedAccess (Internet Connection Sharing)'
        Confirm = $true
        Hint = 'Отключает общий доступ к Интернету и связанные функции точки доступа Windows.'
        Test = { Test-ServiceDisabled 'SharedAccess' }
        On = { Set-ServiceDisabled 'SharedAccess' }
        Off = { Restore-ServiceStartup -ServiceName 'SharedAccess' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить SSDPSRV (SSDP Discovery)'
        Confirm = $true
        Hint = 'Отключает обнаружение UPnP-устройств в локальной сети.'
        Test = { Test-ServiceDisabled 'SSDPSRV' }
        On = { Set-ServiceDisabled 'SSDPSRV' }
        Off = { Restore-ServiceStartup -ServiceName 'SSDPSRV' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить upnphost (UPnP Device Host)'
        Confirm = $true
        Hint = 'Отключает управление UPnP-устройствами; может повлиять на обнаружение устройств.'
        Test = { Test-ServiceDisabled 'upnphost' }
        On = { Set-ServiceDisabled 'upnphost' }
        Off = { Restore-ServiceStartup -ServiceName 'upnphost' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Bluetooth Support Service'
        Confirm = $true
        Hint = 'Отключай только если Bluetooth-устройства не используются.'
        Test = { Test-ServiceDisabled 'bthserv' }
        On = { Set-ServiceDisabled 'bthserv' }
        Off = { Restore-ServiceStartup -ServiceName 'bthserv' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Bluetooth Audio Gateway'
        Confirm = $true
        Hint = 'Может нарушить работу Bluetooth-гарнитур и hands-free аудио.'
        Test = { Test-ServiceDisabled 'BTAGService' }
        On = { Set-ServiceDisabled 'BTAGService' }
        Off = { Restore-ServiceStartup -ServiceName 'BTAGService' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить XboxGipSvc'
        Confirm = $true
        Hint = 'Может нарушить поддержку контроллеров Xbox и игровых аксессуаров.'
        Test = { Test-ServiceDisabled 'XboxGipSvc' }
        On = { Set-ServiceDisabled 'XboxGipSvc' }
        Off = { Restore-ServiceStartup -ServiceName 'XboxGipSvc' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить NVIDIA Telemetry Container'
        Confirm = $true
        Hint = 'NVIDIA only; отключение может повлиять на телеметрию/обновление драйвера.'
        Test = { Test-ServiceDisabled 'NvTelemetryContainer' }
        On = { Set-ServiceDisabled 'NvTelemetryContainer' }
        Off = { Restore-ServiceStartup -ServiceName 'NvTelemetryContainer' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Error Reporting service'
        Confirm = $true
        Hint = 'Отключает отправку диагностических crash reports; сбор локальных данных может измениться.'
        Test = { Test-ServiceDisabled 'WerSvc' }
        On = { Set-ServiceDisabled 'WerSvc' }
        Off = { Restore-ServiceStartup -ServiceName 'WerSvc' -DefaultStartupType 'Manual' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Error Reporting через policy'
        Confirm = $true
        Hint = 'Останавливает отправку error reports по policy; локальные события могут сохраниться.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled' }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows Update: не получать драйверы вместе с quality updates'
        Confirm = $true
        Hint = 'Обновления Windows остаются включены; драйверы нужно обновлять отдельно.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate' }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows Update: не перезагружать автоматически при входе пользователя'
        Confirm = $true
        Hint = 'Policy может игнорироваться отдельными версиями; Active Hours остаётся штатным способом.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers' }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows 11: отключить Widgets policy'
        Confirm = $true
        Hint = 'Скрывает/ограничивает Widgets на поддерживаемых редакциях и сборках Windows 11.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить экран блокировки policy'
        Confirm = $true
        Hint = 'На части редакций Windows 10/11 policy может игнорироваться.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen' 1 }
        Off = { Restore-RegOriginalOrRemove 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen' }
        BulkApply = $false
    }
)

$ExperimentalTweaks = @(
    @{
        Name = 'Microsoft Defender: отключить защиту в реальном времени'
        Hint = 'Tamper Protection может блокировать настройку; проверяй фактический статус в [D]'
        Test = {
            $pref = $null; try { $pref = Get-MpPreference -ErrorAction Stop } catch { }
            (($pref -and $pref.DisableRealtimeMonitoring) -or
             ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection' 'DisableRealtimeMonitoring') -eq 1))
        }
        On = {
            $pref = Get-MpPreference -ErrorAction Stop
            Save-AdvancedOriginal 'DefenderRealtimeOriginal' ([bool]$pref.DisableRealtimeMonitoring)
            Set-MpPreference -DisableRealtimeMonitoring $true -ErrorAction Stop
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender' 'DisableAntiSpyware' 1
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection' 'DisableRealtimeMonitoring' 1
        }
        Off = {
            $original = $false
            if ($script:AdvancedState.ContainsKey('DefenderRealtimeOriginal')) { $original = [bool]$script:AdvancedState['DefenderRealtimeOriginal'] }
            Set-MpPreference -DisableRealtimeMonitoring $original -ErrorAction Stop
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender' 'DisableAntiSpyware'
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection' 'DisableRealtimeMonitoring'
        }
        Restart = $false
    },
    @{
        Name = 'SmartScreen: отключить проверки Windows и Edge'
        Hint = 'ослабляет защиту от скачанных вредоносных файлов и сайтов'
        Test = {
            ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen') -eq 0) -or
            ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'SmartScreenEnabled') -eq 0)
        }
        On = {
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen' 0
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'SmartScreenEnabled' 0
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'SmartScreenPuaEnabled' 0
            Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled' 'Off' 'String'
        }
        Off = {
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen'
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'SmartScreenEnabled'
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'SmartScreenPuaEnabled'
            Restore-OriginalValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled'
        }
        Restart = $false
    },
    @{
        Name = 'UAC: отключить контроль учётных записей'
        Hint = 'снижает защиту от несанкционированных изменений; требуется перезагрузка'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA' 0 }
        Off = { Restore-OriginalValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA' }
        Restart = $true
    },
    @{
        Name = 'System Restore: отключить защиту и создание точек'
        Hint = 'не удаляет уже созданные точки, но отключает System Restore; требуется перезагрузка'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableSR') -eq 1 }
        On = {
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableSR' 1
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableConfig' 1
        }
        Off = {
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableSR'
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableConfig'
        }
        Restart = $true
    },
    @{
        Name = 'Windows Update: блокировать автообновления и службы'
        Hint = 'может оставить систему без обновлений безопасности; Windows может восстановить службы'
        Test = {
            ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate') -eq 1) -or
            ((Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Services\wuauserv' 'Start') -eq 4)
        }
        On = {
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate' 1
            foreach ($svc in @('wuauserv','UsoSvc','WaaSMedicSvc')) {
                try {
                    Set-RegValue "HKLM:\SYSTEM\CurrentControlSet\Services\$svc" 'Start' 4
                    Stop-Service -Name $svc -Force -ErrorAction SilentlyContinue
                    Set-Service -Name $svc -StartupType Disabled -ErrorAction Stop
                } catch { Write-Host "Не удалось полностью отключить ${svc}: $($_.Exception.Message)" -ForegroundColor Yellow }
            }
        }
        Off = {
            Restore-OriginalValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate'
            foreach ($svc in @('wuauserv','UsoSvc','WaaSMedicSvc')) {
                try { Restore-ServiceStartup -ServiceName $svc } catch { Write-Host "Не удалось восстановить ${svc}: $($_.Exception.Message)" -ForegroundColor Yellow }
            }
        }
        Restart = $true
    },
    @{
        Name = 'Отключить проверку целостности подписей драйверов (BCDEdit)'
        Hint = 'сильно ослабляет защиту ядра; Secure Boot может блокировать; подписи приложений не отключает'
        Test = { (Get-BcdNoIntegrityState) -eq $true }
        On = {
            $current = Get-BcdNoIntegrityState
            if ($null -eq $current) { throw 'Не удалось прочитать BCD.' }
            Save-AdvancedOriginal 'BcdNoIntegrityOriginal' ([bool]$current)
            Set-BcdNoIntegrityState -Enabled $true
        }
        Off = {
            $original = $false
            if ($script:AdvancedState.ContainsKey('BcdNoIntegrityOriginal')) { $original = [bool]$script:AdvancedState['BcdNoIntegrityOriginal'] }
            Set-BcdNoIntegrityState -Enabled $original
        }
        Restart = $true
    },
    @{
        Name = 'Тестовый режим подписи драйверов (не отключает все подписи)'
        Hint = 'разрешает тестовые подписи; не отменяет проверку подписей приложений; Secure Boot может блокировать'
        Test = { (Get-TestSigningState) -eq $true }
        On = {
            $current = Get-TestSigningState
            if ($null -eq $current) { throw 'Не удалось прочитать BCD.' }
            Save-AdvancedOriginal 'BcdTestSigningOriginal' ([bool]$current)
            Set-TestSigningState -Enabled $true
        }
        Off = {
            $original = $false
            if ($script:AdvancedState.ContainsKey('BcdTestSigningOriginal')) { $original = [bool]$script:AdvancedState['BcdTestSigningOriginal'] }
            Set-TestSigningState -Enabled $original
        }
        Restart = $true
    }
)

function Invoke-ExperimentalMenu {
    while ($true) {
        Clear-Host
Write-Host '  ЭКСПЕРИМЕНТАЛЬНЫЕ НАСТРОЙКИ БЕЗОПАСНОСТИ' -ForegroundColor Red
        Write-Host '  Создай резервную копию перед изменениями. Эти пункты НЕ входят в [A] и требуют подтверждения.' -ForegroundColor Yellow
        Write-Host '  [R] восстанавливает реестр и сохранённые состояния Defender/BCD, где это возможно.' -ForegroundColor DarkGray
        Write-Host ''
        for ($i = 0; $i -lt $ExperimentalTweaks.Count; $i++) {
            $t = $ExperimentalTweaks[$i]
            $on = $false
            try { $on = [bool](& $t.Test) } catch { }
            $state = if ($on) { 'ВКЛ' } else { 'ВЫКЛ' }
            $color = if ($on) { 'Red' } else { 'Green' }
            Write-Host ('  [{0}] [{1}] {2}' -f ($i + 1), $state, $t.Name) -ForegroundColor $color
            Write-Host ('      ' + $t.Hint) -ForegroundColor DarkGray
        }
        Write-Host ''
        Write-Host '  Выбор номера переключает один пункт; массового применения здесь нет.' -ForegroundColor Yellow
        Write-Host '  [Q] Назад' -ForegroundColor DarkGray
        $choice = (Read-Host '  Выбор').Trim().ToUpperInvariant()
        if ($choice -in @('Q','Й')) { return }
        if ($choice -match '^\d+$' -and [int]$choice -ge 1 -and [int]$choice -le $ExperimentalTweaks.Count) {
            $t = $ExperimentalTweaks[[int]$choice - 1]
            $isOn = $false
            try { $isOn = [bool](& $t.Test) } catch { }
            Write-Host ''
            if ($isOn) { Write-Host "Будет восстановлено: $($t.Name)" -ForegroundColor Yellow }
            else { Write-Host "Будет применено: $($t.Name)" -ForegroundColor Red }
            if ((Read-Host 'Продолжить? (Д/н)').Trim().ToLowerInvariant() -notin @('д','да','y','yes')) { continue }
            try {
                if ($isOn) { & $t.Off } else { & $t.On }
                Write-Host 'Команда выполнена. Windows может ограничить её Tamper Protection, Secure Boot или служебными политиками.' -ForegroundColor Green
                if ($t.Restart) { Write-Host 'Для полного применения потребуется перезагрузка Windows.' -ForegroundColor Yellow }
            } catch {
                Write-Host "Не удалось применить: $($_.Exception.Message)" -ForegroundColor Red
                Write-Host 'Возможные причины: Tamper Protection, Secure Boot или защищённая служба.' -ForegroundColor DarkGray
            }
            Read-Host 'Enter — назад в экспериментальное меню' | Out-Null
        }
    }
}

$Categories = @(
    @{ Name='Приватность и приложения'; Hint='реклама, разрешения, фоновые приложения, диагностика и активность'; Indexes=@(0,2,4,17,19,20,21,24,25,26) },
    @{ Name='Игры и производительность'; Hint='Game Mode, Game DVR, визуальные эффекты, мышь и Game Bar'; Indexes=@(3,9,14,15,16,18,22,27,28,29) },
    @{ Name='Проводник и интерфейс'; Hint='расширения, скрытые и недавние файлы, поиск, панель задач и темы'; Indexes=@(5,6,7,8,10,11,23,30,31,32) },
    @{ Name='Windows и рекомендации'; Hint='обновления, виджеты, Copilot, предложения, поиск и отзывы'; Indexes=@(1,12,13,33,34,35) },
    @{ Name='Защита и восстановление'; Hint='Defender, SmartScreen, UAC, System Restore, Windows Update и подписи драйверов'; Experimental=$true },
    @{ Name='Службы и компоненты'; Hint='SysMain, Windows Search, телеметрия и службы Xbox'; Indexes=@(36,37,38,39) },
    @{ Name='Питание и накопители'; Hint='схемы питания, гибернация и быстрый запуск'; Indexes=@(40,41,42) },
    @{ Name='Сеть и задержка'; Hint='MMCSS-параметры для сравнительного тестирования; снижение ping не гарантируется'; Indexes=@(43,44) },
    @{ Name='Каталог QwikTwik: приватность и приложения'; Hint='буфер обмена, AI-функции, браузерные политики, метаданные и службы'; Indexes=@(45..55) },
    @{ Name='Каталог QwikTwik: производительность и интерфейс'; Hint='CPU/GPU scheduling, поведение Проводника, горячие клавиши и дополнительные параметры'; Indexes=@(56..76) },
    @{ Name='Каталог QwikTwik: дополнительные службы'; Hint='службы Windows и производителей; каждый пункт отключается отдельно и требует подтверждения'; Indexes=@(77..97) }
)
function Show-Menu {
    Clear-Host
    Write-Host ''
    Write-Host '  ╭──────────────────────────────────────────────────────────────╮' -ForegroundColor Cyan
    Write-Host '  │  WIN10 TWEAKER                 НАСТРОЙКИ И ДИАГНОСТИКА       │' -ForegroundColor Cyan
    Write-Host '  │  Разделы · обратимые изменения · ручная проверка             │' -ForegroundColor DarkCyan
    Write-Host '  ╰──────────────────────────────────────────────────────────────╯' -ForegroundColor Cyan
    Write-Host ''
    Write-Host '  РАЗДЕЛЫ ТВИКОВ' -ForegroundColor White
    Write-Host '  ────────────────────────────────────────────────────────────────' -ForegroundColor DarkGray
    for ($i = 0; $i -lt $Categories.Count; $i++) {
        $cat = $Categories[$i]
        $count = if ($cat.Experimental) { $ExperimentalTweaks.Count } else { $cat.Indexes.Count }
        Write-Host ('  [{0}] {1}  ·  {2} настроек' -f ($i + 1), $cat.Name, $count) -ForegroundColor Cyan
        Write-Host ('      ' + $cat.Hint) -ForegroundColor DarkGray
    }
    Write-Host ''
    Write-Host '  ДЕЙСТВИЯ' -ForegroundColor White
    Write-Host '  [A] Применить все обычные твики' -ForegroundColor Yellow
    Write-Host '  [S] Применить рекомендуемый профиль' -ForegroundColor Green
    Write-Host '  [O] Открыть разделы Параметров Windows' -ForegroundColor Cyan
    Write-Host '  [D] Диагностика: защита, TPM, диски, TRIM, DISM/SFC' -ForegroundColor Cyan
    Write-Host '  [N] Сеть: адаптеры и драйверы' -ForegroundColor Cyan
    Write-Host '  [P] Создать точку восстановления' -ForegroundColor Cyan
    Write-Host '  [R] Восстановить исходные значения' -ForegroundColor Yellow
    Write-Host '  [Q] Выход' -ForegroundColor DarkGray
    Write-Host ''
    Write-Host '  Все обычные настройки сохраняются в резервной копии.' -ForegroundColor DarkGray
    Write-Host ('  Файл резервной копии: ' + $script:BackupPath) -ForegroundColor DarkGray
    Write-Host ''
}

function Invoke-CategoryMenu {
    param([int]$CategoryIndex)
    $category = $Categories[$CategoryIndex]
    if ($category.Experimental) { Invoke-ExperimentalMenu; return }
    while ($true) {
        Clear-Host
        Write-Host ''
        Write-Host ('  ' + $category.Name.ToUpperInvariant()) -ForegroundColor Cyan
        Write-Host ('  ' + $category.Hint) -ForegroundColor DarkGray
        Write-Host '  ────────────────────────────────────────────────────────────────' -ForegroundColor DarkGray
        for ($i = 0; $i -lt $category.Indexes.Count; $i++) {
            $tweakIndex = [int]$category.Indexes[$i]
            $t = $Tweaks[$tweakIndex]
            $testState = $null
            try { $testState = & $t.Test } catch { }
            Write-Host ('  [{0}] ' -f ($i + 1)) -ForegroundColor White -NoNewline
            if ($null -eq $testState) {
                Write-Host ' Н/Д ' -BackgroundColor DarkGray -ForegroundColor White -NoNewline
                Write-Host ('  ' + $t.Name) -ForegroundColor DarkGray
                Write-Host ('      ' + $t.Hint) -ForegroundColor DarkGray
                continue
            }
            $on = [bool]$testState
            if ($on) {
                Write-Host ' ВКЛ ' -BackgroundColor DarkGreen -ForegroundColor White -NoNewline
                $nameColor = 'Green'
            } else {
                Write-Host ' ВЫКЛ ' -BackgroundColor DarkRed -ForegroundColor White -NoNewline
                $nameColor = 'Gray'
            }
            Write-Host ('  ' + $t.Name) -ForegroundColor $nameColor
            Write-Host ('      ' + $t.Hint) -ForegroundColor DarkGray
        }
        Write-Host ''
        Write-Host '  Выбери номер для переключения. [B] Назад' -ForegroundColor DarkGray
        $choice = (Read-Host '  Твик').Trim().ToUpperInvariant()
        if ($choice -in @('B','Б','Q','Й','0')) { return }
        if ($choice -match '^\d+$' -and [int]$choice -ge 1 -and [int]$choice -le $category.Indexes.Count) {
            Invoke-Tweak ([int]$category.Indexes[[int]$choice - 1])
        }
    }
}
function Invoke-Tweak {
    param([int]$Index)
    $t = $Tweaks[$Index]
    $testState = $null
    try { $testState = & $t.Test } catch { }
    if ($null -eq $testState) {
        Write-Host "`nЭтот пункт недоступен в текущей версии Windows или состояние не удалось проверить." -ForegroundColor Yellow
        Read-Host 'Enter — назад в меню' | Out-Null
        return
    }
    $isOn = [bool]$testState
    if ($t.Confirm -and ((Read-Host "Будет $(if ($isOn) {'восстановлено'} else {'применено'}): $($t.Name). Продолжить? (Д/н)").Trim().ToLowerInvariant() -notin @('д','да','y','yes'))) { return }
    try {
        if ($isOn) { & $t.Off; Write-Host "`nОтключено: $($t.Name)" -ForegroundColor Green }
        else { & $t.On; Write-Host "`nВключено: $($t.Name)" -ForegroundColor Green }
        if ($t.Restart) { Write-Host 'Для полного применения потребуется перезагрузка Windows.' -ForegroundColor Yellow }
        else { Write-Host 'Если изменение не отобразилось сразу, перезапустите Проводник или выйдите из системы.' -ForegroundColor DarkGray }
    } catch {
        Write-Host "`nОшибка: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host 'Часть значений могла примениться; пункт [R] восстановит сохранённые значения.' -ForegroundColor Yellow
    }
    Read-Host 'Enter — назад в меню' | Out-Null
}

function Invoke-ApplyAll {
    Write-Host ''
    Write-Host 'Будут включены обычные твики; опасные настройки категории [5] не затрагиваются.' -ForegroundColor Yellow
    Write-Host 'Это также изменит некоторые предпочтения:' -ForegroundColor Yellow
    Write-Host 'тёмная тема, показ скрытых файлов, отключение уведомлений/ускорения мыши,' -ForegroundColor Yellow
    Write-Host 'скрытие недавних файлов, включение Контроля памяти и игрового режима.' -ForegroundColor Yellow
    Write-Host 'Defender, UAC, SmartScreen, брандмауэр, IPv6 и Windows Update не отключаются.' -ForegroundColor Green
    Write-Host 'Параметры можно переключать по одному; исходные значения сохранены для [R].' -ForegroundColor DarkGray
    if ((Read-Host 'Для подтверждения введи ВСЕ').Trim().ToUpperInvariant() -ne 'ВСЕ') { return }
    $applied = 0
    $already = 0
    $failed = 0
    $skipped = 0
    foreach ($t in $Tweaks) {
        try {
            if ($t.BulkApply -eq $false) { $skipped++; continue }
            if ([bool](& $t.Test)) { $already++; continue }
            & $t.On
            $applied++
        } catch {
            $failed++
            Write-Host "Ошибка — $($t.Name): $($_.Exception.Message)" -ForegroundColor Red
        }
    }
    Write-Host "`nГотово. Включено: $applied; уже включено: $already; пропущено: $skipped; ошибок: $failed." -ForegroundColor Green
    Read-Host 'Enter — назад в меню' | Out-Null
}

function Invoke-QuickSettings {
    $pages = @(
        @{ Name='Автозагрузка приложений'; Target='ms-settings:startupapps' },
        @{ Name='Память / Контроль памяти'; Target='ms-settings:storage' },
        @{ Name='Уведомления'; Target='ms-settings:notifications' },
        @{ Name='Игровой режим'; Target='ms-settings:gaming-gamemode' },
        @{ Name='Игровые записи'; Target='ms-settings:gaming-captures' },
        @{ Name='Графика и выбор GPU для приложений'; Target='ms-settings:display-advancedgraphics' },
        @{ Name='Частота обновления дисплея'; Target='ms-settings:display-advanced' },
        @{ Name='Конфиденциальность: общие параметры'; Target='ms-settings:privacy-general' },
        @{ Name='Разрешения: расположение'; Target='ms-settings:privacy-location' },
        @{ Name='Разрешения: камера'; Target='ms-settings:privacy-webcam' },
        @{ Name='Разрешения: микрофон'; Target='ms-settings:privacy-microphone' },
        @{ Name='Разрешения: контакты'; Target='ms-settings:privacy-contacts' },
        @{ Name='Диагностика и отзывы'; Target='ms-settings:privacy-feedback' },
        @{ Name='Сеть и Интернет'; Target='ms-settings:network-status' },
        @{ Name='Безопасность Windows'; Target='ms-settings:windowsdefender' },
        @{ Name='Сетевые адаптеры (Диспетчер устройств)'; Target='devmgmt.msc' },
        @{ Name='Сетевые подключения (проводные/Wi-Fi)'; Target='ncpa.cpl' },
        @{ Name='Windows Update'; Target='ms-settings:windowsupdate' },
        @{ Name='Электропитание (классическая панель)'; Target='control.exe /name Microsoft.PowerOptions' },
        @{ Name='Оптимизация дисков'; Target='dfrgui.exe' },
        @{ Name='Защита системы / точки восстановления'; Target='SystemPropertiesProtection.exe' }
    )
    while ($true) {
        Clear-Host
        Write-Host '  СИСТЕМНЫЕ РАЗДЕЛЫ WINDOWS' -ForegroundColor Cyan
        Write-Host '  ──────────────────────────────────────────────' -ForegroundColor DarkGray
        for ($i = 0; $i -lt $pages.Count; $i++) { Write-Host ('  [{0,2}] {1}' -f ($i + 1), $pages[$i].Name) }
        Write-Host '  [Q] Назад' -ForegroundColor DarkGray
        $pick = (Read-Host '  Выбор').Trim().ToUpperInvariant()
        if ($pick -in @('Q','Й')) { return }
        if ($pick -match '^\d+$' -and [int]$pick -ge 1 -and [int]$pick -le $pages.Count) {
            try {
                $target = $pages[[int]$pick - 1].Target
                if ($target -eq 'control.exe /name Microsoft.PowerOptions') { Start-Process -FilePath 'control.exe' -ArgumentList '/name Microsoft.PowerOptions' }
                else { Start-Process -FilePath $target }
            } catch { Write-Host "Не удалось открыть раздел: $($_.Exception.Message)" -ForegroundColor Red; Read-Host 'Enter' | Out-Null }
        }
    }
}

function Invoke-Diagnostics {
    Clear-Host
    Write-Host '  ДИАГНОСТИКА НАКОПИТЕЛЕЙ И СИСТЕМЫ' -ForegroundColor Cyan
    Write-Host ''
    Write-Host '  TRIM (DisableDeleteNotify):' -ForegroundColor White
    try { & fsutil.exe behavior query DisableDeleteNotify } catch { Write-Host $_.Exception.Message -ForegroundColor Yellow }
    Write-Host ''
    Write-Host '  БЕЗОПАСНОСТЬ И СТАБИЛЬНОСТЬ (проверка без отключения защит):' -ForegroundColor Cyan
    try {
        $uacState = Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'EnableLUA'
        if ($null -eq $uacState -or $uacState -eq 1) { Write-Host '  UAC: включён или используется значение Windows по умолчанию' -ForegroundColor Green }
        else { Write-Host '  UAC: отключён' -ForegroundColor Red }
    } catch { Write-Host '  Не удалось прочитать состояние UAC.' -ForegroundColor Yellow }
    try {
        $smartscreenState = Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled'
        Write-Host "  SmartScreen (параметр Explorer): $smartscreenState" -ForegroundColor White
    } catch { }
    try {
        $mp = Get-MpComputerStatus -ErrorAction Stop
        Write-Host "  Defender: AV=$($mp.AntivirusEnabled), защита в реальном времени=$($mp.RealTimeProtectionEnabled)" -ForegroundColor $(if ($mp.AntivirusEnabled -and $mp.RealTimeProtectionEnabled) { 'Green' } else { 'Yellow' })
    } catch { Write-Host '  Статус Defender не получен (компонент может отсутствовать или быть недоступен).' -ForegroundColor DarkGray }
    try {
        $fw = @(Get-NetFirewallProfile -ErrorAction Stop)
        $fwOff = @($fw | Where-Object { -not $_.Enabled })
        if ($fwOff.Count -eq 0) { Write-Host '  Брандмауэр Windows: включён для всех профилей' -ForegroundColor Green }
        else {
            Write-Host ('  Брандмауэр выключен для: ' + (($fwOff | ForEach-Object { $_.Name }) -join ', ')) -ForegroundColor Red
            if ((Read-Host 'Включить брандмауэр для Domain/Private/Public? (Д/н)').Trim().ToLower() -in @('д','да','y','yes')) {
                Set-NetFirewallProfile -Profile Domain,Private,Public -Enabled True -ErrorAction Stop
                Write-Host 'Брандмауэр включён.' -ForegroundColor Green
            }
        }
    } catch { Write-Host "  Не удалось проверить/включить брандмауэр: $($_.Exception.Message)" -ForegroundColor Yellow }
    try {
        $tpm = Get-CimInstance -Namespace 'root\CIMV2\Security\MicrosoftTpm' -ClassName Win32_Tpm -ErrorAction Stop
        if ($tpm) { Write-Host "  TPM: $($tpm.SpecVersion)" -ForegroundColor White }
        else { Write-Host '  TPM: устройство не найдено' -ForegroundColor Yellow }
    } catch { Write-Host '  TPM: не удалось получить сведения; проверь tpm.msc и UEFI/BIOS.' -ForegroundColor DarkGray }
    try {
        $wu = Get-CimInstance Win32_Service -Filter "Name='wuauserv'" -ErrorAction Stop
        if ($wu.StartMode -eq 'Disabled') { Write-Host '  Windows Update: служба помечена как Disabled — проверь вручную.' -ForegroundColor Red }
        else { Write-Host "  Windows Update: тип запуска $($wu.StartMode); скрипт службу не меняет." -ForegroundColor Green }
    } catch { }
    try {
        $bcd = & bcdedit.exe /enum '{current}' 2>&1
        $testMode = [bool]($bcd | Select-String 'testsigning\s+Yes')
        $noIntegrity = [bool]($bcd | Select-String 'nointegritychecks\s+Yes')
        if ($testMode -or $noIntegrity) { Write-Host '  Подписи драйверов: найден флаг test-signing/no-integrity; проверь конфигурацию загрузки.' -ForegroundColor Red }
        else { Write-Host '  Подписи драйверов: тестовый режим / отключение проверки не обнаружены в записи загрузки.' -ForegroundColor Green }
    } catch { Write-Host '  Не удалось проверить BCD-настройки проверки драйверов.' -ForegroundColor DarkGray }
    Write-Host ''
    Write-Host '  Состояние физических дисков (если команда доступна):' -ForegroundColor White
    try {
        if (Get-Command Get-PhysicalDisk -ErrorAction SilentlyContinue) {
            Get-PhysicalDisk | Select-Object FriendlyName, MediaType, HealthStatus, OperationalStatus, Size | Format-Table -AutoSize
        } else { Write-Host '  Get-PhysicalDisk недоступен на этой версии Windows.' -ForegroundColor DarkGray }
    } catch { Write-Host "  Не удалось получить SMART/HealthStatus: $($_.Exception.Message)" -ForegroundColor Yellow }
    Write-Host ''
    Write-Host '  DISM и SFC проверяют/восстанавливают компоненты и системные файлы.' -ForegroundColor Yellow
    Write-Host '  Они могут выполняться долго; не выключай компьютер во время проверки.' -ForegroundColor Yellow
    if ((Read-Host 'Запустить DISM, затем SFC? (Д/н)').Trim().ToLower() -in @('д','да','y','yes')) {
        Write-Host "`nЗапуск DISM /Online /Cleanup-Image /RestoreHealth..." -ForegroundColor Cyan
        & DISM.exe /Online /Cleanup-Image /RestoreHealth
        $dismCode = $LASTEXITCODE
        Write-Host "DISM завершился с кодом $dismCode" -ForegroundColor $(if ($dismCode -eq 0) { 'Green' } else { 'Yellow' })
        Write-Host "`nЗапуск SFC /scannow..." -ForegroundColor Cyan
        & sfc.exe /scannow
        $sfcCode = $LASTEXITCODE
        Write-Host "SFC завершился с кодом $sfcCode" -ForegroundColor $(if ($sfcCode -eq 0) { 'Green' } else { 'Yellow' })
    }
    Read-Host "`nEnter — назад в меню" | Out-Null
}

function Invoke-CreateRestorePoint {
    Write-Host ''
    Write-Host 'Будет запрошено создание точки восстановления Windows.' -ForegroundColor Yellow
    Write-Host 'Команда не включает Защиту системы, если она отключена.' -ForegroundColor DarkGray
    if ((Read-Host 'Создать точку восстановления? (Д/н)').Trim().ToLower() -notin @('д','да','y','yes')) { return }
    try {
        Checkpoint-Computer -Description 'Win10Tweaker restore point' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
        Write-Host 'Точка восстановления создана.' -ForegroundColor Green
    } catch {
        Write-Host "Не удалось создать точку: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host 'Проверь, включена ли Защита системы для диска C: и не создана ли точка недавно.' -ForegroundColor DarkGray
    }
    Read-Host 'Enter — назад в меню' | Out-Null
}

function Invoke-NetworkCheck {
    Clear-Host
    Write-Host '  СЕТЕВАЯ ДИАГНОСТИКА (без автоматического изменения настроек)' -ForegroundColor Cyan
    Write-Host ''
    try {
        $adapters = @(Get-NetAdapter -Physical -ErrorAction Stop)
        if ($adapters.Count -eq 0) { Write-Host 'Физические сетевые адаптеры не найдены.' -ForegroundColor Yellow }
        foreach ($adapter in $adapters) {
            Write-Host ("{0} — {1}; статус: {2}; скорость линка: {3}" -f $adapter.Name, $adapter.InterfaceDescription, $adapter.Status, $adapter.LinkSpeed) -ForegroundColor White
            try {
                $driver = Get-CimInstance Win32_PnPSignedDriver -ErrorAction Stop | Where-Object { $_.DeviceName -eq $adapter.InterfaceDescription } | Select-Object -First 1
                if ($driver) { Write-Host ("  Драйвер: {0}; версия {1}; дата {2}; подпись: {3}" -f $driver.DriverProviderName, $driver.DriverVersion, $driver.DriverDate, $driver.IsSigned) -ForegroundColor DarkGray }
            } catch { }
            try {
                if (Get-Command Get-NetAdapterPowerManagement -ErrorAction SilentlyContinue) {
                    Get-NetAdapterPowerManagement -Name $adapter.Name -ErrorAction Stop | Format-List Name,SelectiveSuspend,DeviceSleepOnDisconnect,WakeOnMagicPacket
                } else { Write-Host '  Проверка power management недоступна в этой версии Windows.' -ForegroundColor DarkGray }
            } catch { Write-Host "  Параметры энергосбережения адаптера не прочитаны: $($_.Exception.Message)" -ForegroundColor DarkGray }
            Write-Host ''
        }
    } catch { Write-Host "Не удалось получить сведения об адаптерах: $($_.Exception.Message)" -ForegroundColor Yellow }
    Write-Host 'Для игр Ethernet обычно предпочтительнее Wi-Fi. Отключай энергосбережение только если есть обрывы/нестабильность.' -ForegroundColor Yellow
    Write-Host 'Bufferbloat/QoS измеряется и настраивается на роутере; скрипт не меняет MTU, IPv6 или TCP-регистры.' -ForegroundColor DarkGray
    if ((Read-Host 'Открыть настройки сетевых подключений? (Д/н)').Trim().ToLower() -in @('д','да','y','yes')) {
        try { Start-Process -FilePath 'ncpa.cpl' } catch { Write-Host $_.Exception.Message -ForegroundColor Red }
    }
    Read-Host 'Enter — назад в меню' | Out-Null
}

while ($true) {
    Show-Menu
    $choice = (Read-Host '  Выбор').Trim().ToUpperInvariant()
    if ($choice -in @('Q','Й')) { break }
    if ($choice -in @('R','К')) { Restore-Backup; Read-Host 'Enter — назад в меню' | Out-Null; continue }
    if ($choice -in @('A','Ф')) { Invoke-ApplyAll; continue }
    if ($choice -in @('O','Щ')) { Invoke-QuickSettings; continue }
    if ($choice -in @('D','В')) { Invoke-Diagnostics; continue }
    if ($choice -in @('N','Т')) { Invoke-NetworkCheck; continue }
    if ($choice -in @('P','З')) { Invoke-CreateRestorePoint; continue }
    if ($choice -in @('S','Ы')) {
        Write-Host ''
        Write-Host 'Рекомендуемый профиль меняет только рекомендации/приватность,' -ForegroundColor Yellow
        Write-Host 'раздачу обновлений, игровую запись и отображение расширений.' -ForegroundColor Yellow
        Write-Host 'Опасные настройки категории [5] не применяются.' -ForegroundColor Green
        if ((Read-Host 'Продолжить? (Д/н)').Trim().ToLower() -in @('д','да','y','yes')) {
            foreach ($i in @(0,1,3,4,5)) {
                try { if (-not [bool](& $Tweaks[$i].Test)) { & $Tweaks[$i].On } }
                catch { Write-Host "Ошибка в пункте $($Tweaks[$i].Name): $($_.Exception.Message)" -ForegroundColor Red }
            }
            Write-Host 'Профиль применён. Исходные значения сохранены.' -ForegroundColor Green
        }
        Read-Host 'Enter — назад в меню' | Out-Null
        continue
    }
    if ($choice -match '^\d+$' -and [int]$choice -ge 1 -and [int]$choice -le $Categories.Count) {
        Invoke-CategoryMenu ([int]$choice - 1)
    }
}

Clear-Host
Write-Host 'Готово.' -ForegroundColor Green

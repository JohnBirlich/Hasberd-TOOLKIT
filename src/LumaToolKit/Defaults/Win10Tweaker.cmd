<# : batch
@echo off
setlocal
set "LUMA_TWEAKER_FILE=%~f0"
chcp 65001 >nul
title Win10Tweaker
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -Command "try { $f = $env:LUMA_TWEAKER_FILE; $u = [Security.Principal.WindowsIdentity]::GetCurrent(); if (([Security.Principal.WindowsPrincipal]::new($u)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { & ([ScriptBlock]::Create([IO.File]::ReadAllText($f,[Text.Encoding]::UTF8))) } else { $b = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($f)); $q = [char]39; $c = 'try{if([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne '+$q+$u.User.Value+$q+'){throw '+$q+'Administrator and caller must be the same Windows account.'+$q+'};$f=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('+$q+$b+$q+'));& ([ScriptBlock]::Create([IO.File]::ReadAllText($f,[Text.Encoding]::UTF8)))}catch{Write-Host $_ -ForegroundColor Red;Read-Host Enter}' ; $x = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($c)); Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList '-NoLogo','-NoProfile','-EncodedCommand',$x -Verb RunAs } } catch { Write-Host $_ -ForegroundColor Red; Read-Host Enter; exit 1 }"
exit /b %errorlevel%
#>
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'
$Host.UI.RawUI.WindowTitle = 'Win10Tweaker — настройки Windows 10'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Резервному твикеру требуется запуск с правами администратора.'
}
$script:Machine = [string](Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Cryptography' -Name 'MachineGuid')
if ([string]::IsNullOrWhiteSpace($script:Machine)) { throw 'Не удалось определить компьютер.' }
$script:UserSid = $identity.User.Value
$script:BackupDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Win10Tweaker'
$script:BackupPath = Join-Path $script:BackupDir 'journal-v1.json'
[IO.Directory]::CreateDirectory($script:BackupDir) | Out-Null
if ((Get-Item -LiteralPath $script:BackupDir).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Папка резервного журнала не должна быть точкой перенаправления.'
}
$script:JournalLock = [IO.File]::Open((Join-Path $script:BackupDir 'journal-v1.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
$script:Entries = @{}
$script:JournalUsable = $true
if ([IO.File]::Exists($script:BackupPath)) {
    $journal = [IO.File]::ReadAllText($script:BackupPath) | ConvertFrom-Json
    if ($journal.Version -ne 1 -or $journal.Machine -cne $script:Machine -or $journal.UserSid -cne $script:UserSid -or $null -eq $journal.Entries) {
        throw 'Журнал не принадлежит этому ПК и пользователю или имеет неизвестный формат. Файл не изменён.'
    }
    foreach ($entry in $journal.Entries.PSObject.Properties) {
        if ($entry.Name -notmatch '^[0-9]+$' -or $null -eq $entry.Value) { throw 'Журнал повреждён.' }
        $script:Entries[$entry.Name] = @($entry.Value)
    }
}
foreach ($legacy in @('backup.json','advanced-state.json')) {
    if ([IO.File]::Exists((Join-Path $script:BackupDir $legacy))) {
        Write-Host "Старый журнал $legacy сохранён. Его нельзя восстановить безопасно: исходное состояние записывалось не полностью." -ForegroundColor Yellow
    }
}

function Save-Journal {
    param([hashtable]$Entries)
    if (-not $script:JournalUsable) { throw 'Журнал недоступен. Перезапустите скрипт перед изменением настроек.' }
    $snapshot = @{Version=1; Machine=$script:Machine; UserSid=$script:UserSid; Entries=$Entries}
    $json = ConvertTo-Json -InputObject $snapshot -Depth 12 -Compress
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json)
    $temp = Join-Path $script:BackupDir ([Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        $file = [IO.File]::Open($temp, 'CreateNew', 'Write', 'None')
        try { $file.Write($bytes, 0, $bytes.Length); $file.Flush($true) }
        finally { $file.Dispose() }
        if ([IO.File]::Exists($script:BackupPath)) { [IO.File]::Replace($temp, $script:BackupPath, [System.Management.Automation.Language.NullString]::Value) }
        else { [IO.File]::Move($temp, $script:BackupPath) }
        if ([IO.File]::ReadAllText($script:BackupPath) -cne $json) { throw 'Не удалось проверить записанный журнал.' }
        $script:Entries = $Entries
    } catch {
        $script:JournalUsable = $false
        throw
    } finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
}

function Get-RegRoot {
    param([string]$Path)
    if ($Path.StartsWith('HKCU:\')) { return [Microsoft.Win32.Registry]::CurrentUser }
    if ($Path.StartsWith('HKLM:\')) { return [Microsoft.Win32.Registry]::LocalMachine }
    throw 'Неподдерживаемая ветвь реестра.'
}

function Get-RegState {
    param([string]$Path, [string]$Name)
    $root = Get-RegRoot $Path
    $relative = $Path.Substring(6)
    $missing = 0
    $ancestor = $relative
    while ($ancestor.Length -gt 0) {
        $probe = $root.OpenSubKey($ancestor)
        if ($null -ne $probe) { $probe.Dispose(); break }
        $missing++
        $split = $ancestor.LastIndexOf('\')
        if ($split -lt 0) { break }
        $ancestor = $ancestor.Substring(0,$split)
    }
    $key = $root.OpenSubKey($relative)
    try {
        if ($null -eq $key -or $key.GetValueNames() -notcontains $Name) {
            return @{Exists=$false; Kind=''; Value=$null; MissingKeys=$missing}
        }
        $kind = [string]$key.GetValueKind($Name)
        if ($kind -notin @('DWord','QWord','String','ExpandString','MultiString','Binary')) {
            throw "Неподдерживаемый тип исходного значения: $kind"
        }
        $value = $key.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        if ($kind -eq 'Binary') { $value = [Convert]::ToBase64String($value) }
        if ($kind -in @('DWord','QWord')) { $value = [string]$value }
        return @{Exists=$true; Kind=$kind; Value=$value; MissingKeys=0}
    } finally { if ($null -ne $key) { $key.Dispose() } }
}

function Get-RegValue {
    param([string]$Path, [string]$Name)
    $state = Get-RegState $Path $Name
    if (-not $state.Exists) { return $null }
    if ($state.Kind -eq 'DWord') { return [int]$state.Value }
    if ($state.Kind -eq 'QWord') { return [long]$state.Value }
    return $state.Value
}

function Set-RegValue {
    param([string]$Path, [string]$Name, $Value, [string]$Kind = 'DWord')
    if ($Kind -eq 'DWord' -and [long]$Value -gt [int]::MaxValue) {
        $Value = [BitConverter]::ToInt32([BitConverter]::GetBytes([uint32]$Value),0)
    }
    if ($Kind -in @('DWord','QWord')) { $Value = [string]$Value }
    $script:Plan.Add(@{Type='Registry'; Id="$Path|$Name"; Path=$Path; Name=$Name; Desired=@{Exists=$true; Kind=$Kind; Value=$Value}})
}

function Write-RegState {
    param($Item, $State, [switch]$Restore)
    $root = Get-RegRoot $Item.Path
    $relative = $Item.Path.Substring(6)
    $missing = 0
    if ($Restore) {
        $missing = [int]$State.MissingKeys
        if ($missing -lt 0 -or $missing -gt @($relative.Split('\')).Count -or ($State.Exists -and $missing -ne 0)) { throw 'Некорректная запись журнала реестра.' }
    }
    if ($State.Exists) {
        $value = $State.Value
        switch ([string]$State.Kind) {
            'DWord' { $value = [int]$value }
            'QWord' { $value = [long]$value }
            'String' { $value = [string]$value }
            'ExpandString' { $value = [string]$value }
            'MultiString' { $value = [string[]]@($value) }
            'Binary' { $value = [Convert]::FromBase64String([string]$value) }
            default { throw 'Некорректный тип в журнале реестра.' }
        }
        $key = $root.CreateSubKey($relative)
        try { $key.SetValue($Item.Name, $value, [Microsoft.Win32.RegistryValueKind]$State.Kind) }
        finally { $key.Dispose() }
    } else {
        $key = $root.OpenSubKey($relative, $true)
        if ($null -ne $key) {
            try { $key.DeleteValue($Item.Name, $false) }
            finally { $key.Dispose() }
        }
        $parent = $relative
        for ($i = 0; $i -lt $missing; $i++) {
            $key = $root.OpenSubKey($parent)
            if ($null -ne $key) {
                try { $empty = $key.ValueCount -eq 0 -and $key.SubKeyCount -eq 0 }
                finally { $key.Dispose() }
                if (-not $empty) { break }
                $root.DeleteSubKey($parent,$false)
            }
            $split = $parent.LastIndexOf('\')
            if ($split -lt 0) { break }
            $parent = $parent.Substring(0,$split)
        }
    }
    $actual = Get-RegState $Item.Path $Item.Name
    if ($actual.Exists -ne $State.Exists -or ($State.Exists -and ($actual.Kind -cne $State.Kind -or
        (ConvertTo-Json -InputObject $actual.Value -Compress) -cne (ConvertTo-Json -InputObject $State.Value -Compress)))) {
        throw "Проверка значения $($Item.Id) не прошла."
    }
}

function Get-ActivePowerScheme {
    $result = & (Join-Path ([Environment]::SystemDirectory) 'powercfg.exe') /getactivescheme 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось прочитать активную схему питания.' }
    $match = [regex]::Match(($result -join ' '),'[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}')
    if (-not $match.Success) { throw 'Не удалось определить GUID схемы питания.' }
    return $match.Value.ToLowerInvariant()
}

function Set-ActivePowerScheme {
    param([string]$Guid)
    $script:Plan.Add(@{Type='Power'; Id='PowerScheme'; Desired=$Guid})
}

function Get-ServiceState {
    param([string]$Name)
    $service = Get-Service -Name $Name -ErrorAction Stop
    if ([string]$service.Status -notin @('Running','Stopped')) { throw "Служба $Name сейчас меняет состояние." }
    $path = "HKLM:\SYSTEM\CurrentControlSet\Services\$Name"
    $start = Get-RegValue $path 'Start'
    $delayed = Get-RegValue $path 'DelayedAutoStart'
    if ($start -notin @(2,3,4) -or ($null -ne $delayed -and $delayed -notin @(0,1)) -or
        ($start -eq 4 -and $service.Status -eq 'Running')) { throw "Состояние службы $Name нельзя точно восстановить." }
    return @{Start=$start; Delayed=$delayed; Running=($service.Status -eq 'Running')}
}

function Test-ServiceDisabled {
    param([string]$Name)
    if (-not (Get-Service -Name $Name -ErrorAction SilentlyContinue)) { return $null }
    return ((Get-ServiceState $Name).Start -eq 4)
}

function Set-ServiceDisabled {
    param([string]$Name)
    $script:Plan.Add(@{Type='Service'; Id="Service:$Name"; Name=$Name; Desired=@{Start=4; Running=$false; Delayed=$null}})
}

function Write-ServiceState {
    param([string]$Name, $State, [switch]$Restore)
    if ($State.Start -notin @(2,3,4) -or $State.Running -isnot [bool] -or
        ($State.Start -eq 4 -and $State.Running) -or ($null -ne $State.Delayed -and $State.Delayed -notin @(0,1))) {
        throw "Некорректная запись службы $Name."
    }
    $service = Get-Service -Name $Name -ErrorAction Stop
    $duration = [TimeSpan]::FromSeconds(15)
    if (-not $State.Running -and $service.Status -ne 'Stopped') {
        Stop-Service -Name $Name -ErrorAction Stop
        $service.WaitForStatus('Stopped',$duration)
    }
    if ($State.Start -eq 2 -and $State.Delayed -eq 1) {
        & (Join-Path ([Environment]::SystemDirectory) 'sc.exe') config $Name start= delayed-auto | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Не удалось восстановить отложенный запуск службы $Name." }
    } else {
        $startup = @{2='Automatic';3='Manual';4='Disabled'}[[int]$State.Start]
        Set-Service -Name $Name -StartupType $startup -ErrorAction Stop
    }
    if ($Restore) {
        $path = "HKLM:\SYSTEM\CurrentControlSet\Services\$Name"
        $delayedState = @{Exists=($null -ne $State.Delayed); Kind='DWord'; Value=[string]$State.Delayed}
        Write-RegState @{Path=$path; Name='DelayedAutoStart'; Id="Service:$Name/DelayedAutoStart"} $delayedState
    }
    if ($State.Running -and $service.Status -ne 'Running') {
        Start-Service -Name $Name -ErrorAction Stop
        $service.WaitForStatus('Running',$duration)
    }
    $actual = Get-ServiceState $Name
    if ($actual.Start -ne $State.Start -or $actual.Running -ne $State.Running -or
        ($Restore -and $actual.Delayed -ne $State.Delayed)) {
        throw "Не удалось подтвердить состояние службы $Name."
    }
}

function Get-Plan {
    param([int]$Index)
    $tweak = $Tweaks[$Index]
    if ($tweak.Unavailable) { throw $tweak.Unavailable }
    $script:Plan = [Collections.Generic.List[hashtable]]::new()
    & $tweak.On
    if ($script:Plan.Count -eq 0) { throw 'Нет поддерживаемых изменений.' }
    $script:Plan.ToArray()
}

function Get-Original {
    param($Item)
    switch ($Item.Type) {
        Registry { Get-RegState $Item.Path $Item.Name }
        Service { Get-ServiceState $Item.Name }
        Power { Get-ActivePowerScheme }
        default { throw 'Неподдерживаемый тип изменения.' }
    }
}

function Write-TweakState {
    param($Item, $State, [switch]$Restore)
    switch ($Item.Type) {
        Registry { Write-RegState $Item $State -Restore:$Restore }
        Service { Write-ServiceState $Item.Name $State -Restore:$Restore }
        Power {
            $guid = [guid]::ParseExact($State,'D').ToString()
            & (Join-Path ([Environment]::SystemDirectory) 'powercfg.exe') /setactive $guid | Out-Null
            if ($LASTEXITCODE -ne 0 -or (Get-ActivePowerScheme) -cne $guid) { throw 'Не удалось подтвердить активную схему питания.' }
        }
        default { throw 'Неподдерживаемый тип изменения.' }
    }
}

function Apply-Tweak {
    param([int]$Index)
    if (-not $script:JournalUsable) { throw 'Журнал недоступен. Перезапустите скрипт перед изменением настроек.' }
    $id = [string]$Index
    if ($script:Entries.ContainsKey($id)) { throw 'Для этого пункта уже есть журнал. Сначала выполните откат.' }
    $plan = @(Get-Plan $Index)
    $changes = foreach ($item in $plan) {
        foreach ($other in $script:Entries.Values) {
            if (@($other.Id) -contains $item.Id) { throw "Параметр $($item.Id) уже связан с другим сохранённым твиком. Сначала откатите его." }
        }
        [pscustomobject]@{Id=$item.Id; Original=(Get-Original $item)}
    }
    $next = $script:Entries.Clone()
    $next[$id] = @($changes)
    Save-Journal $next
    foreach ($item in $plan) { Write-TweakState $item $item.Desired }
}

function Restore-Tweak {
    param([int]$Index)
    if (-not $script:JournalUsable) { throw 'Журнал недоступен. Перезапустите скрипт перед изменением настроек.' }
    $id = [string]$Index
    if (-not $script:Entries.ContainsKey($id)) { throw 'Нечего откатывать: снимок этого пункта отсутствует.' }
    $plan = @(Get-Plan $Index)
    $saved = @($script:Entries[$id])
    if ($saved.Count -ne $plan.Count) { throw 'Состав снимка не совпадает с текущим каталогом.' }
    for ($i = 0; $i -lt $plan.Count; $i++) {
        if ($saved[$i].Id -cne $plan[$i].Id -or $null -eq $saved[$i].Original) { throw 'Снимок не соответствует каталогу.' }
    }
    for ($i = $plan.Count - 1; $i -ge 0; $i--) {
        Write-TweakState $plan[$i] $saved[$i].Original -Restore
    }
    $next = $script:Entries.Clone()
    $next.Remove($id)
    Save-Journal $next
}

function Restore-Backup {
    if ($script:Entries.Count -eq 0) { Write-Host 'Нечего откатывать: журнал пуст.' -ForegroundColor Yellow; return }
    if ((Read-Host 'Восстановить сохранённые значения? (Д/н)').Trim().ToLowerInvariant() -notin @('д','да','y','yes')) { return }
    $errors = 0
    foreach ($id in @($script:Entries.Keys)) {
        try {
            if ([int]$id -ge $Tweaks.Count) { throw 'Запись отсутствует в текущем каталоге.' }
            Restore-Tweak ([int]$id)
        } catch { $errors++; Write-Host $_ -ForegroundColor Red }
    }
    if ($errors -eq 0) { Write-Host 'Исходные значения восстановлены и проверены.' -ForegroundColor Green }
    else { Write-Host "Не удалось восстановить пунктов: $errors. Их снимки сохранены." -ForegroundColor Yellow }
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
    },
    @{
        Name = 'Раздача обновлений другим ПК'
        Hint = 'запрещает peer-to-peer раздачу обновлений; получение обновлений Windows остаётся включённым'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode' 0 }
    },
    @{
        Name = 'Фоновая работа приложений UWP'
        Hint = 'ограничивает фоновые приложения для текущего пользователя; уведомления отдельных приложений могут измениться'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled') -eq 1 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications' 'GlobalUserDisabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'BackgroundAppGlobalToggle' 0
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
    },
    @{
        Name = 'Подсказки Bing в поиске Windows'
        Hint = 'убирает веб-предложения в поиске меню Пуск; локальный поиск остаётся доступен'
        Test = { (Get-RegValue 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' 1 }
    },
    @{
        Name = 'Проводник: показывать расширения файлов'
        Hint = 'например, будет видно .txt, .exe и .jpg'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt' 0 }
    },
    @{
        Name = 'Проводник: открывать «Этот компьютер»'
        Hint = 'вместо раздела быстрого доступа'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo' 1 }
    },
    @{
        Name = 'Ускорить открытие меню'
        Hint = 'MenuShowDelay: 400 → 20 мс'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Desktop' 'MenuShowDelay') -eq '20' }
        On = { Set-RegValue 'HKCU:\Control Panel\Desktop' 'MenuShowDelay' '20' 'String' }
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
    },
    @{
        Name = 'Отключить анимацию сворачивания окон'
        Hint = 'не меняет драйверы, службы или параметры безопасности'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate') -eq '0' }
        On = { Set-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate' '0' 'String' }
    },
    @{
        Name = 'Проводник: показывать скрытые файлы'
        Hint = 'показывает скрытые элементы; защищённые системные файлы не раскрывает'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Hidden') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Hidden' 1 }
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
    },
    @{
        Name = 'Панель задач: отключить «Новости и интересы»'
        Hint = 'скрывает ленту Windows 10; применяется политикой для компьютера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh' 'AllowNewsAndInterests') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh' 'AllowNewsAndInterests' 0 }
    },
    @{
        Name = 'Отключить потребительские приложения Microsoft'
        Hint = 'уменьшает автоматические рекомендации и установку промо-приложений'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures' 1 }
    },
    @{
        Name = 'Отключить прозрачность интерфейса'
        Hint = 'может немного снизить графические эффекты; меняет только оформление'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency' 0 }
    },
    @{
        Name = 'Отключить анимацию панели задач'
        Hint = 'выключает анимацию значков и элементов панели задач'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations' 0 }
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
    },
    @{
        Name = 'Включить игровой режим Windows'
        Hint = 'штатный Game Mode; не обещает прирост FPS, проверяй на своей системе'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled') -eq 1 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled' 1
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AllowAutoGameMode' 1
        }
    },
    @{
        Name = 'Минимальный уровень диагностических данных'
        Hint = 'задаёт минимальный поддерживаемый уровень; телеметрию полностью не отключает'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry' 1 }
    },
    @{
        Name = 'Отключить синхронизацию журнала активности'
        Hint = 'ограничивает публикацию и передачу активности между устройствами'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities') -eq 0 }
        On = {
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities' 0
            Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'UploadUserActivities' 0
        }
    },
    @{
        Name = 'Отключить всплывающие уведомления Windows'
        Hint = 'выключает системные toast-уведомления; может скрыть полезные оповещения приложений'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications' 'ToastEnabled' 0 }
    },
    @{
        Name = 'Включить Контроль памяти (Storage Sense)'
        Hint = 'включает штатную функцию очистки; сроки удаления файлов можно настроить в Параметрах'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy' '01') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy' '01' 1 }
    },
    @{
        Name = 'Проводник: полный путь в заголовке окна'
        Hint = 'показывает полный путь текущей папки в заголовке Проводника'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState' 'ShowFullPath') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState' 'ShowFullPath' 1 }
    },
    @{
        Name = 'Ограничить доступ приложений к диагностике'
        Hint = 'запрещает приложениям доступ к диагностическим данным текущего пользователя'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics' 'Value') -eq 'Deny' }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics' 'Value' 'Deny' 'String' }
    }
    ,@{
        Name = 'Запретить приложениям доступ к местоположению'
        Hint = 'отключает геолокацию для приложений текущего пользователя; может повлиять на карты и погоду'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location' 'Value') -eq 'Deny' }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location' 'Value' 'Deny' 'String' }
        BulkApply = $false
    },
    @{
        Name = 'Отключить учёт запуска приложений в меню Пуск'
        Hint = 'ограничивает персонализацию списка часто используемых приложений'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackProgs') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackProgs' 0 }
    },
    @{
        Name = 'Game Bar: отключить стартовые подсказки'
        Hint = 'убирает приветственные подсказки Xbox Game Bar'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'ShowStartupPanel') -eq 0 }
        On = {
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'ShowStartupPanel' 0
            Set-RegValue 'HKCU:\Software\Microsoft\GameBar' 'GamePanelStartupTipIndex' 3
        }
    },
    @{
        Name = 'Визуальные эффекты: профиль максимальной производительности'
        Hint = 'отключает часть анимаций и эффектов; внешний вид Windows станет проще'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting') -eq 2 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting' 2 }
    },
    @{
        Name = 'Отключить Aero Peek'
        Hint = 'отключает предпросмотр рабочего стола при наведении на кнопку «Свернуть все окна»'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek' 0 }
    },
    @{
        Name = 'Отключить недавние документы в списках переходов'
        Hint = 'не сохраняет недавно открытые документы в Jump Lists'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackDocs') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_TrackDocs' 0 }
    },
    @{
        Name = 'Проводник: скрыть уведомления поставщиков синхронизации'
        Hint = 'скрывает OneDrive и другие информационные сообщения в Проводнике'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowSyncProviderNotifications' 0 }
    },
    @{
        Name = 'Панель задач: скрыть поле поиска'
        Hint = 'скрывает поле поиска; поиск Windows остаётся доступен через Win+S'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' 0 }
    },
    @{
        Name = 'Отключить Search Highlights'
        Hint = 'убирает тематические подсказки в поиске Windows; локальный поиск остаётся доступен'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings' 'IsDynamicSearchBoxEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings' 'IsDynamicSearchBoxEnabled' 0 }
    },
    @{
        Name = 'Снизить частоту запросов обратной связи'
        Hint = 'ограничивает системные запросы Windows на отправку отзывов'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'NumberOfSIUFInPeriod' 0 }
    },
    @{
        Name = 'Windows 11: скрыть кнопку Copilot'
        Hint = 'доступно только на Windows 11; скрывает кнопку на панели задач'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowCopilotButton') -eq 0 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Только Windows 11.' }; Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowCopilotButton' 0 }
    },
    @{
        Name = 'Служба SysMain: отключить'
        Hint = 'экспериментально; отключение SysMain не гарантирует ускорения'
        Test = { Test-ServiceDisabled 'SysMain' }
        On = { Set-ServiceDisabled 'SysMain' }
        BulkApply = $false
    },
    @{
        Name = 'Служба Windows Search: отключить индексирование'
        Hint = 'уменьшает индексирование, но ухудшает поиск в меню Пуск и Проводнике'
        Test = { Test-ServiceDisabled 'WSearch' }
        On = { Set-ServiceDisabled 'WSearch' }
        BulkApply = $false
    },
    @{
        Name = 'DiagTrack: отключить службу телеметрии'
        Hint = 'может ограничить часть диагностики Windows; не отключает обновления'
        Test = { Test-ServiceDisabled 'DiagTrack' }
        On = { Set-ServiceDisabled 'DiagTrack' }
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
        On = { foreach ($name in @('XblAuthManager','XblGameSave','XboxNetApiSvc')) { Set-ServiceDisabled $name } }
        BulkApply = $false
    },
    @{
        Name = 'План питания: высокая производительность'
        Hint = 'на ноутбуке увеличивает расход энергии; эффект на FPS зависит от системы'
        Test = { (Get-ActivePowerScheme) -eq '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c' }
        On = {
            Set-ActivePowerScheme '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'
        }
        BulkApply = $false
    },
    @{
        Name = 'Отключить гибернацию'
        Hint = 'удаляет hiberfil.sys; быстрый запуск также может перестать работать'
        Test = { -not (Test-Path -LiteralPath (Join-Path $env:SystemDrive 'hiberfil.sys')) }
        Unavailable = 'Гибернация недоступна в резервном режиме: полного обратимого снимка нет.'
        BulkApply = $false
    },
    @{
        Name = 'Отключить быстрый запуск Windows'
        Hint = 'может увеличить время загрузки; требует перезагрузки для полного эффекта'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' 'HiberbootEnabled' 0 }
        BulkApply = $false
    },
    @{
        Name = 'Сеть: отключить multimedia throttling'
        Hint = 'экспериментальный MMCSS-параметр; сравни результаты до и после, ping может не измениться'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex') -eq -1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex' ([uint32]::MaxValue) }
        BulkApply = $false
    },
    @{
        Name = 'Сеть: MMCSS SystemResponsiveness = 10'
        Hint = 'меняет резерв CPU для мультимедийных задач; не является прямой настройкой ping'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness') -eq 10 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 10 }
        BulkApply = $false
    }
    ,@{
        Name = 'Буфер обмена: отключить историю'
        Confirm = $true
        Hint = 'отключает локальную историю скопированного; текущий буфер продолжит работать'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableClipboardHistory') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableClipboardHistory' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Буфер обмена: отключить синхронизацию между устройствами'
        Confirm = $true
        Hint = 'не передаёт элементы буфера обмена через учётную запись Microsoft'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableCloudClipboard') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Clipboard' 'EnableCloudClipboard' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить подсказки Windows Feedback'
        Confirm = $true
        Hint = 'убирает запросы на отправку отзывов; диагностические журналы не очищает'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'PeriodInNanoSeconds') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Siuf\Rules' 'PeriodInNanoSeconds' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Recall (Windows 11, если доступно)'
        Confirm = $true
        Hint = 'политика Windows 11; не удаляет компонент и не затрагивает версии без Recall'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis') -eq 1 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Этот параметр предназначен для Windows 11.' }; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Click to Do (Windows 11, если доступно)'
        Confirm = $true
        Hint = 'политика ИИ-функции Windows 11; действие зависит от редакции и сборки'
        Test = { if ([Environment]::OSVersion.Version.Build -lt 22000) { return $null }; (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo') -eq 1 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Этот параметр предназначен для Windows 11.' }; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableClickToDo' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить сбор Edge usage data через policy'
        Confirm = $true
        Hint = 'политики Microsoft Edge; применяются при установленном Edge и перезапуске браузера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'MetricsReportingEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'MetricsReportingEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Edge: отключить фоновые приложения и Startup Boost'
        Confirm = $true
        Hint = 'браузер может запускаться медленнее; политики применяются после перезапуска Edge'
        Test = { ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'BackgroundModeEnabled') -eq 0) -and ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'StartupBoostEnabled') -eq 0) }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'BackgroundModeEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'StartupBoostEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить сбор usage statistics'
        Confirm = $true
        Hint = 'политика Google Chrome; если браузер установлен, применяется после его перезапуска'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'MetricsReportingEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'MetricsReportingEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Firefox: отключить telemetry policy'
        Confirm = $true
        Hint = 'политика Mozilla Firefox; применяется при установленном браузере'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' 'DisableTelemetry') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Mozilla\Firefox' 'DisableTelemetry' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить сбор метаданных устройств и автопредложения ПО'
        Confirm = $true
        Hint = 'Windows не будет загружать часть сведений и приложений производителя устройств'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata' 'PreventDeviceMetadataFromNetwork' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Подробный статус входа и завершения работы'
        Confirm = $true
        Hint = 'показывает системные этапы; не ускоряет запуск'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'VerboseStatus') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' 'VerboseStatus' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Проводник Windows 11: компактный режим'
        Confirm = $true
        Hint = 'уменьшает интервалы между элементами Проводника; Windows 11'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'UseCompactMode') -eq 1 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'UseCompactMode' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows 11: классическое контекстное меню Проводника'
        Confirm = $true
        Hint = 'возвращает расширенное меню правой кнопки; перезапусти Проводник'
        Test = { $k='HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32'; try { (Get-Item -LiteralPath $k -ErrorAction Stop).GetValue('') -eq '' } catch { $false } }
        On = { Set-RegValue 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32' '' '' 'String' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Snap Layouts при наведении на разворот'
        Confirm = $true
        Hint = 'меняет поведение привязки окон в Windows 11; остальные способы Snap остаются'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'EnableSnapAssistFlyout') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'EnableSnapAssistFlyout' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить советы и предложения Windows'
        Confirm = $true
        Hint = 'убирает всплывающие советы в Settings и меню Пуск'
        Test = { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'SoftLandingEnabled') -eq 0 }
        On = { Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager' 'SoftLandingEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить CPU Power Throttling'
        Confirm = $true
        Hint = 'повышает активность фоновых приложений и расход энергии; тепловое ограничение не меняет'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff') -eq 1 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Аппаратное планирование GPU (HAGS)'
        Confirm = $true
        Hint = 'Windows 10 2004+ и поддерживаемый GPU; требует перезагрузки, результаты зависят от драйвера'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode') -eq 2 }
        On = { if ([Environment]::OSVersion.Version.Build -lt 19041) { throw 'Требуется Windows 10 версии 2004 или новее.' }; Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' 2 }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Отключить MPO (Multi-Plane Overlay)'
        Confirm = $true
        Hint = 'диагностический обход мерцания/подёргивания на отдельных GPU; требует перезагрузки'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode') -eq 5 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' 'OverlayTestMode' 5 }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'MMCSS: SystemResponsiveness = 0 (экспериментально)'
        Confirm = $true
        Hint = 'Microsoft округляет значения ниже 10 до 20; возможный эффект может быть малым'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Показать значок NumLock при входе'
        Confirm = $true
        Hint = 'начальное состояние клавиатуры; фактический эффект зависит от настроек профиля и устройства'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Keyboard' 'InitialKeyboardIndicators') -eq '2' }
        On = { Set-RegValue 'HKCU:\Control Panel\Keyboard' 'InitialKeyboardIndicators' '2' 'String' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить горячие клавиши специальных возможностей'
        Confirm = $true
        Hint = 'убирает всплывающие диалоги Sticky/Filter/Toggle Keys; доступность функций можно вернуть в Settings'
        Test = { (Get-RegValue 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags') -eq '506' }
        On = { Set-RegValue 'HKCU:\Control Panel\Accessibility\StickyKeys' 'Flags' '506' 'String'; Set-RegValue 'HKCU:\Control Panel\Accessibility\Keyboard Response' 'Flags' '122' 'String'; Set-RegValue 'HKCU:\Control Panel\Accessibility\ToggleKeys' 'Flags' '58' 'String' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу Insider Service (wisvc)'
        Confirm = $true
        Hint = 'только если устройство не участвует в Windows Insider; может влиять на получение сборок'
        Test = { Test-ServiceDisabled 'wisvc' }
        On = { Set-ServiceDisabled 'wisvc' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу Fax'
        Confirm = $true
        Hint = 'отключай только если факс-модем/факс-службы не используются'
        Test = { Test-ServiceDisabled 'Fax' }
        On = { Set-ServiceDisabled 'Fax' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить службу карт MapsBroker'
        Confirm = $true
        Hint = 'отключает синхронизацию офлайн-карт; влияет на приложения, использующие карты офлайн'
        Test = { Test-ServiceDisabled 'MapsBroker' }
        On = { Set-ServiceDisabled 'MapsBroker' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Delivery Optimization P2P service'
        Confirm = $true
        Hint = 'служба DoSvc управляет оптимизацией доставки; выключение может менять загрузку обновлений'
        Test = { Test-ServiceDisabled 'DoSvc' }
        On = { Set-ServiceDisabled 'DoSvc' }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Включить длинные пути Win32'
        Confirm = $true
        Hint = 'разрешает приложениям, поддерживающим long paths, открывать пути длиннее MAX_PATH'
        Test = { (Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled') -eq 1 }
        On = { Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' 'LongPathsEnabled' 1 }
        BulkApply = $false
        Restart = $true
    }
    ,@{
        Name = 'Показать подробный фон входа в Windows'
        Confirm = $true
        Hint = 'отключает размытие фонового изображения экрана входа; Windows 10/11'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'DisableAcrylicBackgroundOnLogon' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Edge: отключить предзагрузку страниц'
        Confirm = $true
        Hint = 'может экономить память/трафик, но ссылки открываются медленнее; перезапусти Edge'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'NetworkPredictionOptions') -eq 2 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'NetworkPredictionOptions' 2 }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить фоновые приложения'
        Confirm = $true
        Hint = 'Chrome полностью завершается после закрытия окон; политика применяется после перезапуска'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'BackgroundModeEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'BackgroundModeEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Chrome: отключить предварительную загрузку страниц'
        Confirm = $true
        Hint = 'экономит трафик/память; может замедлить переход по ссылкам; перезапусти Chrome'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'NetworkPredictionOptions') -eq 2 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Google\Chrome' 'NetworkPredictionOptions' 2 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить аналитику Edge Discover/Copilot'
        Confirm = $true
        Hint = 'снижает сбор контекста страницы Edge; настройки policy зависят от версии браузера'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'HubsSidebarEnabled') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'HubsSidebarEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'DiscoverPageContextEnabled' 0; Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Edge' 'EdgeCopilotEnabled' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Скрыть кнопку Chat на панели задач (Windows 10/11 build dependent)'
        Confirm = $true
        Hint = 'отключает только элемент UI; параметры политики могут не поддерживаться некоторыми сборками'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat' 'ChatIcon') -eq 3 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat' 'ChatIcon' 3 }
        BulkApply = $false
    }

    ,@{
        Name = 'Отключить dmwappushservice (WAP Push)'
        Confirm = $true
        Hint = 'Отключает WAP Push Routing; обычным домашним ПК обычно не нужен.'
        Test = { Test-ServiceDisabled 'dmwappushservice' }
        On = { Set-ServiceDisabled 'dmwappushservice' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить DPS (Diagnostic Policy Service)'
        Confirm = $true
        Hint = 'Уменьшает часть диагностических средств Windows; может усложнить автоматическое устранение неполадок.'
        Test = { Test-ServiceDisabled 'DPS' }
        On = { Set-ServiceDisabled 'DPS' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить WdiServiceHost'
        Confirm = $true
        Hint = 'Останавливает хост диагностических служб Windows.'
        Test = { Test-ServiceDisabled 'WdiServiceHost' }
        On = { Set-ServiceDisabled 'WdiServiceHost' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить WdiSystemHost'
        Confirm = $true
        Hint = 'Останавливает системный хост диагностики Windows.'
        Test = { Test-ServiceDisabled 'WdiSystemHost' }
        On = { Set-ServiceDisabled 'WdiSystemHost' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить PcaSvc (Program Compatibility Assistant)'
        Confirm = $true
        Hint = 'Может мешать подсказкам/исправлениям совместимости старых программ.'
        Test = { Test-ServiceDisabled 'PcaSvc' }
        On = { Set-ServiceDisabled 'PcaSvc' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить PrintNotify'
        Confirm = $true
        Hint = 'Только уведомления принтера; печать обычно остаётся доступна.'
        Test = { Test-ServiceDisabled 'PrintNotify' }
        On = { Set-ServiceDisabled 'PrintNotify' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить TabletInputService'
        Confirm = $true
        Hint = 'Может отключить экранную клавиатуру и рукописный ввод на сенсорных устройствах.'
        Test = { Test-ServiceDisabled 'TabletInputService' }
        On = { Set-ServiceDisabled 'TabletInputService' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить QWAVE'
        Confirm = $true
        Hint = 'Может повлиять на QoS для потокового аудио/видео в сети.'
        Test = { Test-ServiceDisabled 'QWAVE' }
        On = { Set-ServiceDisabled 'QWAVE' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить SharedAccess (Internet Connection Sharing)'
        Confirm = $true
        Hint = 'Отключает общий доступ к Интернету и связанные функции точки доступа Windows.'
        Test = { Test-ServiceDisabled 'SharedAccess' }
        On = { Set-ServiceDisabled 'SharedAccess' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить SSDPSRV (SSDP Discovery)'
        Confirm = $true
        Hint = 'Отключает обнаружение UPnP-устройств в локальной сети.'
        Test = { Test-ServiceDisabled 'SSDPSRV' }
        On = { Set-ServiceDisabled 'SSDPSRV' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить upnphost (UPnP Device Host)'
        Confirm = $true
        Hint = 'Отключает управление UPnP-устройствами; может повлиять на обнаружение устройств.'
        Test = { Test-ServiceDisabled 'upnphost' }
        On = { Set-ServiceDisabled 'upnphost' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Bluetooth Support Service'
        Confirm = $true
        Hint = 'Отключай только если Bluetooth-устройства не используются.'
        Test = { Test-ServiceDisabled 'bthserv' }
        On = { Set-ServiceDisabled 'bthserv' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Bluetooth Audio Gateway'
        Confirm = $true
        Hint = 'Может нарушить работу Bluetooth-гарнитур и hands-free аудио.'
        Test = { Test-ServiceDisabled 'BTAGService' }
        On = { Set-ServiceDisabled 'BTAGService' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить XboxGipSvc'
        Confirm = $true
        Hint = 'Может нарушить поддержку контроллеров Xbox и игровых аксессуаров.'
        Test = { Test-ServiceDisabled 'XboxGipSvc' }
        On = { Set-ServiceDisabled 'XboxGipSvc' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить NVIDIA Telemetry Container'
        Confirm = $true
        Hint = 'NVIDIA only; отключение может повлиять на телеметрию/обновление драйвера.'
        Test = { Test-ServiceDisabled 'NvTelemetryContainer' }
        On = { Set-ServiceDisabled 'NvTelemetryContainer' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Error Reporting service'
        Confirm = $true
        Hint = 'Отключает отправку диагностических crash reports; сбор локальных данных может измениться.'
        Test = { Test-ServiceDisabled 'WerSvc' }
        On = { Set-ServiceDisabled 'WerSvc' }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить Windows Error Reporting через policy'
        Confirm = $true
        Hint = 'Останавливает отправку error reports по policy; локальные события могут сохраниться.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows Update: не получать драйверы вместе с quality updates'
        Confirm = $true
        Hint = 'Обновления Windows остаются включены; драйверы нужно обновлять отдельно.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'ExcludeWUDriversInQualityUpdate' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows Update: не перезагружать автоматически при входе пользователя'
        Confirm = $true
        Hint = 'Policy может игнорироваться отдельными версиями; Active Hours остаётся штатным способом.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers' 1 }
        BulkApply = $false
    }
    ,@{
        Name = 'Windows 11: отключить Widgets policy'
        Confirm = $true
        Hint = 'Скрывает/ограничивает Widgets на поддерживаемых редакциях и сборках Windows 11.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests') -eq 0 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0 }
        BulkApply = $false
    }
    ,@{
        Name = 'Отключить экран блокировки policy'
        Confirm = $true
        Hint = 'На части редакций Windows 10/11 policy может игнорироваться.'
        Test = { (Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen') -eq 1 }
        On = { Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization' 'NoLockScreen' 1 }
        BulkApply = $false
    }
)

function Invoke-ExperimentalMenu {
    Write-Host 'Экспериментальные изменения защиты недоступны в резервном режиме: безопасный точный откат не подтверждён.' -ForegroundColor Yellow
    Read-Host 'Enter — назад в меню' | Out-Null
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
        $count = if ($cat.Experimental) { 0 } else { $cat.Indexes.Count }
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
    Write-Host '  Перед применением сохраняется снимок поддерживаемых настроек.' -ForegroundColor DarkGray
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
            try { if (-not $t.Unavailable) { $testState = & $t.Test } } catch { }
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
    try {
        if ($script:Entries.ContainsKey([string]$Index)) {
            if ($t.Confirm -and ((Read-Host "Откатить $($t.Name)? (Д/н)").Trim().ToLowerInvariant() -notin @('д','да','y','yes'))) { return }
            Restore-Tweak $Index
            Write-Host "Восстановлено и проверено: $($t.Name)" -ForegroundColor Green
        } else {
            if ($t.Unavailable) { throw $t.Unavailable }
            $state = & $t.Test
            if ($null -eq $state) { throw 'Пункт недоступен или его состояние не удалось проверить.' }
            if ($state) { throw 'Параметр уже включён. Нечего откатывать: снимок отсутствует.' }
            if ($t.Confirm -and ((Read-Host "Применить $($t.Name)? (Д/н)").Trim().ToLowerInvariant() -notin @('д','да','y','yes'))) { return }
            Apply-Tweak $Index
            Write-Host "Применено и проверено: $($t.Name)" -ForegroundColor Green
        }
        if ($t.Restart) { Write-Host 'Для полного применения может потребоваться перезагрузка Windows.' -ForegroundColor Yellow }
    } catch { Write-Host $_ -ForegroundColor Yellow }
    Read-Host 'Enter — назад в меню' | Out-Null
}

function Invoke-TweakBatch {
    param([int[]]$Indexes)
    $applied = 0
    $already = 0
    $skipped = 0
    $failed = 0
    foreach ($index in $Indexes) {
        $t = $Tweaks[$index]
        try {
            if ($t.BulkApply -eq $false -or $t.Unavailable -or $script:Entries.ContainsKey([string]$index)) { $skipped++; continue }
            $state = & $t.Test
            if ($null -eq $state) { $skipped++; continue }
            if ($state) { $already++; continue }
            Apply-Tweak $index
            $applied++
        } catch {
            $failed++
            Write-Host "Ошибка — $($t.Name): $($_.Exception.Message)" -ForegroundColor Red
        }
    }
    $color = if ($failed -gt 0) { 'Yellow' } else { 'Green' }
    Write-Host "Применено и проверено: $applied; уже включено: $already; пропущено: $skipped; ошибок: $failed." -ForegroundColor $color
}

function Invoke-ApplyAll {
    Write-Host 'Будут изменены обычные поддерживаемые параметры Windows, в том числе настройки интерфейса и приватности.' -ForegroundColor Yellow
    if ((Read-Host 'Для подтверждения введи ВСЕ').Trim().ToUpperInvariant() -ne 'ВСЕ') { return }
    Invoke-TweakBatch (0..($Tweaks.Count - 1))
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
            Invoke-TweakBatch @(0,1,3,4,5)
        }
        Read-Host 'Enter — назад в меню' | Out-Null
        continue
    }
    if ($choice -match '^\d+$' -and [int]$choice -ge 1 -and [int]$choice -le $Categories.Count) {
        Invoke-CategoryMenu ([int]$choice - 1)
    }
}

$script:JournalLock.Dispose()
Clear-Host
Write-Host 'Готово.' -ForegroundColor Green

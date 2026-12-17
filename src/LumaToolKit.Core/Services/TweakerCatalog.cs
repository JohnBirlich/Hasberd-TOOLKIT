using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Declarative catalog of all Win10Tweaker tweaks (full port).
/// Profiles: Common = visible to Basic and Advanced; Advanced = Advanced-only.
/// Dangerous = separate gated section (never bulk-applied).
/// </summary>
public static class TweakerCatalog
{
    public static IReadOnlyList<TweakerCategoryDefinition> Categories { get; } = new List<TweakerCategoryDefinition>
    {
        new() { Id = "privacy",   Name = "Приватность и рекомендации",        Hint = "Реклама, советы, телеметрия, разрешения приложений",            DefaultScope = TweakerProfileScope.Common },
        new() { Id = "context",   Name = "Контекстное меню",                   Hint = "Меню рабочего стола и Проводника",                              DefaultScope = TweakerProfileScope.Common },
        new() { Id = "explorer",  Name = "Проводник и интерфейс",             Hint = "Проводник, панель задач, внешний вид, меню",                    DefaultScope = TweakerProfileScope.Common },
        new() { Id = "gaming",    Name = "Игры и производительность",         Hint = "Game Mode, Game DVR, визуальные эффекты, мышь",                 DefaultScope = TweakerProfileScope.Common },
        new() { Id = "system",    Name = "Система, питание и службы",         Hint = "Службы, питание, накопители, поиск",                            DefaultScope = TweakerProfileScope.Advanced },
        new() { Id = "network",   Name = "Сеть и задержка",                   Hint = "MMCSS и сетевые параметры (экспериментально, проверяйте сами)",  DefaultScope = TweakerProfileScope.Advanced },
        new() { Id = "qwik_privacy",  Name = "Дополнительно: приватность и браузеры", Hint = "Буфер обмена, AI, политики браузеров, метаданные",       DefaultScope = TweakerProfileScope.Advanced },
        new() { Id = "qwik_perf",     Name = "Дополнительно: производительность и UI", Hint = "GPU/CPU scheduling, проводник, горячие клавиши, питание", DefaultScope = TweakerProfileScope.Advanced },
        new() { Id = "qwik_services", Name = "Дополнительно: службы",          Hint = "Отключение отдельных служб Windows/производителей",             DefaultScope = TweakerProfileScope.Advanced },
        new() { Id = "dangerous", Name = "Защита и восстановление (опасные)", Hint = "Defender, SmartScreen, UAC, восстановление, Windows Update, BCD", IsDangerous = true, DefaultScope = TweakerProfileScope.Advanced },
    };

    private static TweakerDefinition Reg(
        string id, string name, string hint, string category, TweakerProfileScope scope,
        bool confirm, bool bulkApply, bool restart, int? minBuild,
        params RegistryTweakEntry[] entries)
        => new()
        {
            Id = id, Name = name, Hint = hint, CategoryId = category, Scope = scope,
            DangerLevel = confirm ? TweakerDangerLevel.Confirm : TweakerDangerLevel.Normal,
            BulkApply = bulkApply, RequiresRestart = restart, MinimumBuild = minBuild,
            Kind = TweakerKind.Registry, RegistryEntries = entries
        };

    private static TweakerDefinition Svc(
        string id, string name, string hint, string category, TweakerProfileScope scope,
        bool confirm, bool bulkApply, string defaultStartup, params string[] services)
        => new()
        {
            Id = id, Name = name, Hint = hint, CategoryId = category, Scope = scope,
            DangerLevel = confirm ? TweakerDangerLevel.Confirm : TweakerDangerLevel.Normal,
            BulkApply = bulkApply,
            Kind = TweakerKind.ServiceDisable,
            ServiceEntries = services.Select(s => new ServiceTweakEntry { ServiceName = s, DefaultStartupType = defaultStartup }).ToList()
        };

    private static RegistryTweakEntry D(string path, string name, int on, int off, TweakerOffAction offAction = TweakerOffAction.SetValue)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.DWord, OnValue = on, OffAction = offAction, OffValue = off, OffKind = TweakerRegistryValueKind.DWord };
    private static RegistryTweakEntry DRemove(string path, string name, int on)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.DWord, OnValue = on, OffAction = TweakerOffAction.Remove };
    private static RegistryTweakEntry DRestoreRemove(string path, string name, int on)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.DWord, OnValue = on, OffAction = TweakerOffAction.RestoreOriginalOrRemove };
    private static RegistryTweakEntry DRestoreSet(string path, string name, int on, int offDefault)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.DWord, OnValue = on, OffAction = TweakerOffAction.RestoreOriginalOrSetDefault, OffValue = offDefault, OffKind = TweakerRegistryValueKind.DWord };
    private static RegistryTweakEntry DOnUInt(string path, string name, uint onUInt, int offDefault)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.DWord, OnDWordUInt = onUInt, OffAction = TweakerOffAction.RestoreOriginalOrSetDefault, OffValue = offDefault, OffKind = TweakerRegistryValueKind.DWord };
    private static RegistryTweakEntry S(string path, string name, string on, string off, TweakerOffAction offAction = TweakerOffAction.SetValue)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.String, OnValue = on, OffAction = offAction, OffValue = off, OffKind = TweakerRegistryValueKind.String };
    private static RegistryTweakEntry SRestoreRemove(string path, string name, string on)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.String, OnValue = on, OffAction = TweakerOffAction.RestoreOriginalOrRemove, OffKind = TweakerRegistryValueKind.String };
    private static RegistryTweakEntry SRestoreSet(string path, string name, string on, string offDefault)
        => new() { Path = path, Name = name, Kind = TweakerRegistryValueKind.String, OnValue = on, OffAction = TweakerOffAction.RestoreOriginalOrSetDefault, OffValue = offDefault, OffKind = TweakerRegistryValueKind.String };

    public static IReadOnlyList<TweakerDefinition> Tweaks { get; } = Build();

    public static bool IsBuildSupported(TweakerDefinition tweak, int build)
        => build >= (tweak.MinimumBuild ?? 10240) && (tweak.Id switch
        {
            "news_interests" => build < 22000,
            // This changes the old taskbar control, not the standalone Copilot app.
            "copilot_button" => build < 26100,
            // The Chat taskbar integration was retired in the Windows 11 23H2 baseline.
            "windows_chat_icon" => build < 22631,
            _ => true
        });

    public static string DisplaySection(TweakerDefinition tweak) => tweak.CategoryId switch
    {
        "privacy" or "qwik_privacy" => "privacy",
        "explorer" => "appearance",
        "context" => "context",
        "qwik_perf" when tweak.Id is "windows_chat_icon" or "widgets_policy" or "lockscreen_policy" or "verbose_logon_bg"
            => "appearance",
        "dangerous" => "dangerous",
        _ => "system"
    };

    private static IReadOnlyList<TweakerDefinition> Build()
    {
        var list = new List<TweakerDefinition>();

        list.Add(Reg("ads_recommendations","Реклама, подсказки и рекомендации Windows","Отключает рекламный ID, персонализированные советы и часть предложений в меню Пуск","privacy",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo","Enabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Privacy","TailoredExperiencesWithDiagnosticDataEnabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338388Enabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-338389Enabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SubscribedContent-353698Enabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SystemPaneSuggestionsEnabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SilentInstalledAppsEnabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SoftLandingEnabled",0,1)));
        list.Add(Reg("delivery_optimization_p2p","Раздача обновлений другим ПК","Запрещает peer-to-peer раздачу обновлений; получение обновлений Windows остаётся включённым","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization","DODownloadMode",0)));
        list.Add(Reg("background_uwp_apps","Фоновая работа приложений UWP","Ограничивает фоновые приложения для текущего пользователя; уведомления отдельных приложений могут измениться","privacy",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications","GlobalUserDisabled",1,0),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Search","BackgroundAppGlobalToggle",0,1)));
        list.Add(Reg("bing_search_suggestions","Подсказки Bing в поиске Windows","Убирает веб-предложения в поиске меню Пуск; локальный поиск остаётся доступен","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRemove(@"HKCU:\Software\Policies\Microsoft\Windows\Explorer","DisableSearchBoxSuggestions",1)));
        list.Add(Reg("consumer_features","Отключить потребительские приложения Microsoft","Уменьшает автоматические рекомендации и установку промо-приложений","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent","DisableWindowsConsumerFeatures",1)));
        list.Add(Reg("news_interests","Панель задач: отключить «Новости и интересы»","Скрывает ленту Windows 10; применяется политикой для компьютера","privacy",TweakerProfileScope.Common,false,true,false,19041,
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Dsh","AllowNewsAndInterests",0)));
        list.Add(Reg("lockscreen_tips","Отключить советы Windows на экране блокировки","Выключает контент Spotlight-подсказок на экране блокировки","privacy",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","RotatingLockScreenEnabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","RotatingLockScreenOverlayEnabled",0,1)));
        list.Add(Reg("telemetry_min","Минимальный уровень диагностических данных","Задаёт минимальный поддерживаемый уровень; телеметрию полностью не отключает","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection","AllowTelemetry",1)));
        list.Add(Reg("activity_history_sync","Отключить синхронизацию журнала активности","Ограничивает публикацию и передачу активности между устройствами","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System","PublishUserActivities",0),
            DRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System","UploadUserActivities",0)));
        list.Add(Reg("toast_notifications","Отключить всплывающие уведомления Windows","Выключает системные toast-уведомления; может скрыть полезные оповещения приложений","privacy",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications","ToastEnabled",0,1)));
        list.Add(Reg("storage_sense","Включить Контроль памяти (Storage Sense)","Включает штатную функцию очистки; сроки удаления файлов можно настроить в Параметрах","privacy",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy","01",1,0)));
        list.Add(Reg("app_diagnostics_access","Ограничить доступ приложений к диагностике","Запрещает приложениям доступ к диагностическим данным текущего пользователя","privacy",TweakerProfileScope.Common,false,true,false,null,
            SRestoreRemove(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\appDiagnostics","Value","Deny")));
        list.Add(Reg("location_access","Запретить приложениям доступ к местоположению","Отключает геолокацию для приложений текущего пользователя; может повлиять на карты и погоду","privacy",TweakerProfileScope.Common,true,false,false,null,
            SRestoreRemove(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location","Value","Deny")));
        list.Add(Reg("start_track_progs","Отключить учёт запуска приложений в меню Пуск","Ограничивает персонализацию списка часто используемых приложений","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","Start_TrackProgs",0,1)));
        list.Add(Reg("feedback_frequency","Снизить частоту запросов обратной связи","Ограничивает системные запросы Windows на отправку отзывов","privacy",TweakerProfileScope.Common,false,true,false,null,
            DRestoreRemove(@"HKCU:\Software\Microsoft\Siuf\Rules","NumberOfSIUFInPeriod",0)));
        list.Add(Reg("copilot_button","Windows 11: скрыть кнопку Copilot","Доступно только на Windows 11; скрывает кнопку на панели задач","privacy",TweakerProfileScope.Common,false,true,false,22621,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ShowCopilotButton",0,1)));
        list.Add(Reg("windows_tips_softlanding","Отключить советы и предложения Windows","Убирает всплывающие советы в Settings и меню Пуск","privacy",TweakerProfileScope.Common,true,false,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager","SoftLandingEnabled",0,1)));
        list.Add(Reg("show_file_extensions","Проводник: показывать расширения файлов","Например, будет видно .txt, .exe и .jpg","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","HideFileExt",0,1)));
        list.Add(Reg("explorer_open_this_pc","Проводник: открывать «Этот компьютер»","Вместо раздела быстрого доступа","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","LaunchTo",1,2)));
        list.Add(Reg("menu_show_delay","Ускорить открытие меню","MenuShowDelay: 400 → 20 мс","explorer",TweakerProfileScope.Common,false,true,false,null,
            S(@"HKCU:\Control Panel\Desktop","MenuShowDelay","20","400")));
        list.Add(Reg("dark_mode","Тёмный режим Windows и приложений","Переключает штатные темы Windows; может потребоваться перезапуск приложений","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",0,1)));
        list.Add(Reg("minimize_animation","Отключить анимацию сворачивания окон","Не меняет драйверы, службы или параметры безопасности","explorer",TweakerProfileScope.Common,false,true,false,null,
            S(@"HKCU:\Control Panel\Desktop\WindowMetrics","MinAnimate","0","1")));
        list.Add(Reg("show_hidden_files","Проводник: показывать скрытые файлы","Показывает скрытые элементы; защищённые системные файлы не раскрывает","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","Hidden",1,2)));
        list.Add(Reg("hide_recent_files","Проводник: скрыть недавние файлы и папки","Убирает недавнее из быстрого доступа; историю файлов не удаляет","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer","ShowRecent",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer","ShowFrequent",0,1)));
        list.Add(Reg("disable_transparency","Отключить прозрачность интерфейса","Может немного снизить графические эффекты; меняет только оформление","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",0,1)));
        list.Add(Reg("taskbar_animations","Отключить анимацию панели задач","Выключает анимацию значков и элементов панели задач","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","TaskbarAnimations",0,1)));
        list.Add(Reg("full_path_title","Проводник: полный путь в заголовке окна","Показывает полный путь текущей папки в заголовке Проводника","explorer",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState","ShowFullPath",1,0)));
        list.Add(Reg("aero_peek","Отключить Aero Peek","Отключает предпросмотр рабочего стола при наведении на кнопку «Свернуть все окна»","explorer",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\DWM","EnableAeroPeek",0,1)));
        list.Add(Reg("recent_docs_jumplists","Отключить недавние документы в списках переходов","Не сохраняет недавно открытые документы в Jump Lists","explorer",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","Start_TrackDocs",0,1)));
        list.Add(Reg("sync_provider_notifications","Проводник: скрыть уведомления поставщиков синхронизации","Скрывает OneDrive и другие информационные сообщения в Проводнике","explorer",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ShowSyncProviderNotifications",0,1)));
        list.Add(Reg("hide_search_box","Панель задач: скрыть поле поиска","Скрывает поле поиска; поиск Windows остаётся доступен через Win+S","explorer",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Search","SearchboxTaskbarMode",0,2)));
        list.Add(Reg("search_highlights","Отключить Search Highlights","Убирает тематические подсказки в поиске Windows; локальный поиск остаётся доступен","explorer",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\SearchSettings","IsDynamicSearchBoxEnabled",0,1)));
        list.Add(Reg("verbose_logon","Подробный статус входа и завершения работы","Показывает системные этапы; не ускоряет запуск","explorer",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System","VerboseStatus",1)));
        list.Add(Reg("explorer_compact_mode","Проводник Windows 11: компактный режим","Уменьшает интервалы между элементами Проводника; Windows 11","explorer",TweakerProfileScope.Advanced,true,false,false,22000,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","UseCompactMode",1,0)));
        list.Add(Reg("classic_context_menu","Windows 11: классическое контекстное меню Проводника","Возвращает расширенное меню правой кнопки; перезапусти Проводник","context",TweakerProfileScope.Advanced,true,false,false,22000,
            new RegistryTweakEntry { Path = @"HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", Name = "", Kind = TweakerRegistryValueKind.String, OnValue = "", OffAction = TweakerOffAction.RestoreOriginalOrRemove, OffKind = TweakerRegistryValueKind.String }));
        list.Add(Reg("snap_assist_flyout","Отключить Snap Layouts при наведении на разворот","Меняет поведение привязки окон в Windows 11; остальные способы Snap остаются","explorer",TweakerProfileScope.Advanced,true,false,false,22000,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","EnableSnapAssistFlyout",0,1)));
        list.Add(Reg("xbox_game_dvr","Игровая запись Xbox Game Bar / Game DVR","Выключает фоновую запись и захват клипов; саму Game Bar не удаляет","gaming",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\System\GameConfigStore","GameDVR_Enabled",0,1),
            D(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR","AppCaptureEnabled",0,1)));
        list.Add(Reg("game_mode","Включить игровой режим Windows","Штатный Game Mode; не обещает прирост FPS, проверяй на своей системе","gaming",TweakerProfileScope.Common,false,true,false,null,
            D(@"HKCU:\Software\Microsoft\GameBar","AutoGameModeEnabled",1,0),
            D(@"HKCU:\Software\Microsoft\GameBar","AllowAutoGameMode",1,0)));
        list.Add(Reg("disable_mouse_acceleration","Отключить ускорение мыши","Делает перемещение указателя более предсказуемым; может не подойти всем","gaming",TweakerProfileScope.Common,false,true,false,null,
            S(@"HKCU:\Control Panel\Mouse","MouseSpeed","0","1"),
            S(@"HKCU:\Control Panel\Mouse","MouseThreshold1","0","6"),
            S(@"HKCU:\Control Panel\Mouse","MouseThreshold2","0","10")));
        list.Add(Reg("gamebar_startup_tips","Game Bar: отключить стартовые подсказки","Убирает приветственные подсказки Xbox Game Bar","gaming",TweakerProfileScope.Common,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\GameBar","ShowStartupPanel",0,1),
            DRestoreSet(@"HKCU:\Software\Microsoft\GameBar","GamePanelStartupTipIndex",3,0)));
        list.Add(Reg("visual_fx_performance","Визуальные эффекты: профиль максимальной производительности","Отключает часть анимаций и эффектов; внешний вид Windows станет проще","gaming",TweakerProfileScope.Advanced,false,true,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects","VisualFXSetting",2,0)));
        list.Add(Svc("svc_sysmain","Служба SysMain: отключить","Экспериментально; отключение SysMain не гарантирует ускорения","system",TweakerProfileScope.Advanced,false,false,"Automatic","SysMain"));
        list.Add(Svc("svc_wsearch","Служба Windows Search: отключить индексирование","Уменьшает индексирование, но ухудшает поиск в меню Пуск и Проводнике","system",TweakerProfileScope.Advanced,false,false,"Automatic","WSearch"));
        list.Add(Svc("svc_diagtrack","DiagTrack: отключить службу телеметрии","Может ограничить часть диагностики Windows; не отключает обновления","system",TweakerProfileScope.Advanced,false,false,"Manual","DiagTrack"));
        list.Add(Svc("svc_xbox","Службы Xbox: отключить компоненты Xbox Live","Может нарушить вход Xbox Live, синхронизацию сохранений и сетевые функции игр","system",TweakerProfileScope.Advanced,false,false,"Manual","XblAuthManager","XblGameSave","XboxNetApiSvc"));
        list.Add(new TweakerDefinition { Id="power_high_performance", Name="План питания: высокая производительность", Hint="На ноутбуке увеличивает расход энергии; эффект на FPS зависит от системы", CategoryId="system", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Confirm, BulkApply=false, Kind=TweakerKind.PowerPlanHighPerformance });
        list.Add(new TweakerDefinition { Id="disable_hibernation", Name="Отключить гибернацию", Hint="Удаляет hiberfil.sys; быстрый запуск также может перестать работать", CategoryId="system", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Confirm, BulkApply=false, Kind=TweakerKind.HibernationDisable });
        list.Add(Reg("disable_fast_startup","Отключить быстрый запуск Windows","Может увеличить время загрузки; требует перезагрузки для полного эффекта","system",TweakerProfileScope.Advanced,true,false,true,null,
            DRestoreSet(@"HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power","HiberbootEnabled",0,1)));
        list.Add(Reg("net_mmcss_throttling","Сеть: отключить multimedia throttling","Экспериментальный MMCSS-параметр; сравни результаты до и после, ping может не измениться","network",TweakerProfileScope.Advanced,true,false,false,null,
            DOnUInt(@"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile","NetworkThrottlingIndex",0xFFFFFFFFu,10)));
        list.Add(Reg("net_mmcss_responsiveness_10","Сеть: MMCSS SystemResponsiveness = 10","Меняет резерв CPU для мультимедийных задач; не является прямой настройкой ping","network",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreSet(@"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile","SystemResponsiveness",10,20)));
        list.Add(Reg("clipboard_history","Буфер обмена: отключить историю","Отключает локальную историю скопированного; текущий буфер продолжит работать","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Clipboard","EnableClipboardHistory",0,1)));
        list.Add(Reg("clipboard_cloud_sync","Буфер обмена: отключить синхронизацию между устройствами","Не передаёт элементы буфера обмена через учётную запись Microsoft","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreSet(@"HKCU:\Software\Microsoft\Clipboard","EnableCloudClipboard",0,1)));
        list.Add(Reg("feedback_scheduled","Отключить подсказки Windows Feedback","Убирает запросы на отправку отзывов; диагностические журналы не очищает","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKCU:\Software\Microsoft\Siuf\Rules","PeriodInNanoSeconds",0)));
        list.Add(Reg("windows_recall","Отключить Windows Recall (Windows 11, если доступно)","Политика Windows 11; не удаляет компонент и не затрагивает версии без Recall","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,26100,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI","DisableAIDataAnalysis",1)));
        list.Add(Reg("click_to_do","Отключить Click to Do (Windows 11, если доступно)","Политика ИИ-функции Windows 11; действие зависит от редакции и сборки","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,26100,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI","DisableClickToDo",1)));
        list.Add(Reg("edge_usage_data","Отключить сбор Edge usage data через policy","Политики Microsoft Edge; применяются при установленном Edge и перезапуске браузера","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","MetricsReportingEnabled",0)));
        list.Add(Reg("edge_background_startup_boost","Edge: отключить фоновые приложения и Startup Boost","Браузер может запускаться медленнее; политики применяются после перезапуска Edge","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","BackgroundModeEnabled",0),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","StartupBoostEnabled",0)));
        list.Add(Reg("chrome_usage_stats","Chrome: отключить сбор usage statistics","Политика Google Chrome; если браузер установлен, применяется после его перезапуска","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Google\Chrome","MetricsReportingEnabled",0)));
        list.Add(Reg("firefox_telemetry","Firefox: отключить telemetry policy","Политика Mozilla Firefox; применяется при установленном браузере","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Mozilla\Firefox","DisableTelemetry",1)));
        list.Add(Reg("device_metadata","Отключить сбор метаданных устройств и автопредложения ПО","Windows не будет загружать часть сведений и приложений производителя устройств","qwik_privacy",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata","PreventDeviceMetadataFromNetwork",1)));
        list.Add(Reg("cpu_power_throttling","Отключить CPU Power Throttling","Повышает активность фоновых приложений и расход энергии; тепловое ограничение не меняет","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling","PowerThrottlingOff",1)));
        list.Add(Reg("gpu_hags","Аппаратное планирование GPU (HAGS)","Windows 10 2004+ и поддерживаемый GPU; требует перезагрузки, результаты зависят от драйвера","qwik_perf",TweakerProfileScope.Advanced,true,false,true,19041,
            DRestoreRemove(@"HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers","HwSchMode",2)));
        list.Add(Reg("dwm_mpo","Отключить MPO (Multi-Plane Overlay)","Диагностический обход мерцания/подёргивания на отдельных GPU; требует перезагрузки","qwik_perf",TweakerProfileScope.Advanced,true,false,true,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Microsoft\Windows\Dwm","OverlayTestMode",5)));
        list.Add(Reg("mmcss_responsiveness_0","MMCSS: SystemResponsiveness = 0 (экспериментально)","Microsoft округляет значения ниже 10 до 20; возможный эффект может быть малым","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreSet(@"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile","SystemResponsiveness",0,20)));
        list.Add(Reg("numlock_on","Показать значок NumLock при входе","Начальное состояние клавиатуры; фактический эффект зависит от настроек профиля и устройства","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            SRestoreSet(@"HKCU:\Control Panel\Keyboard","InitialKeyboardIndicators","2","0")));
        list.Add(Reg("accessibility_hotkeys","Отключить горячие клавиши специальных возможностей","Убирает всплывающие диалоги Sticky/Filter/Toggle Keys; доступность функций можно вернуть в Settings","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            SRestoreSet(@"HKCU:\Control Panel\Accessibility\StickyKeys","Flags","506","510"),
            SRestoreSet(@"HKCU:\Control Panel\Accessibility\Keyboard Response","Flags","122","126"),
            SRestoreSet(@"HKCU:\Control Panel\Accessibility\ToggleKeys","Flags","58","62")));
        list.Add(Reg("long_paths","Включить длинные пути Win32","Разрешает приложениям, поддерживающим long paths, открывать пути длиннее MAX_PATH","qwik_perf",TweakerProfileScope.Advanced,true,false,true,null,
            DRestoreSet(@"HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem","LongPathsEnabled",1,0)));
        list.Add(Reg("verbose_logon_bg","Показать подробный фон входа в Windows","Отключает размытие фонового изображения экрана входа; Windows 10/11","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System","DisableAcrylicBackgroundOnLogon",1)));
        list.Add(Reg("edge_prerender","Edge: отключить предзагрузку страниц","Может экономить память/трафик, но ссылки открываются медленнее; перезапусти Edge","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","NetworkPredictionOptions",2)));
        list.Add(Reg("chrome_background","Chrome: отключить фоновые приложения","Chrome полностью завершается после закрытия окон; политика применяется после перезапуска","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Google\Chrome","BackgroundModeEnabled",0)));
        list.Add(Reg("chrome_prediction","Chrome: отключить предварительную загрузку страниц","Экономит трафик/память; может замедлить переход по ссылкам; перезапусти Chrome","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Google\Chrome","NetworkPredictionOptions",2)));
        list.Add(Reg("edge_discover_copilot","Отключить аналитику Edge Discover/Copilot","Снижает сбор контекста страницы Edge; настройки policy зависят от версии браузера","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","HubsSidebarEnabled",0),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","DiscoverPageContextEnabled",0),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","EdgeCopilotEnabled",0)));
        list.Add(Reg("windows_chat_icon","Скрыть кнопку Chat на панели задач (Windows 10/11 build dependent)","Отключает только элемент UI; параметры политики могут не поддерживаться некоторыми сборками","qwik_perf",TweakerProfileScope.Advanced,true,false,false,22000,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Chat","ChatIcon",3)));
        list.Add(Reg("wu_exclude_drivers","Windows Update: не получать драйверы вместе с quality updates","Обновления Windows остаются включены; драйверы нужно обновлять отдельно","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate","ExcludeWUDriversInQualityUpdate",1)));
        list.Add(Reg("wu_no_auto_reboot","Windows Update: не перезагружать автоматически при входе пользователя","Policy может игнорироваться отдельными версиями; Active Hours остаётся штатным способом","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU","NoAutoRebootWithLoggedOnUsers",1)));
        list.Add(Reg("widgets_policy","Windows 11: отключить Widgets policy","Скрывает/ограничивает Widgets на поддерживаемых редакциях и сборках Windows 11","qwik_perf",TweakerProfileScope.Advanced,true,false,false,22000,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Dsh","AllowNewsAndInterests",0)));
        list.Add(Reg("lockscreen_policy","Отключить экран блокировки policy","На части редакций Windows 10/11 policy может игнорироваться","qwik_perf",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization","NoLockScreen",1)));
        list.Add(Svc("svc_dmwappush","Отключить dmwappushservice (WAP Push)","Отключает WAP Push Routing; обычным домашним ПК обычно не нужен.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","dmwappushservice"));
        list.Add(Svc("svc_dps","Отключить DPS (Diagnostic Policy Service)","Уменьшает часть диагностических средств Windows; может усложнить автоматическое устранение неполадок.","qwik_services",TweakerProfileScope.Advanced,true,false,"Automatic","DPS"));
        list.Add(Svc("svc_wdiservicehost","Отключить WdiServiceHost","Останавливает хост диагностических служб Windows.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","WdiServiceHost"));
        list.Add(Svc("svc_wdisystemhost","Отключить WdiSystemHost","Останавливает системный хост диагностики Windows.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","WdiSystemHost"));
        list.Add(Svc("svc_pcasvc","Отключить PcaSvc (Program Compatibility Assistant)","Может мешать подсказкам/исправлениям совместимости старых программ.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","PcaSvc"));
        list.Add(Svc("svc_printnotify","Отключить PrintNotify","Только уведомления принтера; печать обычно остаётся доступна.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","PrintNotify"));
        list.Add(Svc("svc_tabletinput","Отключить TabletInputService","Может отключить экранную клавиатуру и рукописный ввод на сенсорных устройствах.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","TabletInputService"));
        list.Add(Svc("svc_qwave","Отключить QWAVE","Может повлиять на QoS для потокового аудио/видео в сети.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","QWAVE"));
        list.Add(Svc("svc_sharedaccess","Отключить SharedAccess (Internet Connection Sharing)","Отключает общий доступ к Интернету и связанные функции точки доступа Windows.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","SharedAccess"));
        list.Add(Svc("svc_ssdpsrv","Отключить SSDPSRV (SSDP Discovery)","Отключает обнаружение UPnP-устройств в локальной сети.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","SSDPSRV"));
        list.Add(Svc("svc_upnphost","Отключить upnphost (UPnP Device Host)","Отключает управление UPnP-устройствами; может повлиять на обнаружение устройств.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","upnphost"));
        list.Add(Svc("svc_bthserv","Отключить Bluetooth Support Service","Отключай только если Bluetooth-устройства не используются.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","bthserv"));
        list.Add(Svc("svc_btag","Отключить Bluetooth Audio Gateway","Может нарушить работу Bluetooth-гарнитур и hands-free аудио.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","BTAGService"));
        list.Add(Svc("svc_xboxgip","Отключить XboxGipSvc","Может нарушить поддержку контроллеров Xbox и игровых аксессуаров.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","XboxGipSvc"));
        list.Add(Svc("svc_nvtelemetry","Отключить NVIDIA Telemetry Container","NVIDIA only; отключение может повлиять на телеметрию/обновление драйвера.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","NvTelemetryContainer"));
        list.Add(Svc("svc_wersvc","Отключить Windows Error Reporting service","Отключает отправку диагностических crash reports; сбор локальных данных может измениться.","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","WerSvc"));
        list.Add(Reg("wer_policy","Отключить Windows Error Reporting через policy","Останавливает отправку error reports по policy; локальные события могут сохраниться","qwik_services",TweakerProfileScope.Advanced,true,false,false,null,
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting","Disabled",1)));
        list.Add(Svc("svc_wisvc","Отключить службу Insider Service (wisvc)","Только если устройство не участвует в Windows Insider; может влиять на получение сборок","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","wisvc"));
        list.Add(Svc("svc_fax","Отключить службу Fax","Отключай только если факс-модем/факс-службы не используются","qwik_services",TweakerProfileScope.Advanced,true,false,"Manual","Fax"));
        list.Add(Svc("svc_mapsbroker","Отключить службу карт MapsBroker","Отключает синхронизацию офлайн-карт; влияет на приложения, использующие карты офлайн","qwik_services",TweakerProfileScope.Advanced,true,false,"Automatic","MapsBroker"));
        list.Add(Svc("svc_dosvc","Отключить Delivery Optimization P2P service","Служба DoSvc управляет оптимизацией доставки; выключение может менять загрузку обновлений","qwik_services",TweakerProfileScope.Advanced,true,false,"Automatic","DoSvc"));
        list.Add(new TweakerDefinition { Id="danger_defender_realtime", Name="Microsoft Defender: отключить защиту в реальном времени", Hint="Tamper Protection может блокировать настройку; проверяй фактический статус", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, Kind=TweakerKind.DefenderRealtimeDisable });
        list.Add(new TweakerDefinition { Id="danger_smartscreen", Name="SmartScreen: отключить проверки Windows и Edge", Hint="Ослабляет защиту от скачанных вредоносных файлов и сайтов", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, Kind=TweakerKind.Registry, RegistryEntries = new List<RegistryTweakEntry>{
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System","EnableSmartScreen",0),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","SmartScreenEnabled",0),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Edge","SmartScreenPuaEnabled",0),
            SRestoreRemove(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer","SmartScreenEnabled","Off"),
        } });
        list.Add(new TweakerDefinition { Id="danger_uac", Name="UAC: отключить контроль учётных записей", Hint="Снижает защиту от несанкционированных изменений; требуется перезагрузка", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, RequiresRestart=true, Kind=TweakerKind.Registry, RegistryEntries = new List<RegistryTweakEntry>{
            DRestoreRemove(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System","EnableLUA",0),
        } });
        list.Add(new TweakerDefinition { Id="danger_system_restore", Name="System Restore: отключить защиту и создание точек", Hint="Не удаляет уже созданные точки, но отключает System Restore; требуется перезагрузка", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, RequiresRestart=true, Kind=TweakerKind.SystemRestoreDisable, RegistryEntries = new List<RegistryTweakEntry>{
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore","DisableSR",1),
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore","DisableConfig",1),
        } });
        list.Add(new TweakerDefinition { Id="danger_windows_update_block", Name="Windows Update: блокировать автообновления и службы", Hint="Может оставить систему без обновлений безопасности; Windows может восстановить службы", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, RequiresRestart=true, Kind=TweakerKind.WindowsUpdateBlock, RegistryEntries = new List<RegistryTweakEntry>{
            DRestoreRemove(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU","NoAutoUpdate",1),
        }, ServiceEntries = new List<ServiceTweakEntry>{
            new() { ServiceName="wuauserv", DefaultStartupType="Manual" },
            new() { ServiceName="UsoSvc", DefaultStartupType="Manual" },
            new() { ServiceName="WaaSMedicSvc", DefaultStartupType="Manual" },
        } });
        list.Add(new TweakerDefinition { Id="danger_bcd_nointegritychecks", Name="Отключить проверку целостности подписей драйверов (BCDEdit)", Hint="Сильно ослабляет защиту ядра; Secure Boot может блокировать; подписи приложений не отключает", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, RequiresRestart=true, Kind=TweakerKind.BcdNoIntegrityChecks });
        list.Add(new TweakerDefinition { Id="danger_bcd_testsigning", Name="Тестовый режим подписи драйверов (не отключает все подписи)", Hint="Разрешает тестовые подписи; не отменяет проверку подписей приложений; Secure Boot может блокировать", CategoryId="dangerous", Scope=TweakerProfileScope.Advanced, DangerLevel=TweakerDangerLevel.Dangerous, BulkApply=false, RequiresRestart=true, Kind=TweakerKind.BcdTestSigning });

        return list;
    }
}

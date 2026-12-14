using LumaToolKit.Core.Models;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Observable UI wrapper representing a single entry in the sequential Installation Queue.
/// </summary>
public sealed class InstallQueueItemViewModel : ObservableObject
{
    public InstallQueueItemViewModel(InstallQueueItem model)
    {
        Model = model;
    }

    public InstallQueueItem Model { get; }
    public string QueueItemId => Model.QueueItemId;
    public string Name => Model.Entry.Name;
    public string Category => LocalizationService.Translate(Model.Entry.Category);
    public string ProgramTypeLabel => LocalizationService.Translate(ProgramTypeHelper.GetDisplayName(Model.Entry.ParsedProgramType));
    public string RelativePath => Model.OverrideExecutableRelativePath ?? Model.Entry.EffectiveExecutablePath;
    public bool SupportsSilent => Model.Entry.SupportsSilentInstall && !string.IsNullOrWhiteSpace(Model.Entry.SilentArguments);
    public string SilentArgsPreview => LocalizationService.Translate(SupportsSilent ? Model.Entry.SilentArguments : "Только интерактивный режим");

    public bool UseSilentMode
    {
        get => Model.UseSilentMode;
        set
        {
            bool effective = value && SupportsSilent;
            if (Model.UseSilentMode != effective)
            {
                Model.UseSilentMode = effective;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ModeBadge));
            }
        }
    }

    public bool RunAsAdmin
    {
        get => Model.RunAsAdmin;
        set
        {
            if (Model.RunAsAdmin != value)
            {
                Model.RunAsAdmin = value;
                OnPropertyChanged();
            }
        }
    }

    public string ModeBadge => UseSilentMode && SupportsSilent ? "Silent" : "Interactive";
    public InstallItemStatus Status => Model.Status;
    public string StatusMessage => LocalizationService.Translate(Model.StatusMessage);

    public void RefreshLocalizedProperties()
    {
        OnPropertyChanged(nameof(Category));
        OnPropertyChanged(nameof(ProgramTypeLabel));
        OnPropertyChanged(nameof(SilentArgsPreview));
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(ExitCodeText));
        OnPropertyChanged(nameof(DurationText));
    }
    public int? ExitCode => Model.ExitCode;
    public string ExitCodeText => !Model.ExitCode.HasValue
        ? string.Empty
        : LocalizationService.IsEnglish ? $"Exit code: {Model.ExitCode.Value}" : $"Код: {Model.ExitCode.Value}";
    public string DurationText => Model.DurationSeconds > 0
        ? $"{Model.DurationSeconds:F1} {(LocalizationService.IsEnglish ? "sec" : "с")}" : string.Empty;

    public bool CanRetry => Model.Status is InstallItemStatus.Failed
        or InstallItemStatus.SkippedMissing
        or InstallItemStatus.CancelledByUser
        or InstallItemStatus.StoppedBeforeStart;

    public string StatusLabel => LocalizationService.Translate(Model.Status switch
    {
        InstallItemStatus.Queued => "В очереди",
        InstallItemStatus.Running => "Выполняется...",
        InstallItemStatus.Succeeded => "Успешно",
        InstallItemStatus.SucceededRebootRequired => "Перезагрузка",
        InstallItemStatus.LaunchedUnverified => "Запущено*",
        InstallItemStatus.SkippedMissing => "Пропущено",
        InstallItemStatus.CancelledByUser => "Отменено",
        InstallItemStatus.StoppedBeforeStart => "Остановлено",
        InstallItemStatus.BlockedSecurity => "Заблокировано",
        InstallItemStatus.Failed => "Ошибка",
        _ => "Неизвестно"
    });

    public string StatusAccentHex => Model.Status switch
    {
        InstallItemStatus.Running => "#22D3EE",
        InstallItemStatus.Succeeded => "#34D399",
        InstallItemStatus.SucceededRebootRequired => "#FBBF24",
        InstallItemStatus.LaunchedUnverified => "#60A5FA",
        InstallItemStatus.SkippedMissing or InstallItemStatus.StoppedBeforeStart or InstallItemStatus.CancelledByUser => "#94A3B8",
        InstallItemStatus.BlockedSecurity => "#FB7185",
        InstallItemStatus.Failed => "#F87171",
        _ => "#A78BFA"
    };

    public string StatusBgHex => Model.Status switch
    {
        InstallItemStatus.Running => "#2606B6D4",
        InstallItemStatus.Succeeded => "#2410B981",
        InstallItemStatus.SucceededRebootRequired => "#26F59E0B",
        InstallItemStatus.LaunchedUnverified => "#243B82F6",
        InstallItemStatus.BlockedSecurity => "#30EF4444",
        InstallItemStatus.Failed => "#2AEF4444",
        _ => "#227C3AED"
    };

    public void ResetToQueued()
    {
        Model.Status = InstallItemStatus.Queued;
        Model.StatusMessage = "Поставлено в очередь повторно";
        Model.ExitCode = null;
        Model.StartedAt = null;
        Model.CompletedAt = null;
        NotifyAll();
    }

    public void NotifyAll()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(StatusAccentHex));
        OnPropertyChanged(nameof(StatusBgHex));
        OnPropertyChanged(nameof(ExitCode));
        OnPropertyChanged(nameof(ExitCodeText));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(CanRetry));
        OnPropertyChanged(nameof(ModeBadge));
    }
}

using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>Stages downloads and optional ZIP contents next to their destination until verification succeeds.</summary>
public sealed class ZipInstallStaging : IDisposable
{
    private readonly string _destination;
    private readonly string _root;
    private readonly string _payload;
    private readonly string _backups;
    private readonly string _archiveName;
    private readonly StringComparer _comparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private bool _retainBackups;

    public ZipInstallStaging(string destination, string archiveName)
    {
        if (archiveName != Path.GetFileName(archiveName) || archiveName is "" or "." or "..")
            throw new ArgumentException("Ожидалось простое имя файла.", nameof(archiveName));

        _archiveName = archiveName;
        _destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        string parent = Path.GetDirectoryName(_destination)
            ?? throw new IOException("Нельзя распаковать ZIP непосредственно в корень диска.");
        CheckDirectoryAncestors(parent);
        Directory.CreateDirectory(parent);
        _root = Path.Combine(parent, $".luma-download-{Guid.NewGuid():N}");
        _payload = Path.Combine(_root, "payload");
        _backups = Path.Combine(_root, "originals");
        string incoming = Path.Combine(_root, "incoming");
        Directory.CreateDirectory(incoming);
        DownloadPath = Path.Combine(incoming, _archiveName);
    }

    public string DownloadPath { get; }
    public string CommittedArchivePath => Path.Combine(_destination, _archiveName);

    public ZipExtractResult Extract(IDownloadService downloader) =>
        downloader.ExtractZipSafely(DownloadPath, _payload, conflictPolicy: ZipConflictPolicy.Overwrite);

    public async Task<(FileVerificationResult? Primary, FileSecurityAssessment? Rejected)> VerifyPayloadAsync(
        IFileVerificationService verifier,
        string? primaryExecutable,
        string? expectedPublisher,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_payload))
            throw new IOException("Содержимое ZIP не подготовлено для проверки.");

        FileVerificationResult? primary = null;
        foreach (string file in Directory.EnumerateFiles(_payload, "*", SearchOption.AllDirectories)
            .Where(file => ExecutableExtensions.Contains(Path.GetExtension(file))))
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isPrimary = _comparer.Equals(file, primaryExecutable);
            // The archive digest describes the ZIP bytes, not any executable in it. The
            // configured publisher applies to the selected installer, not third-party components.
            var result = await verifier.VerifyFileAsync(file, expectedSha256: null,
                isPrimary ? expectedPublisher : null, cancellationToken).ConfigureAwait(false);
            var assessment = SecurityGatePolicy.Evaluate(result,
                requirePublisherMatch: isPrimary && !string.IsNullOrWhiteSpace(expectedPublisher));
            if (assessment.IsHardBlocked) return (null, assessment);
            if (isPrimary) primary = result;
        }

        if (primaryExecutable is not null && primary is null)
            throw new IOException("Выбранный установщик отсутствует в проверенном содержимом ZIP.");

        return (primary, null);
    }

    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".dll", ".com", ".scr", ".cpl", ".ocx", ".sys", ".drv", ".efi",
        ".msp", ".ps1", ".psm1", ".cmd", ".bat", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".lnk", ".hta", ".appx", ".msix", ".appxbundle", ".msixbundle"
    };

    public static bool ArchiveHashRejected(FileVerificationResult result) =>
        !result.FileExists || string.IsNullOrWhiteSpace(result.ActualSha256) ||
        result.ExpectedHashMalformed ||
        (!string.IsNullOrWhiteSpace(result.ExpectedSha256) && result.HashMatches != true) ||
        result.HashMatches == false;

    public string CommittedExecutablePath(string stagedPath) =>
        Path.Combine(_destination, Path.GetRelativePath(_payload, stagedPath));

    public void Commit(bool overwriteExisting, CancellationToken cancellationToken, bool includePayload = true)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var planned = new Dictionary<string, string>(_comparer) { [CommittedArchivePath] = DownloadPath };
        var directories = new List<string> { _destination };
        if (includePayload && Directory.Exists(_payload))
        {
            foreach (string dir in Directory.EnumerateDirectories(_payload, "*", SearchOption.AllDirectories))
                directories.Add(Path.Combine(_destination, Path.GetRelativePath(_payload, dir)));

            foreach (string file in Directory.EnumerateFiles(_payload, "*", SearchOption.AllDirectories))
            {
                string target = CommittedExecutablePath(file);
                if (!planned.TryAdd(target, file))
                    throw new IOException("ZIP содержит файл, совпадающий с именем самого архива.");
            }
        }

        // Check the whole plan before moving a single file. Never follow links in the destination.
        foreach (string directory in directories)
            CheckDirectoryAncestors(directory);

        foreach (string target in planned.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckDirectoryAncestors(Path.GetDirectoryName(target)!);
            FileAttributes? attributes = GetAttributes(target);
            if (attributes.HasValue &&
                (attributes.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException($"Небезопасный путь назначения: {target}");
            if (attributes.HasValue && !overwriteExisting)
                throw new IOException($"Файл уже существует и не будет заменён: {target}");
        }

        var createdDirectories = new List<string>();
        var moves = new List<(string Target, string? Original, bool Installed)>();
        Directory.CreateDirectory(_backups);
        try
        {
            foreach (string directory in directories.OrderBy(path => path.Length))
            {
                cancellationToken.ThrowIfCancellationRequested();
                CheckDirectoryAncestors(directory);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                    createdDirectories.Add(directory);
                }
            }

            foreach ((string target, string incoming) in planned)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CheckDirectoryAncestors(Path.GetDirectoryName(target)!);
                FileAttributes? attributes = GetAttributes(target);
                string? original = null;
                if (attributes.HasValue)
                {
                    if (!overwriteExisting)
                        throw new IOException($"Файл уже существует и не будет заменён: {target}");
                    if ((attributes.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                        throw new IOException($"Небезопасный путь назначения: {target}");
                    original = Path.Combine(_backups, moves.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    File.Move(target, original, overwrite: false);
                }

                moves.Add((target, original, false));
                File.Move(incoming, target, overwrite: false);
                moves[^1] = (target, original, true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            List<Exception> rollbackErrors = [];
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var move = moves[i];
                try
                {
                    if (move.Installed) File.Delete(move.Target);
                    if (move.Original is not null) File.Move(move.Original, move.Target, overwrite: false);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    rollbackErrors.Add(error);
                }
            }

            for (int i = createdDirectories.Count - 1; i >= 0; i--)
            {
                try { Directory.Delete(createdDirectories[i]); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            if (rollbackErrors.Count == 0) throw;
            _retainBackups = true;
            throw new IOException($"Не удалось полностью отменить распаковку. Резервные файлы: {_backups}",
                new AggregateException(new[] { ex }.Concat(rollbackErrors)));
        }
    }

    public void Dispose()
    {
        if (_retainBackups) return;
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static FileAttributes? GetAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void CheckDirectoryAncestors(string path)
    {
        for (DirectoryInfo? directory = new(path); directory is not null; directory = directory.Parent)
        {
            FileAttributes? attributes = GetAttributes(directory.FullName);
            if (!attributes.HasValue) continue;
            if ((attributes.Value & FileAttributes.ReparsePoint) != 0 ||
                (attributes.Value & FileAttributes.Directory) == 0)
                throw new IOException($"Небезопасная папка назначения: {directory.FullName}");
        }
    }
}

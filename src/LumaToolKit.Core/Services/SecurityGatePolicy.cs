using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Deterministic execution authorization decision derived from SHA-256 and Authenticode checks.
/// Invalid, revoked, untrusted, hash-mismatched, or errored checks are ALWAYS hard-blocked.
/// </summary>
public enum ExecutionSecurityDecision
{
    Allowed = 0,
    RequiresUnsignedConfirmation = 1,
    BlockedHashMismatch = 2,
    BlockedInvalidOrRevokedSignature = 3,
    BlockedUntrustedPublisher = 4,
    BlockedVerificationError = 5,
    BlockedFileNotFound = 6,
    BlockedRevocationStatusUnknown = 7
}

/// <summary>
/// Structured security policy result shared across downloader, installation queue, and direct launcher paths.
/// </summary>
public sealed record FileSecurityAssessment(
    ExecutionSecurityDecision Decision,
    FileVerificationResult Verification,
    string UserReason,
    string Detail)
{
    public bool IsAllowedImmediately => Decision == ExecutionSecurityDecision.Allowed;
    public bool RequiresExplicitConfirmation => Decision == ExecutionSecurityDecision.RequiresUnsignedConfirmation;
    public bool IsHardBlocked => Decision is ExecutionSecurityDecision.BlockedHashMismatch
        or ExecutionSecurityDecision.BlockedInvalidOrRevokedSignature
        or ExecutionSecurityDecision.BlockedUntrustedPublisher
        or ExecutionSecurityDecision.BlockedVerificationError
        or ExecutionSecurityDecision.BlockedFileNotFound
        or ExecutionSecurityDecision.BlockedRevocationStatusUnknown;
}

/// <summary>
/// Single unified policy evaluating <see cref="FileVerificationResult"/> before keeping or running an installer.
/// - ValidTrusted + valid/absent SHA-256 => Allowed
/// - Unsigned + valid/absent SHA-256 => RequiresUnsignedConfirmation (NOT treated as malicious; per-file approval required)
/// - Hash mismatch or malformed expected SHA-256 => BlockedHashMismatch (hard block)
/// - Revoked / UntrustedOrInvalid => BlockedInvalidOrRevokedSignature (hard block)
/// - Unknown revocation status => BlockedRevocationStatusUnknown (hard block, including offline CRL/OCSP)
/// - Configured publisher mismatch or unverified expected publisher => BlockedUntrustedPublisher (hard block)
/// - UntrustedPublisher => BlockedUntrustedPublisher (hard block)
/// - Error / NotChecked / UnsupportedOnPlatform => BlockedVerificationError (hard block; never silently succeeds)
/// </summary>
public static class SecurityGatePolicy
{
    public static FileSecurityAssessment Evaluate(
        FileVerificationResult verification,
        bool requirePublisherMatch = false)
    {
        ArgumentNullException.ThrowIfNull(verification);
        bool publisherRequired = requirePublisherMatch || !string.IsNullOrWhiteSpace(verification.ExpectedPublisher);

        if (!verification.FileExists || verification.SignatureStatus == SignatureStatus.FileNotFound)
        {
            return new FileSecurityAssessment(
                ExecutionSecurityDecision.BlockedFileNotFound,
                verification,
                "Файл не найден на накопителе — запуск заблокирован.",
                BuildDetail(verification));
        }

        if (verification.ExpectedHashMalformed)
        {
            return new FileSecurityAssessment(
                ExecutionSecurityDecision.BlockedHashMismatch,
                verification,
                "Некорректный формат эталонного SHA-256 в конфигурации (ожидается 64 шестнадцатеричных символа) — запуск заблокирован.",
                BuildDetail(verification));
        }

        if (verification.HashMatches == false)
        {
            return new FileSecurityAssessment(
                ExecutionSecurityDecision.BlockedHashMismatch,
                verification,
                "Контрольная сумма SHA-256 НЕ совпадает с эталонной — файл повреждён или подменён, запуск заблокирован.",
                BuildDetail(verification));
        }

        switch (verification.SignatureStatus)
        {
            case SignatureStatus.RevocationStatusUnknown:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedRevocationStatusUnknown,
                    verification,
                    "Не удалось подтвердить статус отзыва сертификата (CRL/OCSP недоступен). Файл не будет считаться безопасным и запуск заблокирован.",
                    BuildDetail(verification));

            case SignatureStatus.Revoked:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedInvalidOrRevokedSignature,
                    verification,
                    "Цифровая подпись файла ОТОЗВАНА — автоматическая установка и запуск заблокированы.",
                    BuildDetail(verification));

            case SignatureStatus.UntrustedOrInvalid:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedInvalidOrRevokedSignature,
                    verification,
                    "Цифровая подпись файла недействительна или повреждена — установка и запуск заблокированы.",
                    BuildDetail(verification));

            case SignatureStatus.UntrustedPublisher:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedUntrustedPublisher,
                    verification,
                    "Издатель или корневой сертификат цифровой подписи не является доверенным — запуск заблокирован.",
                    BuildDetail(verification));

            case SignatureStatus.Error:
            case SignatureStatus.NotChecked:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedVerificationError,
                    verification,
                    "Ошибка проверки цифровой подписи Authenticode — автоматический запуск запрещён.",
                    BuildDetail(verification));

            case SignatureStatus.UnsupportedOnPlatform:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedVerificationError,
                    verification,
                    "Проверка цифровой подписи Windows Authenticode недоступна на данной платформе — автоматический запуск запрещён.",
                    BuildDetail(verification));

            case SignatureStatus.Unsigned:
                if (publisherRequired)
                {
                    return new FileSecurityAssessment(
                        ExecutionSecurityDecision.BlockedUntrustedPublisher,
                        verification,
                        "Источником задан ожидаемый издатель, но файл не имеет подписи, которую можно проверить. Запуск заблокирован.",
                        BuildDetail(verification));
                }

                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.RequiresUnsignedConfirmation,
                    verification,
                    "У файла отсутствует цифровая подпись. Это не означает, что файл вредоносен, но требуется явное подтверждение запуска именно для этого файла.",
                    BuildDetail(verification));

            case SignatureStatus.ValidTrusted:
                if (publisherRequired && verification.PublisherMatches != true)
                {
                    return new FileSecurityAssessment(
                        ExecutionSecurityDecision.BlockedUntrustedPublisher,
                        verification,
                        "Цифровая подпись действительна, но издатель сертификата не совпадает с ожидаемым в sources.json — запуск заблокирован.",
                        BuildDetail(verification));
                }

                string okReason = verification.HashMatches == true
                    ? "Доверенная цифровая подпись и совпадение SHA-256."
                    : "Доверенная цифровая подпись (эталонный SHA-256 не задан источником).";
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.Allowed,
                    verification,
                    okReason,
                    BuildDetail(verification));

            default:
                return new FileSecurityAssessment(
                    ExecutionSecurityDecision.BlockedVerificationError,
                    verification,
                    $"Неизвестный статус проверки подписи ({verification.SignatureStatus}) — запуск заблокирован.",
                    BuildDetail(verification));
        }
    }

    private static string BuildDetail(FileVerificationResult v)
    {
        var lines = new List<string>
        {
            $"Файл: {v.FilePath}",
            $"SHA-256 (факт): {v.ActualSha256 ?? "не вычислен"}"
        };

        if (v.ExpectedHashMalformed)
        {
            lines.Add($"SHA-256 (эталон): некорректный формат ({v.ExpectedSha256 ?? "—"})");
        }
        else if (!string.IsNullOrWhiteSpace(v.ExpectedSha256))
        {
            string matchLabel = v.HashMatches == true ? "СОВПАДАЕТ" : "НЕ СОВПАДАЕТ";
            lines.Add($"SHA-256 (эталон): {v.ExpectedSha256} ({matchLabel})");
        }
        else
        {
            lines.Add("SHA-256 (эталон): не предоставлен источником (проверка целостности по эталону не выполнялась)");
        }

        if (!string.IsNullOrWhiteSpace(v.ExpectedPublisher))
        {
            lines.Add($"Ожидаемый издатель: {v.ExpectedPublisher}");
            lines.Add($"Проверка издателя: {(v.PublisherMatches == true ? "СОВПАДАЕТ" : "НЕ ПОДТВЕРЖДЁН")}");
        }

        lines.Add($"Статус подписи: {v.SignatureStatus}");
        if (!string.IsNullOrWhiteSpace(v.SignerSubject))
        {
            lines.Add($"Подписант: {v.SignerSubject}");
        }
        if (!string.IsNullOrWhiteSpace(v.SignerIssuer))
        {
            lines.Add($"УЦ (Issuer): {v.SignerIssuer}");
        }
        if (v.PublisherMatches == false)
        {
            lines.Add("Предупреждение: имя подписанта отличается от ожидаемого издателя в sources.json.");
        }
        if (v.NativeTrustCode.HasValue && v.NativeTrustCode.Value != 0)
        {
            lines.Add($"Код WinVerifyTrust: 0x{v.NativeTrustCode.Value:X8}");
        }
        if (!string.IsNullOrWhiteSpace(v.TrustDiagnostic))
        {
            lines.Add($"Диагностика: {v.TrustDiagnostic}");
        }

        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>
/// Thread-safe, session-scoped per-file user approval registry for unsigned files.
/// Approvals are strictly bound to (normalized full file path + SHA-256 digest):
/// - Approving one unsigned file NEVER authorizes any other unsigned file.
/// - If the file's content/SHA-256 changes on disk, approval is immediately invalidated.
/// - Never persisted globally as a blanket bypass.
/// </summary>
public sealed class UnsignedFileApprovalStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, DateTimeOffset> _approvals = new(StringComparer.Ordinal);

    public bool IsApproved(string filePath, string? actualSha256)
    {
        if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(actualSha256))
        {
            return false;
        }

        string key = BuildKey(filePath, actualSha256);
        lock (_lock)
        {
            return _approvals.ContainsKey(key);
        }
    }

    public void RecordApproval(string filePath, string actualSha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(actualSha256);

        string key = BuildKey(filePath, actualSha256);
        lock (_lock)
        {
            _approvals[key] = DateTimeOffset.UtcNow;
        }
    }

    public void RevokeForFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        string prefix = NormalizePath(filePath) + "|";
        lock (_lock)
        {
            foreach (string key in _approvals.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
            {
                _approvals.Remove(key);
            }
        }
    }

    public int Count
    {
        get
        {
            lock (_lock) { return _approvals.Count; }
        }
    }

    private static string BuildKey(string filePath, string sha256) =>
        $"{NormalizePath(filePath)}|{sha256.Trim().ToUpperInvariant()}";

    private static string NormalizePath(string filePath)
    {
        string full = Path.GetFullPath(filePath);
        return OperatingSystem.IsWindows() ? full.ToUpperInvariant() : full;
    }
}

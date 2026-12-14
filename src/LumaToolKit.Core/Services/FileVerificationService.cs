using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Verifies file integrity (SHA-256) and Windows Authenticode signatures (WinVerifyTrust).
/// Revocation-aware: Windows may use cached CRL/OCSP data or retrieve current status online.
/// If revocation status cannot be established (including offline), the result is explicitly unknown
/// and security policy blocks automatic execution rather than treating missing data as trusted.
/// </summary>
public sealed class FileVerificationService : IFileVerificationService
{
    private static readonly HashSet<string> PublisherLegalSuffixes = new(StringComparer.Ordinal)
    {
        "AG", "AB", "BV", "CO", "CORP", "CORPORATION", "GMBH", "INC", "INCORPORATED",
        "LLC", "LLP", "LTD", "LIMITED", "OY", "PLC", "SA"
    };

    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 128,
            useAsync: true);

        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    public async Task<FileVerificationResult> VerifyFileAsync(
        string filePath,
        string? expectedSha256 = null,
        string? expectedPublisher = null,
        CancellationToken cancellationToken = default)
    {
        var (normExpected, isMalformedHash) = ParseExpectedHash(expectedSha256);

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return new FileVerificationResult(
                FilePath: filePath ?? string.Empty,
                FileExists: false,
                FileSizeBytes: 0,
                ActualSha256: null,
                ExpectedSha256: normExpected ?? expectedSha256?.Trim(),
                HashMatches: null,
                SignatureStatus: SignatureStatus.FileNotFound,
                SignerSubject: null,
                SignerIssuer: null,
                PublisherMatches: null,
                Summary: "Файл не найден для проверки.",
                ExpectedHashMalformed: isMalformedHash,
                ExpectedPublisher: NormalizeExpectedPublisher(expectedPublisher));
        }

        long fileSize;
        string actualHash;
        try
        {
            fileSize = new FileInfo(filePath).Length;
            actualHash = await ComputeSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return new FileVerificationResult(
                FilePath: filePath,
                FileExists: true,
                FileSizeBytes: 0,
                ActualSha256: null,
                ExpectedSha256: normExpected ?? expectedSha256?.Trim(),
                HashMatches: null,
                SignatureStatus: SignatureStatus.Error,
                SignerSubject: null,
                SignerIssuer: null,
                PublisherMatches: null,
                Summary: $"Ошибка чтения файла или вычисления SHA-256: {ex.Message}",
                TrustDiagnostic: ex.Message,
                ExpectedHashMalformed: isMalformedHash,
                ExpectedPublisher: NormalizeExpectedPublisher(expectedPublisher));
        }

        bool? hashMatches = isMalformedHash
            ? false
            : normExpected is not null
                ? string.Equals(actualHash, normExpected, StringComparison.OrdinalIgnoreCase)
                : null;

        var (sigStatus, subject, issuer, nativeCode, diagnostic) = await Task.Run(
            () => CheckAuthenticodeSignature(filePath),
            cancellationToken).ConfigureAwait(false);

        bool? publisherMatches = !string.IsNullOrWhiteSpace(expectedPublisher)
            ? PublisherMatchesExpected(subject, expectedPublisher)
            : null;

        var parts = new List<string>();
        if (isMalformedHash)
        {
            parts.Add("ОШИБКА: некорректный формат эталонного SHA-256");
        }
        else if (hashMatches == true)
        {
            parts.Add("SHA-256 совпадает");
        }
        else if (hashMatches == false)
        {
            parts.Add("ВНИМАНИЕ: SHA-256 НЕ совпадает");
        }
        else
        {
            parts.Add("SHA-256 вычислен (эталон не задан)");
        }

        parts.Add(sigStatus switch
        {
            SignatureStatus.ValidTrusted => string.IsNullOrWhiteSpace(subject)
                ? "Подпись Windows: доверенная"
                : $"Подпись Windows: доверенная ({ExtractCommonName(subject)})",
            SignatureStatus.Unsigned => "Цифровая подпись отсутствует",
            SignatureStatus.Revoked => "ЗАБЛОКИРОВАНО: сертификат подписи отозван",
            SignatureStatus.RevocationStatusUnknown => "ОШИБКА: статус отзыва сертификата неизвестен (CRL/OCSP недоступен)",
            SignatureStatus.UntrustedPublisher => "ЗАБЛОКИРОВАНО: недоверенный издатель или корень сертификата",
            SignatureStatus.UntrustedOrInvalid => "ЗАБЛОКИРОВАНО: подпись недействительна или повреждена",
            SignatureStatus.UnsupportedOnPlatform => "Проверка Authenticode доступна только в Windows",
            _ => "ОШИБКА: не удалось проверить цифровую подпись"
        });

        if (publisherMatches == false)
        {
            parts.Add($"издатель отличается от ожидаемого ({expectedPublisher})");
        }

        return new FileVerificationResult(
            FilePath: filePath,
            FileExists: true,
            FileSizeBytes: fileSize,
            ActualSha256: actualHash,
            ExpectedSha256: normExpected ?? (isMalformedHash ? expectedSha256?.Trim() : null),
            HashMatches: hashMatches,
            SignatureStatus: sigStatus,
            SignerSubject: subject,
            SignerIssuer: issuer,
            PublisherMatches: publisherMatches,
            Summary: string.Join(" · ", parts),
            NativeTrustCode: nativeCode,
            TrustDiagnostic: diagnostic,
            ExpectedHashMalformed: isMalformedHash,
            ExpectedPublisher: NormalizeExpectedPublisher(expectedPublisher));
    }

    /// <summary>
    /// Compares the expected publisher against complete signer CN/O/OU values from the X.500 subject.
    /// Matching is case/punctuation insensitive but never substring based; slash-separated source values
    /// are treated as explicit aliases, not as fragments.
    /// </summary>
    public static bool? PublisherMatchesExpected(string? signerSubject, string? expectedPublisher)
    {
        if (string.IsNullOrWhiteSpace(expectedPublisher))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(signerSubject))
        {
            return false;
        }

        string[] expectedNames = expectedPublisher.Split(
            ['/', ';', '|'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (expectedNames.Length == 0)
        {
            return false;
        }

        var signerNames = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            string decodedSubject = new X500DistinguishedName(signerSubject)
                .Decode(X500DistinguishedNameFlags.UseNewLines);
            foreach (string line in decodedSubject.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string attribute = line[..separator].Trim();
                if (attribute.Equals("CN", StringComparison.OrdinalIgnoreCase) ||
                    attribute.Equals("O", StringComparison.OrdinalIgnoreCase) ||
                    attribute.Equals("OU", StringComparison.OrdinalIgnoreCase))
                {
                    string normalized = NormalizePublisherName(line[(separator + 1)..]);
                    if (normalized.Length > 0)
                    {
                        signerNames.Add(normalized);
                    }
                }
            }
        }
        catch (CryptographicException)
        {
            // Malformed subject data is not accepted as a publisher match.
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }

        return expectedNames
            .Select(NormalizePublisherName)
            .Where(name => name.Length > 0)
            .Any(signerNames.Contains);
    }

    private static string? NormalizeExpectedPublisher(string? expectedPublisher) =>
        string.IsNullOrWhiteSpace(expectedPublisher) ? null : expectedPublisher.Trim();

    private static string NormalizePublisherName(string value)
    {
        string tokenized = new(value.Select(character =>
            char.IsLetterOrDigit(character) ? char.ToUpperInvariant(character) : ' ').ToArray());
        string[] words = tokenized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int wordCount = words.Length;
        while (wordCount > 0 && PublisherLegalSuffixes.Contains(words[wordCount - 1]))
        {
            wordCount--;
        }

        return string.Concat(words.Take(wordCount));
    }

    /// <summary>
    /// Returns true for archive containers (.zip, .7z) that cannot carry embedded PE/MSI Authenticode signatures.
    /// Archives are checked via SHA-256 before extraction; extracted binaries are checked via Authenticode.
    /// </summary>
    public static bool IsArchiveContainer(string filePath)
    {
        string ext = Path.GetExtension(filePath);
        return ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".7z", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Maps a Windows WinVerifyTrust HRESULT into a distinct <see cref="SignatureStatus"/> and diagnostic label.
    /// </summary>
    public static (SignatureStatus Status, string Diagnostic) ClassifyWinTrustResult(uint trustResult) => trustResult switch
    {
        0x00000000 => (SignatureStatus.ValidTrusted, "ERROR_SUCCESS"),
        0x800B0100 => (SignatureStatus.Unsigned, "TRUST_E_NOSIGNATURE — встроенная подпись отсутствует"),
        0x800B0003 => (SignatureStatus.Unsigned, "TRUST_E_SUBJECT_FORM_UNKNOWN — формат файла не содержит подписи Authenticode"),
        0x800B010C => (SignatureStatus.Revoked, "CERT_E_REVOKED — сертификат подписанта отозван"),
        0x800B010E => (SignatureStatus.RevocationStatusUnknown, "CERT_E_REVOCATION_FAILURE — не удалось установить статус отзыва цепочки"),
        0x80092012 => (SignatureStatus.RevocationStatusUnknown, "CRYPT_E_NO_REVOCATION_CHECK — проверка отзыва не выполнена"),
        0x80092013 => (SignatureStatus.RevocationStatusUnknown, "CRYPT_E_REVOCATION_OFFLINE — сервер CRL/OCSP недоступен"),
        0x800B0109 => (SignatureStatus.UntrustedPublisher, "CERT_E_UNTRUSTEDROOT — корневой сертификат не доверен"),
        0x800B0111 => (SignatureStatus.UntrustedPublisher, "TRUST_E_EXPLICIT_DISTRUST — сертификат явно заблокирован системой"),
        0x80092026 => (SignatureStatus.UntrustedPublisher, "CRYPT_E_SECURITY_SETTINGS — запрещено политикой безопасности Windows"),
        0x800B010A => (SignatureStatus.UntrustedPublisher, "CERT_E_CHAINING — не удалось построить доверенную цепочку сертификатов"),
        0x800B010B => (SignatureStatus.UntrustedPublisher, "CERT_E_WRONG_USAGE — сертификат не предназначен для подписи кода"),
        0x800B0110 => (SignatureStatus.UntrustedPublisher, "CERT_E_WRONG_USAGE — недопустимое назначение сертификата"),
        0x80096010 => (SignatureStatus.UntrustedOrInvalid, "TRUST_E_BAD_DIGEST — содержимое файла изменено после подписания"),
        0x80096004 => (SignatureStatus.UntrustedOrInvalid, "TRUST_E_CERT_SIGNATURE — некорректная криптографическая подпись сертификата"),
        0x800B0101 => (SignatureStatus.UntrustedOrInvalid, "CERT_E_EXPIRED — срок действия сертификата истёк"),
        0x800B0102 => (SignatureStatus.UntrustedOrInvalid, "CERT_E_VALIDITYPERIODNESTING — нарушение периода действия цепочки"),
        0x80096005 => (SignatureStatus.UntrustedOrInvalid, "TRUST_E_TIME_STAMP — недействительная метка времени подписи"),
        0x8009200D => (SignatureStatus.UntrustedOrInvalid, "CRYPT_E_BAD_MSG — повреждённая структура подписи"),
        0x800B0001 => (SignatureStatus.Error, "TRUST_E_PROVIDER_UNKNOWN — системный провайдер доверия недоступен"),
        0x800B0002 => (SignatureStatus.Error, "TRUST_E_ACTION_UNKNOWN — действие проверки доверия не поддерживается"),
        0x800B0004 => (SignatureStatus.Error, "TRUST_E_SUBJECT_NOT_TRUSTED — ошибка проверки субъекта доверия"),
        _ => (SignatureStatus.UntrustedOrInvalid, $"WinVerifyTrust вернул код 0x{trustResult:X8}")
    };

    private static (string? Normalized, bool IsMalformed) ParseExpectedHash(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (null, false);
        }

        string cleaned = raw.Trim().Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        if (cleaned.Length != 64 || !cleaned.All(IsHexDigit))
        {
            return (null, true);
        }

        return (cleaned, false);
    }

    private static bool IsHexDigit(char c) =>
        (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F');

    private static string ExtractCommonName(string subject)
    {
        foreach (string part in subject.Split(','))
        {
            string trimmed = part.Trim();
            if (trimmed.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[3..].Trim('"');
            }
        }

        return subject;
    }

    private static (SignatureStatus Status, string? Subject, string? Issuer, uint? NativeCode, string? Diagnostic) CheckAuthenticodeSignature(string filePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (SignatureStatus.UnsupportedOnPlatform, null, null, null, "Non-Windows runtime");
        }

        try
        {
            uint trustResult = NativeWinTrust.VerifyEmbeddedSignature(filePath);
            var (status, diagnostic) = ClassifyWinTrustResult(trustResult);

            if (status == SignatureStatus.Unsigned)
            {
                return (SignatureStatus.Unsigned, null, null, trustResult, diagnostic);
            }

            string? subject = null;
            string? issuer = null;
            try
            {
                // In .NET 10, X509CertificateLoader cannot parse PE Authenticode envelopes (dotnet/runtime#109941).
                // Chain trust has already been checked via WinVerifyTrust above; here we only inspect the signer metadata.
#pragma warning disable SYSLIB0057
                using X509Certificate cert = X509Certificate.CreateFromSignedFile(filePath);
#pragma warning restore SYSLIB0057
                subject = cert.Subject;
                issuer = cert.Issuer;
            }
            catch (CryptographicException)
            {
                // Ignore if signer certificate metadata is unreadable.
            }

            return (status, subject, issuer, trustResult, diagnostic);
        }
        catch (Exception ex)
        {
            return (SignatureStatus.Error, null, null, null, ex.Message);
        }
    }

    private static class NativeWinTrust
    {
        private static readonly Guid WintrustActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        private const uint WtdUiNone = 2;
        private const uint WtdRevokeWholeChain = 1;
        private const uint WtdChoiceFile = 1;
        private const uint WtdStateActionVerify = 1;
        private const uint WtdStateActionClose = 2;
        private const uint WtdRevocationCheckChainExcludeRoot = 0x00000080;
        private const uint WtdDisableMd2AndMd4 = 0x00002000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustFileInfo
        {
            public uint cbStruct;
            public IntPtr pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustData
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
            public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern uint WinVerifyTrust(
            IntPtr hwnd,
            [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID,
            ref WinTrustData pWVTData);

        public static uint VerifyEmbeddedSignature(string filePath)
        {
            IntPtr filePathPtr = IntPtr.Zero;
            IntPtr fileInfoPtr = IntPtr.Zero;

            try
            {
                filePathPtr = Marshal.StringToCoTaskMemUni(filePath);
                var fileInfo = new WinTrustFileInfo
                {
                    cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                    pcwszFilePath = filePathPtr,
                    hFile = IntPtr.Zero,
                    pgKnownSubject = IntPtr.Zero
                };

                fileInfoPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
                Marshal.StructureToPtr(fileInfo, fileInfoPtr, fDeleteOld: false);

                var data = new WinTrustData
                {
                    cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                    dwUIChoice = WtdUiNone,
                    fdwRevocationChecks = WtdRevokeWholeChain,
                    dwUnionChoice = WtdChoiceFile,
                    pFile = fileInfoPtr,
                    dwStateAction = WtdStateActionVerify,
                    // Do not set CACHE_ONLY_URL_RETRIEVAL: Windows may retrieve CRL/OCSP data online.
                    // If all retrieval fails, WinVerifyTrust returns an unknown-revocation HRESULT and we fail closed.
                    dwProvFlags = WtdRevocationCheckChainExcludeRoot | WtdDisableMd2AndMd4
                };

                uint result = WinVerifyTrust(new IntPtr(-1), WintrustActionGenericVerifyV2, ref data);

                data.dwStateAction = WtdStateActionClose;
                _ = WinVerifyTrust(new IntPtr(-1), WintrustActionGenericVerifyV2, ref data);

                return result;
            }
            finally
            {
                if (fileInfoPtr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(fileInfoPtr);
                }

                if (filePathPtr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(filePathPtr);
                }
            }
        }
    }
}

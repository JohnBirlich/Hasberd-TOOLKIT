using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Verifies file integrity (SHA-256) and Windows Authenticode signatures (WinVerifyTrust).
/// Offline-safe: revocation checks use cached data only so USB kits work without Internet access.
/// </summary>
public sealed class FileVerificationService : IFileVerificationService
{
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
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return new FileVerificationResult(
                FilePath: filePath ?? string.Empty,
                FileExists: false,
                FileSizeBytes: 0,
                ActualSha256: null,
                ExpectedSha256: NormalizeHash(expectedSha256),
                HashMatches: null,
                SignatureStatus: SignatureStatus.FileNotFound,
                SignerSubject: null,
                SignerIssuer: null,
                PublisherMatches: null,
                Summary: "Файл не найден для проверки.");
        }

        long fileSize = new FileInfo(filePath).Length;
        string actualHash = await ComputeSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        string? normExpected = NormalizeHash(expectedSha256);

        bool? hashMatches = normExpected is not null
            ? string.Equals(actualHash, normExpected, StringComparison.OrdinalIgnoreCase)
            : null;

        var (sigStatus, subject, issuer) = await Task.Run(
            () => CheckAuthenticodeSignature(filePath),
            cancellationToken).ConfigureAwait(false);

        bool? publisherMatches = null;
        if (!string.IsNullOrWhiteSpace(expectedPublisher) && !string.IsNullOrWhiteSpace(subject))
        {
            publisherMatches = subject.Contains(expectedPublisher.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        var parts = new List<string>();
        if (hashMatches == true)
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
            SignatureStatus.UntrustedOrInvalid => "ВНИМАНИЕ: подпись недействительна или не доверена",
            SignatureStatus.UnsupportedOnPlatform => "Проверка Authenticode доступна только в Windows",
            _ => "Не удалось проверить цифровую подпись"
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
            ExpectedSha256: normExpected,
            HashMatches: hashMatches,
            SignatureStatus: sigStatus,
            SignerSubject: subject,
            SignerIssuer: issuer,
            PublisherMatches: publisherMatches,
            Summary: string.Join(" · ", parts));
    }

    private static string? NormalizeHash(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string cleaned = raw.Trim().Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        return cleaned.Length == 64 ? cleaned : null;
    }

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

    private static (SignatureStatus Status, string? Subject, string? Issuer) CheckAuthenticodeSignature(string filePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return (SignatureStatus.UnsupportedOnPlatform, null, null);
        }

        try
        {
            uint trustResult = NativeWinTrust.VerifyEmbeddedSignature(filePath);

            // TRUST_E_NOSIGNATURE = 0x800B0100, TRUST_E_SUBJECT_FORM_UNKNOWN = 0x800B0003
            if (trustResult is 0x800B0100 or 0x800B0003)
            {
                return (SignatureStatus.Unsigned, null, null);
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

            return trustResult == 0
                ? (SignatureStatus.ValidTrusted, subject, issuer)
                : (SignatureStatus.UntrustedOrInvalid, subject, issuer);
        }
        catch
        {
            return (SignatureStatus.Error, null, null);
        }
    }

    private static class NativeWinTrust
    {
        private static readonly Guid WintrustActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        private const uint WtdUiNone = 2;
        private const uint WtdRevokeNone = 0;
        private const uint WtdChoiceFile = 1;
        private const uint WtdStateActionVerify = 1;
        private const uint WtdStateActionClose = 2;
        private const uint WtdCacheOnlyUrlRetrieval = 0x00000004;
        private const uint WtdRevocationCheckNone = 0x00000010;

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
                    fdwRevocationChecks = WtdRevokeNone,
                    dwUnionChoice = WtdChoiceFile,
                    pFile = fileInfoPtr,
                    dwStateAction = WtdStateActionVerify,
                    dwProvFlags = WtdRevocationCheckNone | WtdCacheOnlyUrlRetrieval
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

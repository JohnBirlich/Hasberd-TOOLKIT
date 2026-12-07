using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Computes SHA-256 hashes and verifies Windows Authenticode digital signatures
/// for local installers and downloaded files without executing them.
/// </summary>
public interface IFileVerificationService
{
    Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default);

    Task<FileVerificationResult> VerifyFileAsync(
        string filePath,
        string? expectedSha256 = null,
        string? expectedPublisher = null,
        CancellationToken cancellationToken = default);
}

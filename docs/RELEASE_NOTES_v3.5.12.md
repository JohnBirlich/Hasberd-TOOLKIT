# Luma-ToolKit v3.5.12 — Security Hardening

## Security and reliability

- Authenticode validation checks revocation across the certificate chain. A revoked certificate is blocked; an unknown CRL/OCSP status, including unavailable revocation data, is not treated as trusted.
- When a source defines an expected publisher, signer identity is compared against complete normalized certificate CN/O/OU values instead of a substring match. A mismatch or unverified publisher blocks the protected operation.
- Launch authorization uses an async path. ZIP extraction in the supported download/drive paths is dispatched off the UI thread, and asynchronous command failures are caught and traced.
- Added regression coverage for publisher mismatches, revocation outcomes, unsafe destination paths, and security/build configuration.
- ReadyToRun is enabled in the Windows publish script.

## Validation

Windows Release build, WPF startup smoke test, packaging, and GitHub Actions completed successfully. xUnit: **205 passed, 0 failed, 0 skipped**. Workflow: [49386538485](https://github.com/JohnBirlich/Luma-ToolKit/actions/runs/49386538485).

The release assets are a standalone EXE, portable ZIP, and `SHA256SUMS.txt`; use the checksum file attached to the release to verify the exact published downloads.

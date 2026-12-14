# Luma-ToolKit v3.5.12 — Security Hardening

## Security and reliability

- Authenticode validation checks revocation across the certificate chain. A revoked certificate is blocked; an unknown CRL/OCSP status, including unavailable revocation data, is not treated as trusted.
- When a source defines an expected publisher, signer identity is compared against complete normalized certificate CN/O/OU values instead of a substring match. A mismatch or unverified publisher blocks the protected operation.
- Launch authorization uses an async path. ZIP extraction in the supported download/drive paths is dispatched off the UI thread, and asynchronous command failures are caught and traced.
- Added regression coverage for publisher mismatches, revocation outcomes, unsafe destination paths, and security/build configuration.
- ReadyToRun is enabled in the Windows publish script.

## Validation

Release build, Windows startup smoke test, and the complete xUnit suite are pending the GitHub Actions run for this release candidate. The release will be published with its EXE, portable ZIP, and SHA256SUMS only after the workflow succeeds.

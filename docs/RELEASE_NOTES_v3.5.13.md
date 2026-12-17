# Luma-ToolKit v3.5.13

## Changes

- ZIP downloads are extracted in a staging folder. The selected EXE/MSI is checked before files are moved into the application folder. A rejected package leaves existing files unchanged.
- Windows build and tests use read-only repository permissions. Only the release job can upload assets; it verifies the EXE, portable ZIP and SHA-256 manifest from the same workflow run.
- The manual Windows 10/11 USB checklist now uses the artifacts under test and separates cached revocation results from unknown offline status.

## Downloads

Use the standalone Windows x64 EXE or the portable ZIP. Verify the download against `SHA256SUMS.txt` from the same release. The Windows CI smoke test does not replace manual testing on a physical USB drive.

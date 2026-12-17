# Luma-ToolKit v3.6.0

This release focuses on the seven issues identified in the v3.5.13 audit.

## Changes

- Windows Tweaker saves and verifies a recovery snapshot before making changes. Snapshots belong to the computer and Windows account that created them.
- Restore uses captured values instead of presumed defaults. Missing snapshots are reported as such, and failed or unverified recovery remains available for retry.
- The fallback Tweaker launches the bundled script, leaves existing user scripts untouched, and only restores supported settings from an exact snapshot.
- Tweaker cards appear in the appropriate categories. Windows-version checks make unsupported settings unavailable.
- Downloads use the shared category structure rather than creating profile folders. Online import reports persistence failures; legacy catalog migrations require a successful backup.
- Installer downloads are staged before replacing existing files. ZIP verification covers executable contents, and archive hashes are not reused for extracted installers.
- Scripts reports folder read errors. Visual C++ Runtimes checks both package completeness and integrity before launching.

## Upgrade notes

- Older Tweaker backups are left untouched. Because they do not identify their owner, v3.6.0 does not apply them automatically.
- If an exact rollback cannot be guaranteed, the corresponding change is unavailable instead of using a guessed reset.
- The Visual C++ Runtimes launcher accepts the complete, unmodified July 2025 package. Other versions and customized scripts are not launched from this section.

## Downloads

Use the standalone Windows x64 EXE or the portable ZIP. Verify each download with the matching entry in `SHA256SUMS.txt`.

A Windows CI startup test is not a substitute for testing on a physical Ventoy drive. Test system tweaks on a disposable Windows 10/11 VM before using them on a daily-use PC.

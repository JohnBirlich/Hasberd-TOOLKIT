using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Production process runner using System.Diagnostics.Process.
/// Never force-kills a running installer process.
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    private const int ErrorCancelled = 1223;
    private const int ErrorElevationRequired = 740;

    public async Task<ProcessRunResult> RunAndWaitAsync(
        ProcessRunRequest request,
        Action<string>? onOutputLine = null,
        CancellationToken waitCancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Windows cannot redirect stdout/stderr when UseShellExecute=true (required for UAC runas verb).
        bool redirect = request.CaptureOutput && !request.RunAsAdmin;

        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            Arguments = request.Arguments,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = !redirect,
            Verb = request.RunAsAdmin ? "runas" : string.Empty,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
            CreateNoWindow = redirect
        };

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                // Shell delegated launch without returning a trackable process handle.
                return new ProcessRunResult(
                    Started: true,
                    CancelledByUac: false,
                    ExitCode: null,
                    ErrorMessage: "Процесс передан системе без возврата дескриптора отслеживания.");
            }

            if (redirect)
            {
                var buffer = new StringBuilder();
                var sync = new Lock();

                process.OutputDataReceived += (_, e) =>
                {
                    if (e.Data is null) return;
                    lock (sync)
                    {
                        buffer.AppendLine(e.Data);
                    }
                    onOutputLine?.Invoke(e.Data);
                };

                process.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data is null) return;
                    string line = $"[ERR] {e.Data}";
                    lock (sync)
                    {
                        buffer.AppendLine(line);
                    }
                    onOutputLine?.Invoke(line);
                };

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                // Intentionally never kill the installer even if the queue stop token is signaled;
                // WaitForExitAsync allows clean shutdown only if explicitly cancelled externally.
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                process.WaitForExit();

                string captured;
                lock (sync)
                {
                    captured = buffer.ToString();
                }

                return new ProcessRunResult(
                    Started: true,
                    CancelledByUac: false,
                    ExitCode: process.ExitCode,
                    ErrorMessage: null,
                    CapturedOutput: captured);
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            int? exitCode = null;
            try
            {
                exitCode = process.ExitCode;
            }
            catch
            {
                // Some elevated/stub processes disallow querying ExitCode after delegation.
            }

            return new ProcessRunResult(
                Started: true,
                CancelledByUac: false,
                ExitCode: exitCode,
                ErrorMessage: null);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return new ProcessRunResult(
                Started: false,
                CancelledByUac: true,
                ExitCode: ErrorCancelled,
                ErrorMessage: "Отменено пользователем в запросе UAC.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorElevationRequired)
        {
            return new ProcessRunResult(
                Started: false,
                CancelledByUac: false,
                ExitCode: ErrorElevationRequired,
                ErrorMessage: "Установщик требует запуска от имени администратора (код 740).");
        }
        catch (Exception ex)
        {
            return new ProcessRunResult(
                Started: false,
                CancelledByUac: false,
                ExitCode: null,
                ErrorMessage: ex.Message);
        }
    }
}

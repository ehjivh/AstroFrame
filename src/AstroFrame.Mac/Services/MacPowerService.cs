using System.Diagnostics;
using System.Text.RegularExpressions;

namespace AstroFrame.Mac.Services;

/// <summary>
/// macOS 向けスリープ抑止（/usr/bin/caffeinate -d -i -w &lt;pid&gt;）と電源状態の取得を担当する。
/// </summary>
public sealed class MacPowerService : IDisposable
{
    private const string CaffeinateExecutable = "/usr/bin/caffeinate";
    private const string PmsetExecutable = "/usr/bin/pmset";

    private readonly object _gate = new();
    private Process? _caffeinateProcess;
    private bool _disposed;

    public bool IsPreventingSleep
    {
        get
        {
            lock (_gate)
            {
                return _caffeinateProcess is { HasExited: false };
            }
        }
    }

    public MacPowerService()
    {
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    public (bool Active, string? ErrorMessage) ApplyPreventSleep(bool enable)
    {
        if (!enable)
        {
            Release();
            return (false, null);
        }

        if (!OperatingSystem.IsMacOS() || !File.Exists(CaffeinateExecutable))
        {
            return (false, "スリープ抑止（caffeinate）は macOS でのみ利用できます。");
        }

        lock (_gate)
        {
            if (_caffeinateProcess is { HasExited: false })
            {
                return (true, null);
            }

            ReleaseLocked();

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = CaffeinateExecutable,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("-d"); // ディスプレイスリープ抑止
                psi.ArgumentList.Add("-i"); // アイドルスリープ抑止
                psi.ArgumentList.Add("-w"); // 指定 PID 終了時に自動終了
                psi.ArgumentList.Add(Environment.ProcessId.ToString());

                _caffeinateProcess = Process.Start(psi);
                if (_caffeinateProcess is null)
                {
                    return (false, "caffeinate の起動に失敗しました。");
                }
                return (true, null);
            }
            catch (Exception ex)
            {
                ReleaseLocked();
                return (false, $"caffeinate の起動に失敗しました: {ex.Message}");
            }
        }
    }

    public void Release()
    {
        lock (_gate)
        {
            ReleaseLocked();
        }
    }

    private void ReleaseLocked()
    {
        var proc = _caffeinateProcess;
        _caffeinateProcess = null;
        if (proc is null)
        {
            return;
        }
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(1000);
            }
        }
        catch
        {
            // 終了済み・権限不足等は無視
        }
        finally
        {
            proc.Dispose();
        }
    }

    /// <summary>
    /// 現在の給電状態と電池残量の概要文字列を返す（取得失敗時は「不明」）。
    /// </summary>
    public static string GetPowerStatusSummary()
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists(PmsetExecutable))
        {
            return "不明";
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = PmsetExecutable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-g");
            psi.ArgumentList.Add("batt");

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                return "不明";
            }

            string output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(2000))
            {
                try
                {
                    proc.Kill(entireProcessTree: true);
                }
                catch
                {
                    // 無視
                }
                return "不明";
            }

            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                return "不明";
            }

            bool onAc = output.Contains("'AC Power'", StringComparison.OrdinalIgnoreCase);
            bool onBattery = output.Contains("'Battery Power'", StringComparison.OrdinalIgnoreCase);
            var pctMatch = Regex.Match(output, @"(\d{1,3})%");

            if (!pctMatch.Success)
            {
                if (onAc)
                {
                    return "AC電源（電池なし）";
                }
                return "不明";
            }

            string pct = pctMatch.Groups[1].Value;
            if (onAc)
            {
                bool charging = output.Contains("; charging", StringComparison.OrdinalIgnoreCase);
                return charging ? $"AC電源（充電中） / {pct}%" : $"AC電源 / {pct}%";
            }
            if (onBattery)
            {
                return $"バッテリー駆動 / {pct}%";
            }
            return $"{pct}%";
        }
        catch
        {
            return "不明";
        }
    }

    private void OnProcessExit(object? sender, EventArgs e) => Release();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        Release();
    }
}

using System.Runtime.InteropServices;

namespace AstroFrame.App.Services;

public sealed record PowerStatusInfo(bool HasBattery, int? Percent, bool IsCharging, bool IsOnAcPower)
{
    public string FormatJa()
    {
        if (!HasBattery)
        {
            return IsOnAcPower ? "AC給電（電池なし）" : "電池なし";
        }
        string pct = Percent.HasValue ? $"{Percent.Value}%" : "不明";
        if (IsCharging) return $"充電中 {pct}";
        return IsOnAcPower ? $"AC給電 {pct}" : $"電池 {pct}";
    }
}

/// <summary>
/// Windows の電源状態 API（GetSystemPowerStatus）とスリープ抑止（SetThreadExecutionState）を扱う。
/// </summary>
public static class PowerService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [Flags]
    private enum ExecutionState : uint
    {
        EsAwayModeRequired = 0x00000040,
        EsContinuous = 0x80000000,
        EsDisplayRequired = 0x00000002,
        EsSystemRequired = 0x00000001,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private static bool _keepAwakeActive;

    public static PowerStatusInfo GetStatus()
    {
        try
        {
            if (!GetSystemPowerStatus(out var s))
            {
                return new PowerStatusInfo(false, null, false, true);
            }

            bool noBattery = s.BatteryFlag == 128 || s.BatteryFlag == 255;
            bool onAc = s.ACLineStatus == 1;
            bool charging = (s.BatteryFlag & 8) != 0;
            int? pct = !noBattery && s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : null;
            return new PowerStatusInfo(!noBattery, pct, charging, onAc);
        }
        catch
        {
            return new PowerStatusInfo(false, null, false, true);
        }
    }

    public static void SetKeepAwake(bool enable)
    {
        try
        {
            if (enable)
            {
                SetThreadExecutionState(ExecutionState.EsContinuous | ExecutionState.EsDisplayRequired | ExecutionState.EsSystemRequired);
                _keepAwakeActive = true;
            }
            else if (_keepAwakeActive)
            {
                ReleaseKeepAwake();
            }
        }
        catch
        {
            // 非対応環境では無視
        }
    }

    public static void ReleaseKeepAwake()
    {
        try
        {
            SetThreadExecutionState(ExecutionState.EsContinuous);
        }
        catch
        {
            // 無視
        }
        finally
        {
            _keepAwakeActive = false;
        }
    }
}

using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using AstroFrame.Core.Models;

namespace AstroFrame.App.Services;

public sealed record SystemInfoSnapshot(
    string Version,
    string OsDescription,
    string IpAddress,
    string PowerText,
    string FreeSpaceText,
    string DataDirectory);

/// <summary>
/// 設定画面に表示する端末情報を収集する。取得できない項目は「不明」とする。
/// </summary>
public static class SystemInfoService
{
    public static SystemInfoSnapshot Collect()
    {
        string os = Safe(() => RuntimeInformation.OSDescription, "不明");
        string ip = Safe(GetLocalIpAddress, "不明");
        string power = Safe(() => PowerService.GetStatus().FormatJa(), "不明");
        string dataDir = StorageService.Instance.DataDirectory;
        string free = Safe(() => GetFreeSpaceText(dataDir), "不明");
        return new SystemInfoSnapshot($"v{AppSettings.CurrentVersion}", os, ip, power, free, dataDir);
    }

    private static string GetLocalIpAddress()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var addr in ni.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    return addr.Address.ToString();
                }
            }
        }
        return "不明";
    }

    private static string GetFreeSpaceText(string path)
    {
        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return "不明";
        var drive = new DriveInfo(root);
        double gb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
        return $"{gb:F1} GB";
    }

    private static string Safe(Func<string> getter, string fallback)
    {
        try
        {
            string val = getter();
            return string.IsNullOrWhiteSpace(val) ? fallback : val;
        }
        catch
        {
            return fallback;
        }
    }
}

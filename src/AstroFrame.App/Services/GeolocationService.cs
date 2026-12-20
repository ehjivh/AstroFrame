using System.Runtime.InteropServices;
using Windows.Devices.Geolocation;

namespace AstroFrame.App.Services;

public sealed record GeolocationResult(
    bool Success,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    string? ErrorMessage)
{
    public static GeolocationResult Ok(double latitude, double longitude, double? accuracyMeters) =>
        new(true, latitude, longitude, accuracyMeters, null);

    public static GeolocationResult Fail(string errorMessage) =>
        new(false, 0, 0, null, errorMessage);
}

/// <summary>
/// Windows の位置情報 API（Windows.Devices.Geolocation）を使い、
/// ボタン操作時のみ現在地を 1 回取得する。常時取得は行わない。
/// 非パッケージ実行時などで利用できない場合は例外で落とさず手入力へ誘導する。
/// </summary>
public static class GeolocationService
{
    private const int HResultAccessDenied = unchecked((int)0x80070005);
    private const int HResultNoPackage = unchecked((int)0x80073D54);
    private const string ManualGuidance = "プリセット選択、または下の入力欄から緯度・経度を手入力してください。";

    public static async Task<GeolocationResult> GetCurrentLocationAsync()
    {
        try
        {
            var accessStatus = await Geolocator.RequestAccessAsync();
            switch (accessStatus)
            {
                case GeolocationAccessStatus.Denied:
                    return GeolocationResult.Fail(BuildDeniedMessage());
                case GeolocationAccessStatus.Unspecified:
                    return GeolocationResult.Fail(
                        $"位置情報の権限状態を確認できませんでした。Windows の位置情報設定を確認するか、{ManualGuidance}");
            }

            var geolocator = new Geolocator
            {
                DesiredAccuracy = PositionAccuracy.Default,
            };

            var position = await geolocator.GetGeopositionAsync(
                maximumAge: TimeSpan.FromMinutes(5),
                timeout: TimeSpan.FromSeconds(15));

            var coord = position?.Coordinate?.Point?.Position;
            if (!coord.HasValue)
            {
                return GeolocationResult.Fail($"現在地の座標を取得できませんでした。{ManualGuidance}");
            }

            double lat = coord.Value.Latitude;
            double lon = coord.Value.Longitude;
            if (double.IsNaN(lat) || double.IsInfinity(lat) || lat is < -90 or > 90
                || double.IsNaN(lon) || double.IsInfinity(lon) || lon is < -180 or > 180)
            {
                return GeolocationResult.Fail($"取得した位置情報の座標が有効範囲外でした。{ManualGuidance}");
            }

            double? accuracy = position?.Coordinate?.Accuracy;
            if (accuracy.HasValue && (double.IsNaN(accuracy.Value) || double.IsInfinity(accuracy.Value)))
            {
                accuracy = null;
            }

            return GeolocationResult.Ok(lat, lon, accuracy);
        }
        catch (UnauthorizedAccessException)
        {
            return GeolocationResult.Fail(BuildDeniedMessage());
        }
        catch (TimeoutException)
        {
            return GeolocationResult.Fail(
                $"位置情報の取得がタイムアウトしました。通信状態や位置情報サービスを確認するか、{ManualGuidance}");
        }
        catch (TaskCanceledException)
        {
            return GeolocationResult.Fail(
                $"位置情報の取得がキャンセルまたはタイムアウトしました。{ManualGuidance}");
        }
        catch (Exception ex) when (ex.HResult == HResultAccessDenied)
        {
            return GeolocationResult.Fail(BuildDeniedMessage());
        }
        catch (COMException ex) when (ex.HResult == HResultNoPackage)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}");
            return GeolocationResult.Fail(
                $"この実行環境では現在地の自動取得を利用できません。{ManualGuidance}");
        }
        catch (PlatformNotSupportedException ex)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name}: {ex.Message}");
            return GeolocationResult.Fail(
                $"この実行環境では現在地の自動取得を利用できません。{ManualGuidance}");
        }
        catch (NotSupportedException ex)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name}: {ex.Message}");
            return GeolocationResult.Fail(
                $"この実行環境では現在地の自動取得を利用できません。{ManualGuidance}");
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[位置情報取得エラー] {ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}");
            return GeolocationResult.Fail(
                $"現在地の取得に失敗しました。Windows の位置情報設定や通信状態を確認するか、{ManualGuidance}");
        }
    }

    private static string BuildDeniedMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"位置情報の利用が拒否されています。Windows の「設定 → プライバシーとセキュリティ → 位置情報」で「位置情報サービス」および「デスクトップ アプリに位置情報へのアクセスを許可する」を有効にしてください。許可しない場合は、{ManualGuidance}";
        }
        return $"位置情報の利用が拒否されています。Windows の「設定 → プライバシーとセキュリティ → 位置情報」で本アプリへのアクセスを許可してください。許可しない場合は、{ManualGuidance}";
    }
}

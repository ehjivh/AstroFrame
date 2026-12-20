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
/// </summary>
public static class GeolocationService
{
    private const int HResultAccessDenied = unchecked((int)0x80070005);

    public static async Task<GeolocationResult> GetCurrentLocationAsync()
    {
        try
        {
            var accessStatus = await Geolocator.RequestAccessAsync();
            switch (accessStatus)
            {
                case GeolocationAccessStatus.Denied:
                    return GeolocationResult.Fail(
                        "位置情報の利用が拒否されています。Windows の「設定 → プライバシーとセキュリティ → 位置情報」で本アプリへのアクセスを許可してください。");
                case GeolocationAccessStatus.Unspecified:
                    return GeolocationResult.Fail(
                        "位置情報の権限状態を確認できませんでした。Windows の位置情報設定を確認して再度お試しください。");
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
                return GeolocationResult.Fail("現在地の座標を取得できませんでした。");
            }

            double lat = coord.Value.Latitude;
            double lon = coord.Value.Longitude;
            if (double.IsNaN(lat) || double.IsInfinity(lat) || lat is < -90 or > 90
                || double.IsNaN(lon) || double.IsInfinity(lon) || lon is < -180 or > 180)
            {
                return GeolocationResult.Fail("取得した位置情報の座標が有効範囲外でした。");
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
            return GeolocationResult.Fail(
                "位置情報の利用が拒否されています。Windows の位置情報設定を確認してください。");
        }
        catch (TimeoutException)
        {
            return GeolocationResult.Fail(
                "位置情報の取得がタイムアウトしました。通信状態や位置情報サービスを確認して再度お試しください。");
        }
        catch (TaskCanceledException)
        {
            return GeolocationResult.Fail("位置情報の取得がキャンセルまたはタイムアウトしました。");
        }
        catch (Exception ex) when (ex.HResult == HResultAccessDenied)
        {
            return GeolocationResult.Fail(
                "位置情報へのアクセスが拒否されています。Windows の位置情報設定を確認してください。");
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[位置情報取得エラー] {ex.Message}");
            return GeolocationResult.Fail("現在地の取得に失敗しました。Windows の位置情報設定や通信状態を確認してください。");
        }
    }
}

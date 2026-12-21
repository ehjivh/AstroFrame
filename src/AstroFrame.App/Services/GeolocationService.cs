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
/// 配布形態（MSIX / unpackaged exe）に応じたガイダンスとエラー案内も本サービスで分岐する。
/// </summary>
public static class GeolocationService
{
    private const int HResultAccessDenied = unchecked((int)0x80070005);
    private const int HResultNoPackage = unchecked((int)0x80073D54);
    private const string ManualGuidance = "プリセット選択、または入力欄から緯度・経度を手入力してください。";

    public static string GetTooltipText() => AppRuntimeEnvironment.IsPackaged
        ? "MSIX の位置情報機能（Package.appxmanifest の location capability）を使って現在地を1回取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。"
        : "現在地を1回取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。非パッケージ版 exe では OS 位置情報 API が利用できない場合があります。";

    public static string GetPendingMessage() => AppRuntimeEnvironment.IsPackaged
        ? "現在地を取得中…（Windows の位置情報アクセス許可を求められた場合は許可してください）"
        : "現在地を取得中…（非パッケージ版 exe では環境により利用できない場合があります）";

    public static string GetGuidanceText()
    {
        if (AppRuntimeEnvironment.IsPackaged)
        {
            return "「現在地を取得」は押したときだけ現在地を1回取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。\n" +
                   "MSIX 版はパッケージマニフェスト（Package.appxmanifest）の位置情報機能（location capability）を使用します。利用するには Windows の「設定 → プライバシーとセキュリティ → 位置情報」で本アプリへのアクセスを許可してください。\n" +
                   $"取得できない場合は、{ManualGuidance}";
        }

        return "「現在地を取得」は押したときだけ現在地を1回取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。\n" +
               "非パッケージ版 exe 環境では OS の位置情報 API が利用できない、またはアクセスが拒否される場合があります。利用する場合は Windows の「設定 → プライバシーとセキュリティ → 位置情報」で「位置情報サービス」および「デスクトップ アプリに位置情報へのアクセスを許可する」を確認してください。\n" +
               $"利用できない場合は、すぐに{ManualGuidance}";
    }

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
                    return GeolocationResult.Fail(BuildUnspecifiedMessage());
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
            return GeolocationResult.Fail(BuildTimeoutMessage());
        }
        catch (TaskCanceledException)
        {
            return GeolocationResult.Fail(BuildTimeoutMessage());
        }
        catch (Exception ex) when (ex.HResult == HResultAccessDenied)
        {
            return GeolocationResult.Fail(BuildDeniedMessage());
        }
        catch (COMException ex) when (ex.HResult == HResultNoPackage)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}");
            return GeolocationResult.Fail(BuildUnavailableMessage());
        }
        catch (PlatformNotSupportedException ex)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name}: {ex.Message}");
            return GeolocationResult.Fail(BuildUnavailableMessage());
        }
        catch (NotSupportedException ex)
        {
            StorageService.Instance.AppendLog($"[位置情報未対応] {ex.GetType().Name}: {ex.Message}");
            return GeolocationResult.Fail(BuildUnavailableMessage());
        }
        catch (Exception ex)
        {
            StorageService.Instance.AppendLog($"[位置情報取得エラー] {ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}");
            return GeolocationResult.Fail(BuildGenericErrorMessage());
        }
    }

    private static string BuildDeniedMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"非パッケージ版 exe では位置情報の利用が拒否されています。Windows の「設定 → プライバシーとセキュリティ → 位置情報」で「位置情報サービス」および「デスクトップ アプリに位置情報へのアクセスを許可する」を確認してください。許可しない場合は、{ManualGuidance}";
        }
        return $"位置情報の利用が拒否されています。MSIX 版の location capability が有効な環境で、Windows の「設定 → プライバシーとセキュリティ → 位置情報」から本アプリへのアクセスを許可してください。許可しない場合は、{ManualGuidance}";
    }

    private static string BuildUnspecifiedMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"非パッケージ版 exe では位置情報の権限状態を確認できませんでした。OS 位置情報 API が利用できない環境の場合は、{ManualGuidance}";
        }
        return $"位置情報の権限状態を確認できませんでした。Windows の「設定 → プライバシーとセキュリティ → 位置情報」および MSIX パッケージの位置情報機能を確認するか、{ManualGuidance}";
    }

    private static string BuildUnavailableMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"この非パッケージ版 exe 環境では OS 位置情報 API を利用できません。{ManualGuidance}";
        }
        return $"この実行環境では現在地の自動取得を利用できません。{ManualGuidance}";
    }

    private static string BuildTimeoutMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"位置情報の取得がタイムアウトしました。非パッケージ版 exe では環境により利用できない場合があります。{ManualGuidance}";
        }
        return $"位置情報の取得がタイムアウトしました。通信状態や Windows の「設定 → プライバシーとセキュリティ → 位置情報」を確認するか、{ManualGuidance}";
    }

    private static string BuildGenericErrorMessage()
    {
        if (!AppRuntimeEnvironment.IsPackaged)
        {
            return $"非パッケージ版 exe で現在地の取得に失敗しました。OS 位置情報 API が利用できない・拒否されている可能性があります。{ManualGuidance}";
        }
        return $"現在地の取得に失敗しました。Windows の「設定 → プライバシーとセキュリティ → 位置情報」と通信状態を確認するか、{ManualGuidance}";
    }
}

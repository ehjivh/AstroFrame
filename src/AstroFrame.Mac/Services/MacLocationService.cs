using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace AstroFrame.Mac.Services;

public sealed record LocationResult(
    bool Success,
    double Latitude,
    double Longitude,
    double? AccuracyMeters,
    string? ErrorMessage);

/// <summary>
/// macOS CoreLocation（Objective-C ランタイム P/Invoke）で現在地を1回だけ取得する。
/// 偽の座標は一切返さず、権限拒否・非対応・タイムアウト時は理由と案内を返す。
/// </summary>
public static class MacLocationService
{
    private const string ObjCLib = "/usr/lib/libobjc.A.dylib";
    private const string CoreLocationLib = "/System/Library/Frameworks/CoreLocation.framework/CoreLocation";
    private const string DelegateClassName = "AstroFrameMacLocationDelegate";

    private const int AuthStatusNotDetermined = 0;
    private const int AuthStatusRestricted = 1;
    private const int AuthStatusDenied = 2;
    private const int AuthStatusAuthorizedAlways = 3;
    private const int AuthStatusAuthorizedWhenInUse = 4;

    private const int TimeoutMs = 15_000;
    private const string SystemSettingsGuidance =
        "「システム設定 → プライバシーとセキュリティ → 位置情報サービス」";
    private const string ManualFallbackGuidance =
        "緯度・経度を手入力するか、既定プリセットを選択してください。";

    public static string GetTooltipText() =>
        "CoreLocation から現在地を1回だけ取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。取得できない場合は手入力またはプリセット選択を利用してください。";

    public static string GetPendingMessage() =>
        "現在地を取得中…（macOS の位置情報許可ダイアログが表示された場合は許可してください）";

    public static string GetGuidanceText() =>
        "「現在地を取得」は押したときだけ CoreLocation から1回取得し、候補として入力欄へ反映します（自動保存・自動上書きはしません）。\n" +
        $"利用するには macOS の{SystemSettingsGuidance}で AstroFrame を許可してください" +
        "（dotnet run 等の .app バンドル外からの起動では許可ダイアログが表示されない場合があります）。\n" +
        $"取得できない場合は、{ManualFallbackGuidance}";

    [StructLayout(LayoutKind.Sequential)]
    private struct CLLocationCoordinate2D
    {
        public double Latitude;
        public double Longitude;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DidUpdateLocationsCallback(nint self, nint cmd, nint manager, nint locations);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DidFailWithErrorCallback(nint self, nint cmd, nint manager, nint error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DidChangeAuthCallback(nint self, nint cmd, nint manager);

    // GC によるデリゲート回収を防ぐため static readonly で保持
    private static readonly DidUpdateLocationsCallback s_didUpdateLocations = OnDidUpdateLocations;
    private static readonly DidFailWithErrorCallback s_didFailWithError = OnDidFailWithError;
    private static readonly DidChangeAuthCallback s_didChangeAuth = OnDidChangeAuthorization;

    private static readonly object s_gate = new();
    private static nint s_delegateClass;
    private static bool s_classRegistrationAttempted;
    private static nint s_activeManager;
    private static nint s_activeDelegate;
    private static TaskCompletionSource<LocationResult>? s_activeTcs;
    private static bool s_requestSent;

    private static nint s_selAlloc;
    private static nint s_selInit;
    private static nint s_selRelease;
    private static nint s_selLocationServicesEnabled;
    private static nint s_selAuthorizationStatus;
    private static nint s_selSetDelegate;
    private static nint s_selSetDesiredAccuracy;
    private static nint s_selRequestWhenInUseAuthorization;
    private static nint s_selRequestLocation;
    private static nint s_selStopUpdatingLocation;
    private static nint s_selCount;
    private static nint s_selLastObject;
    private static nint s_selCoordinate;
    private static nint s_selHorizontalAccuracy;

    [DllImport(ObjCLib)]
    private static extern nint objc_getClass(string name);

    [DllImport(ObjCLib)]
    private static extern nint sel_registerName(string name);

    [DllImport(ObjCLib)]
    private static extern nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);

    [DllImport(ObjCLib)]
    private static extern void objc_registerClassPair(nint cls);

    [DllImport(ObjCLib)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool class_addMethod(nint cls, nint name, nint imp, string types);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern nint objc_msgSend_nint(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_void(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_void_nint(nint receiver, nint selector, nint arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_void_double(nint receiver, nint selector, double arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern byte objc_msgSend_byte(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern double objc_msgSend_double(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static extern CLLocationCoordinate2D objc_msgSend_coord(nint receiver, nint selector);

    public static async Task<LocationResult> GetCurrentLocationAsync()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return new LocationResult(false, 0, 0, null,
                "現在地取得は macOS でのみ利用できます。緯度・経度を手入力してください。");
        }

        if (!NativeLibrary.TryLoad(CoreLocationLib, out _))
        {
            return new LocationResult(false, 0, 0, null,
                "CoreLocation フレームワークを読み込めませんでした。緯度・経度を手入力してください。");
        }

        TaskCompletionSource<LocationResult> tcs;
        lock (s_gate)
        {
            if (s_activeTcs is not null && !s_activeTcs.Task.IsCompleted)
            {
                return new LocationResult(false, 0, 0, null, "現在地を取得中です。完了までお待ちください。");
            }
            tcs = new TaskCompletionSource<LocationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            s_activeTcs = tcs;
            s_requestSent = false;
        }

        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => StartLocationRequestOnMainThread(tcs));
        }
        catch (Exception ex)
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                $"現在地取得の開始に失敗しました（{ex.Message}）。緯度・経度を手入力してください。"));
        }

        using var cts = new CancellationTokenSource();
        var timeoutTask = Task.Delay(TimeoutMs, cts.Token);
        var finished = await Task.WhenAny(tcs.Task, timeoutTask);
        if (finished == tcs.Task)
        {
            cts.Cancel();
            return await tcs.Task;
        }

        var timeoutResult = new LocationResult(false, 0, 0, null,
            $"現在地の取得がタイムアウトしました。macOS の{SystemSettingsGuidance}で許可されているか確認してください（dotnet run 等の .app バンドル外からの起動では許可ダイアログが表示されない場合があります）。取得できない場合は{ManualFallbackGuidance}");
        CompleteAndCleanup(timeoutResult);
        return await tcs.Task;
    }

    private static void StartLocationRequestOnMainThread(TaskCompletionSource<LocationResult> tcs)
    {
        if (!EnsureInitialized())
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                "CoreLocation の初期化に失敗しました。緯度・経度を手入力してください。"));
            return;
        }

        nint clClass = objc_getClass("CLLocationManager");
        if (clClass == nint.Zero)
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                "CLLocationManager を取得できませんでした。緯度・経度を手入力してください。"));
            return;
        }

        if (objc_msgSend_byte(clClass, s_selLocationServicesEnabled) == 0)
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                $"macOS の位置情報サービスが無効です。{SystemSettingsGuidance}を有効にするか、{ManualFallbackGuidance}"));
            return;
        }

        nint manager = objc_msgSend_nint(objc_msgSend_nint(clClass, s_selAlloc), s_selInit);
        if (manager == nint.Zero)
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                "CLLocationManager の生成に失敗しました。緯度・経度を手入力してください。"));
            return;
        }

        nint delObj = objc_msgSend_nint(objc_msgSend_nint(s_delegateClass, s_selAlloc), s_selInit);
        if (delObj == nint.Zero)
        {
            objc_msgSend_void(manager, s_selRelease);
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                "位置情報コールバックの生成に失敗しました。緯度・経度を手入力してください。"));
            return;
        }

        lock (s_gate)
        {
            if (!ReferenceEquals(s_activeTcs, tcs) || tcs.Task.IsCompleted)
            {
                objc_msgSend_void(delObj, s_selRelease);
                objc_msgSend_void(manager, s_selRelease);
                return;
            }
            s_activeManager = manager;
            s_activeDelegate = delObj;
        }

        objc_msgSend_void_nint(manager, s_selSetDelegate, delObj);
        objc_msgSend_void_double(manager, s_selSetDesiredAccuracy, 100.0); // kCLLocationAccuracyHundredMeters

        int status = (int)objc_msgSend_nint(manager, s_selAuthorizationStatus);
        HandleAuthorizationStatus(manager, status, allowRequestPermission: true);
    }

    private static void HandleAuthorizationStatus(nint manager, int status, bool allowRequestPermission)
    {
        switch (status)
        {
            case AuthStatusRestricted:
            case AuthStatusDenied:
                CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                    $"位置情報の利用が許可されていません。{SystemSettingsGuidance}で AstroFrame を許可するか、{ManualFallbackGuidance}"));
                break;

            case AuthStatusNotDetermined:
                if (allowRequestPermission)
                {
                    objc_msgSend_void(manager, s_selRequestWhenInUseAuthorization);
                }
                break;

            case AuthStatusAuthorizedAlways:
            case AuthStatusAuthorizedWhenInUse:
                lock (s_gate)
                {
                    if (s_requestSent)
                    {
                        return;
                    }
                    s_requestSent = true;
                }
                objc_msgSend_void(manager, s_selRequestLocation);
                break;

            default:
                CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                    $"不明な位置情報権限状態です（status={status}）。緯度・経度を手入力してください。"));
                break;
        }
    }

    private static bool EnsureInitialized()
    {
        if (s_delegateClass != nint.Zero)
        {
            return true;
        }
        if (s_classRegistrationAttempted)
        {
            return false;
        }
        s_classRegistrationAttempted = true;

        s_selAlloc = sel_registerName("alloc");
        s_selInit = sel_registerName("init");
        s_selRelease = sel_registerName("release");
        s_selLocationServicesEnabled = sel_registerName("locationServicesEnabled");
        s_selAuthorizationStatus = sel_registerName("authorizationStatus");
        s_selSetDelegate = sel_registerName("setDelegate:");
        s_selSetDesiredAccuracy = sel_registerName("setDesiredAccuracy:");
        s_selRequestWhenInUseAuthorization = sel_registerName("requestWhenInUseAuthorization");
        s_selRequestLocation = sel_registerName("requestLocation");
        s_selStopUpdatingLocation = sel_registerName("stopUpdatingLocation");
        s_selCount = sel_registerName("count");
        s_selLastObject = sel_registerName("lastObject");
        s_selCoordinate = sel_registerName("coordinate");
        s_selHorizontalAccuracy = sel_registerName("horizontalAccuracy");

        nint existing = objc_getClass(DelegateClassName);
        if (existing != nint.Zero)
        {
            s_delegateClass = existing;
            return true;
        }

        nint nsObject = objc_getClass("NSObject");
        if (nsObject == nint.Zero)
        {
            return false;
        }

        nint cls = objc_allocateClassPair(nsObject, DelegateClassName, 0);
        if (cls == nint.Zero)
        {
            return false;
        }

        bool ok = true;
        ok &= class_addMethod(
            cls,
            sel_registerName("locationManager:didUpdateLocations:"),
            Marshal.GetFunctionPointerForDelegate(s_didUpdateLocations),
            "v@:@@");
        ok &= class_addMethod(
            cls,
            sel_registerName("locationManager:didFailWithError:"),
            Marshal.GetFunctionPointerForDelegate(s_didFailWithError),
            "v@:@@");
        ok &= class_addMethod(
            cls,
            sel_registerName("locationManagerDidChangeAuthorization:"),
            Marshal.GetFunctionPointerForDelegate(s_didChangeAuth),
            "v@:@");

        objc_registerClassPair(cls);
        if (!ok)
        {
            return false;
        }

        s_delegateClass = cls;
        return true;
    }

    private static void OnDidUpdateLocations(nint self, nint cmd, nint manager, nint locations)
    {
        try
        {
            if (locations == nint.Zero || objc_msgSend_nint(locations, s_selCount) <= 0)
            {
                return;
            }
            nint location = objc_msgSend_nint(locations, s_selLastObject);
            if (location == nint.Zero)
            {
                return;
            }

            var coord = objc_msgSend_coord(location, s_selCoordinate);
            double accuracy = objc_msgSend_double(location, s_selHorizontalAccuracy);

            if (!double.IsFinite(coord.Latitude) || !double.IsFinite(coord.Longitude)
                || coord.Latitude is < -90 or > 90
                || coord.Longitude is < -180 or > 180)
            {
                CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                    "取得した座標値が不正でした。緯度・経度を手入力してください。"));
                return;
            }

            double? acc = double.IsFinite(accuracy) && accuracy >= 0 ? accuracy : null;
            CompleteAndCleanup(new LocationResult(true, coord.Latitude, coord.Longitude, acc, null));
        }
        catch (Exception ex)
        {
            CompleteAndCleanup(new LocationResult(false, 0, 0, null,
                $"位置情報の解析に失敗しました（{ex.Message}）。緯度・経度を手入力してください。"));
        }
    }

    private static void OnDidFailWithError(nint self, nint cmd, nint manager, nint error)
    {
        CompleteAndCleanup(new LocationResult(false, 0, 0, null,
            $"現在地の取得に失敗しました。macOS の{SystemSettingsGuidance}とネットワーク接続を確認するか、{ManualFallbackGuidance}"));
    }

    private static void OnDidChangeAuthorization(nint self, nint cmd, nint manager)
    {
        if (manager == nint.Zero)
        {
            return;
        }
        int status = (int)objc_msgSend_nint(manager, s_selAuthorizationStatus);
        HandleAuthorizationStatus(manager, status, allowRequestPermission: false);
    }

    private static void CompleteAndCleanup(LocationResult result)
    {
        TaskCompletionSource<LocationResult>? tcs;
        nint manager;
        nint delObj;

        lock (s_gate)
        {
            tcs = s_activeTcs;
            manager = s_activeManager;
            delObj = s_activeDelegate;
            s_activeManager = nint.Zero;
            s_activeDelegate = nint.Zero;
            s_activeTcs = null;
            s_requestSent = false;
        }

        if (manager != nint.Zero || delObj != nint.Zero)
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (manager != nint.Zero)
                    {
                        objc_msgSend_void(manager, s_selStopUpdatingLocation);
                        objc_msgSend_void_nint(manager, s_selSetDelegate, nint.Zero);
                        objc_msgSend_void(manager, s_selRelease);
                    }
                    if (delObj != nint.Zero)
                    {
                        objc_msgSend_void(delObj, s_selRelease);
                    }
                }
                catch
                {
                    // 解放例外でアプリを落とさない
                }
            });
        }

        tcs?.TrySetResult(result);
    }
}

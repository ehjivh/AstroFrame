using System.Text;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Diagnostics;
using AstroFrame.Core.Export;
using AstroFrame.Core.Logic;
using AstroFrame.Core.Models;
using AstroFrame.Core.SwitchBot;
using AstroFrame.Core.Weather;

Console.OutputEncoding = Encoding.UTF8;

int passed = 0;
int failed = 0;

void RunTest(string name, Action body)
{
    try
    {
        body();
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
    }
}

void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

void AssertNear(double actual, double expected, double tolerance, string label)
{
    if (double.IsNaN(actual) || Math.Abs(actual - expected) > tolerance)
    {
        throw new InvalidOperationException($"{label}: expected {expected} ± {tolerance}, actual {actual}");
    }
}

void AssertEqual<T>(T actual, T expected, string label)
{
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
    {
        throw new InvalidOperationException($"{label}: expected '{expected}', actual '{actual}'");
    }
}

// 1. 天文計算の基本・既知値
RunTest("天文計算: ユリウス日と基準新月", () =>
{
    double j2000 = AstronomyCalculator.JdFromDateTimeOffset(new DateTimeOffset(2000, 1, 1, 12, 0, 0, TimeSpan.Zero));
    AssertNear(j2000, 2451545.0, 1e-6, "J2000.0");

    var nm = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.NewMoonJd);
    AssertNear(nm.AgeDays, 0.0, 0.01, "新月月齢");
    Assert(nm.Illumination < 0.02, $"新月の輝面比が大きすぎます: {nm.Illumination}");
    AssertEqual(nm.PhaseNameJa, "新月", "新月名");

    var fm = AstronomyCalculator.GetMoonPhase(AstronomyCalculator.NewMoonJd + AstronomyCalculator.SynodicMonth / 2.0);
    AssertNear(fm.AgeDays, AstronomyCalculator.SynodicMonth / 2.0, 0.1, "満月月齢");
    Assert(fm.Illumination > 0.95, $"満月の輝面比が小さすぎます: {fm.Illumination}");
    AssertEqual(fm.PhaseNameJa, "満月", "満月名");
});

RunTest("天文計算: 北極星の高度は観測緯度にほぼ一致する", () =>
{
    double jd = AstronomyCalculator.JdFromDateTimeOffset(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
    var h = AstronomyCalculator.EquatorialToHorizontal(37.94617, 89.26414, jd, 35.68, 139.69);
    AssertNear(h.AltitudeDeg, 35.68, 1.0, "東京での北極星高度");
    AssertEqual(AstronomyCalculator.AzimuthNameJa(0.0), "北", "方位0度");
    AssertEqual(AstronomyCalculator.AzimuthNameJa(90.0), "東", "方位90度");
    AssertEqual(AstronomyCalculator.AzimuthNameJa(180.0), "南", "方位180度");
    AssertEqual(AstronomyCalculator.AzimuthNameJa(270.0), "西", "方位270度");
});

RunTest("天文計算: 東京の夏至・冬至の日の入り時刻", () =>
{
    double summerMidnight = AstronomyCalculator.JstMidnightJd(2026, 6, 21);
    var summer = AstronomyCalculator.GetSunEvents(35.68, 139.69, summerMidnight);
    Assert(summer.SunriseJd.HasValue && summer.SunsetJd.HasValue, "夏至の出入りが算出されること");
    var summerSet = AstronomyCalculator.JdToDateTimeOffset(summer.SunsetJd!.Value).ToOffset(TimeSpan.FromHours(9));
    Assert(summerSet.Hour == 19 || (summerSet.Hour == 18 && summerSet.Minute >= 50), $"夏至の日の入りが想定外: {summerSet:HH:mm}");

    double winterMidnight = AstronomyCalculator.JstMidnightJd(2026, 12, 22);
    var winter = AstronomyCalculator.GetSunEvents(35.68, 139.69, winterMidnight);
    Assert(winter.SunriseJd.HasValue && winter.SunsetJd.HasValue, "冬至の出入りが算出されること");
    var winterSet = AstronomyCalculator.JdToDateTimeOffset(winter.SunsetJd!.Value).ToOffset(TimeSpan.FromHours(9));
    Assert(winterSet.Hour == 16 && winterSet.Minute >= 20 && winterSet.Minute <= 45, $"冬至の日の入りが想定外: {winterSet:HH:mm}");
});

RunTest("天文計算: 惑星7天体・二十四節気・旧暦", () =>
{
    double jd = AstronomyCalculator.JdFromDateTimeOffset(new DateTimeOffset(2026, 12, 16, 11, 0, 0, TimeSpan.Zero));
    foreach (var key in AstronomyCalculator.PlanetKeys)
    {
        var pos = AstronomyCalculator.GetPlanetPosition(key, jd);
        Assert(!double.IsNaN(pos.Magnitude) && pos.DistanceAu > 0, $"{key} の位置・等級が妥当であること");
    }

    var term = AstronomyCalculator.GetSolarTerm(jd);
    AssertEqual(term.Current, "大雪", "2026-12-16の節気");
    AssertEqual(term.NextName, "冬至", "2026-12-16の次の節気");
    Assert(term.NextJd.HasValue, "次の節気日時が算出されること");

    AssertEqual(AstronomyCalculator.GetSolarTermOnDate(2026, 12, 22), "冬至", "2026-12-22は冬至当日");
    AssertEqual(AstronomyCalculator.GetSolarTermOnDate(2026, 6, 21), "夏至", "2026-06-21は夏至当日");
    AssertEqual(AstronomyCalculator.GetSolarTermOnDate(2026, 3, 20), "春分", "2026-03-20は春分当日");
    Assert(AstronomyCalculator.GetSolarTermOnDate(2026, 12, 16) is null, "2026-12-16は節気当日でない");
    Assert(AstronomyCalculator.GetSolarTermOnDate(2026, 12, 21) is null, "2026-12-21は節気当日でない");
    Assert(AstronomyCalculator.GetSolarTermOnDate(2026, 12, 23) is null, "2026-12-23は節気当日でない");

    var kyureki = AstronomyCalculator.GetLunisolarDate(jd);
    Assert(kyureki is not null && kyureki.Month is >= 1 and <= 12 && kyureki.Day is >= 1 and <= 30, "旧暦が妥当な範囲であること");
});

// 2. 星図カタログ
RunTest("星図データ: 件数とインデックス整合性", () =>
{
    var cat = StarCatalog.Default;
    Assert(cat.Stars.Count > 700, $"星数が不足: {cat.Stars.Count}");
    Assert(cat.Segments.Count > 700, $"線分数が不足: {cat.Segments.Count}");
    AssertEqual(cat.ConstellationNames.Count, 88, "88星座名");
    AssertEqual(cat.BrightStars.Count, 100, "明るい星100件");

    foreach (var seg in cat.Segments)
    {
        Assert(seg.StartIndex >= 0 && seg.StartIndex < cat.Stars.Count, $"線分始点が範囲外: {seg}");
        Assert(seg.EndIndex >= 0 && seg.EndIndex < cat.Stars.Count, $"線分終点が範囲外: {seg}");
        Assert(cat.ConstellationNames.ContainsKey(seg.Constellation), $"星座略符が未登録: {seg.Constellation}");
    }

    var (eastX, _) = StarCatalog.ProjectAltAz(0, 90, 100, 100, 50);
    AssertNear(eastX, 50, 1e-6, "東が左であること");
    var (_, northY) = StarCatalog.ProjectAltAz(0, 0, 100, 100, 50);
    AssertNear(northY, 50, 1e-6, "北が上であること");
});

// 3. 観望スコア
RunTest("観望スコア: 17:00〜翌08:00 の採点とおすすめ時間帯", () =>
{
    var w = ObservingScore.CalculateBestWindow(34.23, 135.17, 2026, 12, 16);
    Assert(w.Hourly.Count == 16, $"時間別スロット数: {w.Hourly.Count}");
    Assert(w.StartTime <= w.BestTime && w.BestTime < w.EndTime, "開始 <= 最良 < 終了");
    Assert(w.BestScore > 0.0, $"最良スコアが正であること: {w.BestScore}");
});

// 4. 流星群
RunTest("流星群: 11群登録・年跨ぎしぶんぎ座・ふたご座極大期", () =>
{
    AssertEqual(MeteorShowers.All.Count, 11, "流星群数");
    var jan4 = MeteorShowers.GetActiveShowers(1, 4);
    Assert(jan4.Any(s => s.Name == "しぶんぎ座流星群" && s.NearPeak), "1/4にしぶんぎ座流星群が極大期");
    var dec30 = MeteorShowers.GetActiveShowers(12, 30);
    Assert(dec30.Any(s => s.Name == "しぶんぎ座流星群" && !s.NearPeak), "12/30にしぶんぎ座流星群が活動中（極大期外）");
    var dec14 = MeteorShowers.GetActiveShowers(12, 14);
    Assert(dec14.Any(s => s.Name == "ふたご座流星群" && s.NearPeak), "12/14にふたご座流星群が極大期");
});

// 5. 地点・設定
RunTest("地点と設定: 9プリセット・カスタム地点・テーマ4択・JSON往復", () =>
{
    AssertEqual(LocationProfile.Defaults.Count, 9, "地点プリセット数");
    AssertEqual(LocationProfile.Defaults[0].Id, "wakayama", "先頭プリセットID");
    AssertEqual(LocationProfile.Defaults[0].Label, "和歌山県", "先頭プリセット名");
    AssertEqual(LocationProfile.Defaults[0].AreaLabel, "和歌山県北部", "和歌山予報区");
    AssertEqual(LocationProfile.Defaults[0].JmaOffice, "300000", "和歌山オフィスコード");
    AssertEqual(LocationProfile.Defaults[0].JmaSubarea, "300010", "和歌山サブエリアコード");
    Assert(!LocationProfile.IsPresetId("home"), "homeはプリセットに含まれない");
    Assert(!LocationProfile.IsPresetId("work"), "workはプリセットに含まれない");
    AssertEqual(LocationProfile.GetById("tokyo").JmaOffice, "130000", "東京オフィスコード");

    var defaults = new AppSettings();
    AssertEqual(defaults.ProfileId, "wakayama", "既定地点ID");
    AssertEqual(defaults.Theme, "auto", "既定テーマ");
    AssertEqual(defaults.RedMode, false, "既定赤色表示モードOFF");
    AssertEqual(defaults.AutoSwitch, false, "既定自動切替OFF");
    AssertEqual(defaults.FontFamily, AppSettings.DefaultFontFamily, "既定フォント");
    AssertEqual(defaults.ShowExportButtons, true, "既定エクスポートボタン表示ON");
    AssertEqual(defaults.ExportFormat, "png", "既定エクスポート形式PNG");
    AssertEqual(defaults.StarLines, true, "既定星座線ON");
    AssertEqual(defaults.StarConstellationNames, true, "既定星座名ON");
    AssertEqual(defaults.StarNames, true, "既定恒星名ON");
    AssertEqual(defaults.StarShowPlanets, true, "既定惑星表示ON");
    AssertEqual(defaults.StarPlanetNames, true, "既定惑星名ON");
    AssertEqual(defaults.StarSatellites, true, "既定人工衛星ON");
    AssertEqual(defaults.StarSatelliteNames, true, "既定人工衛星名ON");
    AssertEqual(defaults.StarAircraft, false, "既定飛行機OFF");
    AssertEqual(defaults.StarAircraftNames, true, "既定飛行機名ON");
    AssertEqual(defaults.StarShowIss, true, "既定ISS表示ON");
    AssertEqual(defaults.StarShowGrid, true, "既定グリッドON");
    AssertEqual(defaults.StarShowEcliptic, true, "既定黄道線ON");
    AssertEqual(defaults.WeatherRefreshIntervalMinutes, 15, "既定天気取得頻度15分");
    AssertEqual(defaults.SatelliteRefreshIntervalMinutes, 15, "既定人工衛星取得頻度15分");
    AssertEqual(defaults.AircraftRefreshIntervalMinutes, 15, "既定飛行機取得頻度15分");
    AssertEqual(defaults.SwitchBotRefreshIntervalMinutes, 15, "既定SwitchBot取得頻度15分");
    AssertEqual(defaults.CalendarRefreshIntervalMinutes, 15, "既定Googleカレンダー取得頻度15分");

    foreach (var t in new[] { "dark", "light", "auto", "system" })
    {
        var ts = new AppSettings { Theme = t };
        ts.Normalize();
        AssertEqual(ts.Theme, t, $"テーマ許容値 {t}");
    }
    var invalidTheme = new AppSettings { Theme = "sepia", FontFamily = "Unknown Font", ExportFormat = "bmp" };
    invalidTheme.Normalize();
    AssertEqual(invalidTheme.Theme, "auto", "不正テーマはautoへフォールバック");
    AssertEqual(invalidTheme.FontFamily, AppSettings.DefaultFontFamily, "不正フォントは既定へフォールバック");
    AssertEqual(invalidTheme.ExportFormat, "png", "不正エクスポート形式はpngへフォールバック");

    // 最寄りプリセット自動選択と明示指定
    var settings = new AppSettings
    {
        ProfileId = "custom_auto",
        Theme = "system",
        FontFamily = "Meiryo UI",
        ShowExportButtons = false,
        ExportFormat = "pdf",
        RedMode = true,
        AutoSwitch = true,
        StarLines = false,
        StarConstellationNames = false,
        StarNames = true,
        StarShowPlanets = true,
        StarPlanetNames = false,
        StarSatellites = true,
        StarSatelliteNames = false,
        StarAircraft = false,
        StarAircraftNames = false,
        StarShowIss = false,
        StarShowGrid = false,
        StarShowEcliptic = false,
        CustomLocations = new List<CustomLocationEntry>
        {
            new()
            {
                Id = "custom_auto",
                Label = "観測地（自動予報区）",
                Latitude = 35.60,
                Longitude = 139.70,
                WeatherPresetId = null,
            },
            new()
            {
                Id = "custom_explicit",
                Label = "観測地（明示予報区）",
                Latitude = 35.00,
                Longitude = 135.75,
                WeatherPresetId = "osaka",
            },
        },
        GoogleCalendars = new List<CalendarEntry>
        {
            new() { Key = "cal_1", Label = "個人" },
            new() { Key = "cal_2", Label = "天文" },
            new() { Key = "cal_1", Label = "重複" },
        },
    };
    settings.Normalize();

    var resolvedAuto = LocationProfile.Resolve(settings);
    AssertEqual(resolvedAuto.Label, "観測地（自動予報区）", "カスタム地点名");
    AssertNear(resolvedAuto.Latitude, 35.60, 1e-6, "カスタム緯度");
    AssertEqual(resolvedAuto.JmaOffice, "130000", "最寄りプリセット（東京）の予報区流用");

    settings.ProfileId = "custom_explicit";
    var resolvedExplicit = LocationProfile.Resolve(settings);
    AssertEqual(resolvedExplicit.JmaOffice, "270000", "明示指定プリセット（大阪）の予報区使用");

    var roundTripped = AppSettings.FromJson(settings.ToJson());
    AssertEqual(roundTripped.ProfileId, "custom_explicit", "JSON往復 選択地点の永続化");
    AssertEqual(roundTripped.CustomLocations.Count, 2, "JSON往復 カスタム地点数");
    AssertEqual(roundTripped.Theme, "system", "JSON往復 テーマsystem");
    AssertEqual(roundTripped.FontFamily, "Meiryo UI", "JSON往復 フォント");
    AssertEqual(roundTripped.ShowExportButtons, false, "JSON往復 エクスポートボタン非表示");
    AssertEqual(roundTripped.ExportFormat, "pdf", "JSON往復 エクスポート形式pdf");
    AssertEqual(roundTripped.RedMode, true, "JSON往復 赤色表示モードON");
    AssertEqual(roundTripped.AutoSwitch, true, "JSON往復 自動切替ON保持");
    AssertEqual(roundTripped.StarLines, false, "JSON往復 星座線OFF");
    AssertEqual(roundTripped.StarConstellationNames, false, "JSON往復 星座名OFF");
    AssertEqual(roundTripped.StarNames, true, "JSON往復 恒星名ON");
    AssertEqual(roundTripped.StarPlanetNames, false, "JSON往復 惑星名OFF");
    AssertEqual(roundTripped.StarSatelliteNames, false, "JSON往復 人工衛星名OFF");
    AssertEqual(roundTripped.StarAircraft, false, "JSON往復 飛行機既定OFF");
    AssertEqual(roundTripped.StarAircraftNames, false, "JSON往復 飛行機名OFF");
    AssertEqual(roundTripped.StarShowIss, false, "JSON往復 ISS非表示");
    AssertEqual(roundTripped.StarShowGrid, false, "JSON往復 グリッド非表示");
    AssertEqual(roundTripped.StarShowEcliptic, false, "JSON往復 黄道線非表示");
    AssertEqual(roundTripped.GoogleCalendars.Count, 2, "JSON往復 カレンダー複数件・重複除去");

    // 取得頻度の下限・0/負値・上限・JSON往復・旧 settings.json 移行
    var intervalSettings = new AppSettings
    {
        WeatherRefreshIntervalMinutes = 1,
        SatelliteRefreshIntervalMinutes = 5,
        AircraftRefreshIntervalMinutes = 1,
        SwitchBotRefreshIntervalMinutes = 0,
        CalendarRefreshIntervalMinutes = 2000,
    };
    intervalSettings.Normalize();
    AssertEqual(intervalSettings.WeatherRefreshIntervalMinutes, AppSettings.MinWeatherRefreshIntervalMinutes, "天気下限クランプ");
    AssertEqual(intervalSettings.SatelliteRefreshIntervalMinutes, AppSettings.MinSatelliteRefreshIntervalMinutes, "人工衛星下限クランプ");
    AssertEqual(intervalSettings.AircraftRefreshIntervalMinutes, AppSettings.MinAircraftRefreshIntervalMinutes, "飛行機下限クランプ");
    AssertEqual(intervalSettings.SwitchBotRefreshIntervalMinutes, AppSettings.DefaultRefreshIntervalMinutes, "0値は既定15分へ");
    AssertEqual(intervalSettings.CalendarRefreshIntervalMinutes, AppSettings.MaxRefreshIntervalMinutes, "上限クランプ");

    var customIntervals = new AppSettings
    {
        WeatherRefreshIntervalMinutes = 30,
        SatelliteRefreshIntervalMinutes = 180,
        AircraftRefreshIntervalMinutes = 5,
        SwitchBotRefreshIntervalMinutes = 10,
        CalendarRefreshIntervalMinutes = 60,
    };
    var rtIntervals = AppSettings.FromJson(customIntervals.ToJson());
    AssertEqual(rtIntervals.WeatherRefreshIntervalMinutes, 30, "JSON往復 天気取得頻度");
    AssertEqual(rtIntervals.SatelliteRefreshIntervalMinutes, 180, "JSON往復 人工衛星取得頻度");
    AssertEqual(rtIntervals.AircraftRefreshIntervalMinutes, 5, "JSON往復 飛行機取得頻度");
    AssertEqual(rtIntervals.SwitchBotRefreshIntervalMinutes, 10, "JSON往復 SwitchBot取得頻度");
    AssertEqual(rtIntervals.CalendarRefreshIntervalMinutes, 60, "JSON往復 カレンダー取得頻度");
});

RunTest("設定移行: 旧 settings.json を読み込んでも落ちず移行される", () =>
{
    const string legacyJsonWithManual = """
        {
          "profileId": "home",
          "useManualCoordinates": true,
          "manualLatitude": 35.05,
          "manualLongitude": 135.50,
          "theme": "dark",
          "autoSwitch": true,
          "starLabels": false,
          "powerMode": "battery",
          "nightDim": true,
          "ultraLowPower": true,
          "brightness": 12
        }
        """;
    var migrated = AppSettings.FromJson(legacyJsonWithManual);
    AssertEqual(migrated.CustomLocations.Count, 1, "旧手動座標がカスタム地点へ移行");
    AssertEqual(migrated.ProfileId, migrated.CustomLocations[0].Id, "移行先カスタム地点が選択中");
    AssertNear(LocationProfile.Resolve(migrated).Latitude, 35.05, 1e-6, "移行後の緯度");
    AssertEqual(LocationProfile.Resolve(migrated).JmaOffice, "300000", "旧homeの予報区(和歌山)を継承");
    AssertEqual(migrated.UseManualCoordinates, false, "旧手動座標フラグをクリア");
    AssertEqual(migrated.Theme, "dark", "既存テーマ保持");
    AssertEqual(migrated.AutoSwitch, true, "既存の自動切替ON設定を尊重");
    AssertEqual(migrated.StarConstellationNames, false, "旧starLabels=falseを星座名へ移行");
    AssertEqual(migrated.StarNames, false, "旧starLabels=falseを恒星名へ移行");
    AssertEqual(migrated.StarPlanetNames, false, "旧starLabels=falseを惑星名へ移行");
    AssertEqual(migrated.StarSatelliteNames, false, "旧starLabels=falseを人工衛星名へ移行");
    AssertEqual(migrated.StarAircraftNames, false, "旧starLabels=falseを飛行機名へ移行");
    Assert(!migrated.ToJson().Contains("\"starLabels\""), "保存JSONに旧starLabelsを出力しない");

    const string legacyWorkJson = """
        {
          "profileId": "work",
          "powerMode": "mains",
          "ultraLowPower": false
        }
        """;
    var migratedWork = AppSettings.FromJson(legacyWorkJson);
    AssertEqual(migratedWork.ProfileId, "wakayama", "旧workがwakayamaへ移行");
    AssertEqual(migratedWork.Theme, "auto", "未指定テーマはauto");
    AssertEqual(migratedWork.RedMode, false, "未指定赤色表示モードはOFF");
    AssertEqual(migratedWork.AutoSwitch, false, "未指定自動切替は既定OFF");
    AssertEqual(migratedWork.StarNames, true, "未指定の恒星名は既定ON");
    AssertEqual(migratedWork.WeatherRefreshIntervalMinutes, 15, "旧設定移行 天気取得頻度15分");
    AssertEqual(migratedWork.SatelliteRefreshIntervalMinutes, 15, "旧設定移行 人工衛星取得頻度15分");
    AssertEqual(migratedWork.AircraftRefreshIntervalMinutes, 15, "旧設定移行 飛行機取得頻度15分");
    AssertEqual(migratedWork.SwitchBotRefreshIntervalMinutes, 15, "旧設定移行 SwitchBot取得頻度15分");
    AssertEqual(migratedWork.CalendarRefreshIntervalMinutes, 15, "旧設定移行 カレンダー取得頻度15分");
});

RunTest("地点切替回帰: 全プリセット・カスタム地点・天気未取得・予報区差分", () =>
{
    var s = new AppSettings();
    double jd = AstronomyCalculator.JdFromDateTimeOffset(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    foreach (var p in LocationProfile.Defaults)
    {
        s.ProfileId = p.Id;
        s.Normalize();
        var resolved = LocationProfile.Resolve(s);
        var sun = AstronomyCalculator.GetSunEvents(resolved.Latitude, resolved.Longitude, jd);
        var score = ObservingScore.CalculateBestWindow(resolved.Latitude, resolved.Longitude, 2026, 12, 20);
        Assert(!double.IsNaN(score.BestScore) && sun.Transit.AltitudeDeg > -90, $"{p.Id} 計算正常");
    }

    var wakayama = LocationProfile.GetById("wakayama");
    var tokyo = LocationProfile.GetById("tokyo");
    var customSameArea = LocationProfile.ToProfile(new CustomLocationEntry
    {
        Id = "custom_wk",
        Label = "和歌山観測地",
        Latitude = 34.25,
        Longitude = 135.20,
        WeatherPresetId = "wakayama",
    });
    var customNearestSapporo = LocationProfile.ToProfile(new CustomLocationEntry
    {
        Id = "custom_sp",
        Label = "北海道観測地",
        Latitude = 43.10,
        Longitude = 141.40,
        WeatherPresetId = null,
    });

    Assert(ScheduleLogic.ShouldResetWeatherState(wakayama, tokyo), "和歌山→東京で天気リセット");
    Assert(ScheduleLogic.ShouldResetWarningBaseline(wakayama, tokyo), "和歌山→東京で警報ベースラインリセット");
    Assert(!ScheduleLogic.ShouldResetWeatherState(wakayama, customSameArea), "同一予報区カスタム地点では不要");
    Assert(ScheduleLogic.ShouldResetWeatherState(wakayama, customNearestSapporo), "最寄り札幌への切替で天気リセット");

    // 天気データ未取得・欠損時でも落ちない
    Assert(JmaWeatherParser.ParseForecast(null, "300010", "和歌山") is null, "null予報JSON");
    Assert(JmaWeatherParser.ParseForecast("{broken", "300010", "和歌山") is null, "不正予報JSON");
    AssertEqual(JmaWeatherParser.ParseWarnings(null, "3020100").Count, 0, "null警報JSON");
    Assert(JmaWeatherParser.FindForecastForDate(null, new DateOnly(2026, 12, 20)) is null, "null予報日付検索");
    AssertEqual(JmaWeatherParser.BuildTodayTimeline(null).Count, 0, "null時系列");

    // 選択中カスタム地点を削除した後のフォールバック
    s.CustomLocations.Add(new CustomLocationEntry { Id = "temp_loc", Label = "一時", Latitude = 35.0, Longitude = 135.0 });
    s.ProfileId = "temp_loc";
    s.CustomLocations.Clear();
    s.Normalize();
    AssertEqual(s.ProfileId, "wakayama", "削除後 wakayama へフォールバック");
});

// 6. 自動切替・祝日・バージョン比較・リリース解釈
RunTest("自動切替境界と新規警報検出", () =>
{
    var baseDay = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.FromHours(9));
    var dusk = new DateTimeOffset(2026, 12, 16, 18, 25, 0, TimeSpan.FromHours(9));
    AssertEqual(ScheduleLogic.GetAutoScreen(5, baseDay.AddHours(5), dusk), "clock", "5時は時計");
    AssertEqual(ScheduleLogic.GetAutoScreen(6, baseDay.AddHours(6), dusk), "weather", "6時は天気");
    AssertEqual(ScheduleLogic.GetAutoScreen(8, baseDay.AddHours(8), dusk), "weather", "8時は天気");
    AssertEqual(ScheduleLogic.GetAutoScreen(9, baseDay.AddHours(9), dusk), "home", "9時はホーム");
    AssertEqual(ScheduleLogic.GetAutoScreen(17, baseDay.AddHours(17), dusk), "home", "17時は薄明前のためホーム");
    AssertEqual(ScheduleLogic.GetAutoScreen(19, baseDay.AddHours(19), dusk), "starchart", "19時は星図");
    AssertEqual(ScheduleLogic.GetAutoScreen(23, baseDay.AddHours(23), dusk), "clock", "23時は時計");

    Assert(ScheduleLogic.HasNewWarning(new[] { "14" }, new[] { "14", "03" }), "新規警報検出");
    Assert(!ScheduleLogic.HasNewWarning(new[] { "14" }, new[] { "14" }), "既知警報のみは新規でない");

    var clockDt = new DateTimeOffset(2026, 12, 20, 21, 5, 0, TimeSpan.FromHours(9));
    var (dateLine, detailLine) = ScheduleLogic.FormatClockFooter(clockDt, "和歌山県", 10.5, "上弦過ぎの月");
    AssertEqual(dateLine, "2026年12月20日（日）", "時計フッター1段目（日付と曜日）");
    AssertEqual(detailLine, "和歌山県　月齢 10.5（上弦過ぎの月）", "時計フッター2段目（地点と月齢）");
});

RunTest("日本の祝日: 振替休日・国民の休日", () =>
{
    var sep2026 = ScheduleLogic.GetJapaneseHolidaysInMonth(2026, 9);
    AssertEqual(sep2026[21], "敬老の日", "2026年9月21日敬老の日");
    AssertEqual(sep2026[22], "国民の休日", "2026年9月22日国民の休日");
    AssertEqual(sep2026[23], "秋分の日", "2026年9月23日秋分の日");

    var may2026 = ScheduleLogic.GetJapaneseHolidaysInMonth(2026, 5);
    AssertEqual(may2026[6], "振替休日", "2026年5月6日振替休日");
});

RunTest("バージョン比較とGitHubリリースJSON解釈", () =>
{
    AssertEqual(ScheduleLogic.CompareVersions("v0.2.0", "0.1.9"), 1, "v0.2.0 > 0.1.9");
    AssertEqual(ScheduleLogic.CompareVersions("0.1.0", "v0.1.0"), 0, "同値");
    var rel = ScheduleLogic.ParseReleaseJson("""
        {
          "tag_name": "v0.2.0",
          "html_url": "https://github.com/ehjivh/Windows-Astroframe/releases/tag/v0.2.0",
          "assets": [
            { "name": "AstroFrame_0.2.0_x64.msix", "browser_download_url": "https://example.invalid/AstroFrame.msix" }
          ]
        }
        """);
    Assert(rel is not null && rel.Tag == "v0.2.0" && rel.Url.EndsWith(".msix"), "MSIXアセット優先解釈");
});

// 7. 気象庁 JSON サンプル解釈
RunTest("気象庁JSON: 予報・週間・警報（令和8年形式）マージ", () =>
{
    string forecastJson = """
        [
          {
            "publishingOffice": "和歌山地方気象台",
            "reportDatetime": "2026-12-16T17:00:00+09:00",
            "timeSeries": [
              {
                "timeDefines": ["2026-12-16T17:00:00+09:00", "2026-12-17T00:00:00+09:00"],
                "areas": [
                  {
                    "area": { "name": "北部", "code": "300010" },
                    "weatherCodes": ["100", "201"],
                    "weathers": ["晴れ", "くもり　時々　晴れ"],
                    "winds": ["北西の風", "北の風"]
                  }
                ]
              },
              {
                "timeDefines": ["2026-12-16T18:00:00+09:00", "2026-12-17T00:00:00+09:00"],
                "areas": [
                  {
                    "area": { "name": "北部", "code": "300010" },
                    "pops": ["10", "20"]
                  }
                ]
              },
              {
                "timeDefines": ["2026-12-17T00:00:00+09:00", "2026-12-17T09:00:00+09:00"],
                "areas": [
                  {
                    "area": { "name": "和歌山", "code": "65042" },
                    "temps": ["5", "12"]
                  }
                ]
              }
            ]
          },
          {
            "timeSeries": [
              {
                "timeDefines": ["2026-12-17T00:00:00+09:00"],
                "areas": [
                  {
                    "area": { "name": "和歌山県", "code": "300000" },
                    "weatherCodes": ["201"],
                    "pops": ["20"],
                    "reliabilities": ["A"]
                  }
                ]
              },
              {
                "timeDefines": ["2026-12-17T00:00:00+09:00"],
                "areas": [
                  {
                    "area": { "name": "和歌山", "code": "65042" },
                    "tempsMin": ["5"],
                    "tempsMax": ["12"]
                  }
                ]
              }
            ]
          }
        ]
        """;

    var fc = JmaWeatherParser.ParseForecast(forecastJson, "300010", "和歌山");
    Assert(fc is not null, "予報が解釈できること");
    AssertEqual(fc!.Days.Count, 2, "日数");
    AssertEqual(fc.Days[0].WeatherCode, "100", "今日のコード");
    AssertEqual(fc.Days[1].TempMin, 5, "明日最低気温");
    AssertEqual(fc.Days[1].TempMax, 12, "明日最高気温");
    AssertEqual(fc.Days[1].Temps.Count, 2, "明日時刻別気温スロット数");
    AssertEqual(fc.Weekly.Count, 1, "週間予報件数");

    var todayTimeline = JmaWeatherParser.BuildTodayTimeline(fc.Days[0]);
    AssertEqual(todayTimeline.Count, 1, "今日の時系列スロット数");
    AssertEqual(todayTimeline[0].Hour, 18, "今日の時系列時刻");
    AssertEqual(todayTimeline[0].Pop, 10, "今日の時系列降水確率");

    var tomorrowTimeline = JmaWeatherParser.BuildTodayTimeline(fc.Days[1]);
    AssertEqual(tomorrowTimeline.Count, 2, "明日の時系列統合数");
    AssertEqual(tomorrowTimeline[0].Pop, 20, "0時の降水確率");
    AssertEqual(tomorrowTimeline[0].TempC, 5, "0時の気温");
    AssertEqual(tomorrowTimeline[1].TempC, 12, "9時の気温");

    // 異なるエリアコード指定でもフォールバックして落ちない
    var fallbackFc = JmaWeatherParser.ParseForecast(forecastJson, "999999", "未知エリア");
    Assert(fallbackFc is not null && fallbackFc.Days.Count == 2, "未知エリアコードフォールバック");

    AssertEqual(JmaWeatherParser.GetIconKind("201"), "partly_cloudy", "201はくもり時々晴れアイコン");
    var dayHit = JmaWeatherParser.FindForecastForDate(fc, new DateOnly(2026, 12, 16));
    Assert(dayHit is not null && dayHit.WeatherCode == "100" && dayHit.Pop == 10, "該当日抽出（短期）");
    var miss = JmaWeatherParser.FindForecastForDate(fc, new DateOnly(2026, 12, 30));
    Assert(miss is null, "範囲外日付はnull");

    // 週間予報のみに含まれる日の抽出
    var weeklyOnlyFc = new WeatherForecast(
        fc.ReportDatetime,
        fc.PublishingOffice,
        Array.Empty<DayForecast>(),
        new[] { new WeeklyForecastDay("2026-12-20", "201", 30, "A", 4, 13) });
    var weeklyHit = JmaWeatherParser.FindForecastForDate(weeklyOnlyFc, new DateOnly(2026, 12, 20));
    Assert(weeklyHit is not null && weeklyHit.Pop == 30 && weeklyHit.TempMin == 4 && weeklyHit.TempMax == 13, "該当日抽出（週間）");

    string warningJson = """
        [
          {
            "reportDatetime": "2026-12-16T10:00:00+09:00",
            "warning": {
              "class20Items": [
                { "areaCode": "3020100", "kinds": [{ "code": "14", "status": "発表" }, { "code": "15", "status": "発表" }] }
              ]
            }
          },
          {
            "reportDatetime": "2026-12-16T12:00:00+09:00",
            "warning": {
              "class20Items": [
                { "areaCode": "3020100", "kinds": [{ "code": "15", "status": "解除" }] }
              ]
            }
          }
        ]
        """;
    var warnings = JmaWeatherParser.ParseWarnings(warningJson, "3020100");
    AssertEqual(warnings.Count, 1, "解除マージ後の件数");
    AssertEqual(warnings[0].Name, "雷注意報", "有効な注意報");
});

// 8. iCal 繰り返し予定
RunTest("iCal: 繰り返し予定（WEEKLY BYDAY・EXDATE・DAILY COUNT）", () =>
{
    string ics = "BEGIN:VCALENDAR\r\n"
        + "BEGIN:VEVENT\r\n"
        + "SUMMARY:定例会\r\n"
        + "DTSTART:20261201T100000\r\n"
        + "DTEND:20261201T110000\r\n"
        + "RRULE:FREQ=WEEKLY;BYDAY=TU,TH\r\n"
        + "EXDATE:20261203T100000\r\n"
        + "END:VEVENT\r\n"
        + "BEGIN:VEVENT\r\n"
        + "SUMMARY:連続観察\r\n"
        + "DTSTART;VALUE=DATE:20261210\r\n"
        + "DTEND;VALUE=DATE:20261211\r\n"
        + "RRULE:FREQ=DAILY;COUNT=2\r\n"
        + "END:VEVENT\r\n"
        + "END:VCALENDAR\r\n";

    var events = IcalParser.Parse(ics, "個人");
    AssertEqual(events.Count, 2, "VEVENT件数");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 1), true).Count, 1, "火曜表示");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 3), true).Count, 0, "EXDATE除外");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 8), true).Count, 1, "翌週火曜");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 8), false).Count, 0, "繰り返しOFF時は除外");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 11), true).Count, 1, "DAILY 2日目");
    AssertEqual(IcalParser.GetEventsOnDay(events, new DateOnly(2026, 12, 12), true).Count, 0, "COUNT=2終了");

    var days = IcalParser.GetDaysWithEvents(events, 2026, 12, true);
    Assert(days.Contains(new DateOnly(2026, 12, 1)) && days.Contains(new DateOnly(2026, 12, 10)), "予定日の点集合");
});

RunTest("Googleカレンダー複数対応: URL/ID正規化・統合表示", () =>
{
    AssertEqual(
        IcalParser.NormalizeCalendarSourceToUrl("https://calendar.google.com/calendar/ical/example/basic.ics"),
        "https://calendar.google.com/calendar/ical/example/basic.ics",
        "HTTPS URL保持");
    AssertEqual(
        IcalParser.NormalizeCalendarSourceToUrl("abc123@group.calendar.google.com"),
        "https://calendar.google.com/calendar/ical/abc123%40group.calendar.google.com/public/basic.ics",
        "公開カレンダーID変換");
    Assert(IcalParser.NormalizeCalendarSourceToUrl("not a url") is null, "不正入力はnull");
    AssertEqual(IcalParser.SanitizeCacheKey("cal:1/test"), "cal_1_test", "キャッシュキーサニタイズ");

    string ics1 = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nSUMMARY:会議\r\nDTSTART:20261220T140000\r\nDTEND:20261220T150000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
    string ics2 = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nSUMMARY:観測会\r\nDTSTART:20261220T090000\r\nDTEND:20261220T100000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
    var merged = IcalParser.Parse(ics1, "仕事").Concat(IcalParser.Parse(ics2, "天文")).ToList();
    var occ = IcalParser.GetEventsOnDay(merged, new DateOnly(2026, 12, 20), true);
    AssertEqual(occ.Count, 2, "統合件数");
    AssertEqual(occ[0].Title, "観測会", "時刻順ソート1件目");
    AssertEqual(occ[0].CalendarLabel, "天文", "ラベル保持1件目");
    AssertEqual(occ[1].Title, "会議", "時刻順ソート2件目");
    AssertEqual(occ[1].CalendarLabel, "仕事", "ラベル保持2件目");
});

RunTest("PDFエクスポート: 最小PDF 1.4バイナリ生成", () =>
{
    byte[] bgra = new byte[4 * 2 * 4]; // 4x2 BGRA
    for (int i = 0; i < bgra.Length; i += 4)
    {
        bgra[i] = 255;     // B
        bgra[i + 1] = 128; // G
        bgra[i + 2] = 64;  // R
        bgra[i + 3] = 255; // A
    }
    byte[] pdf = MinimalPdfWriter.CreateFromBgra(bgra, 4, 2);
    string ascii = Encoding.ASCII.GetString(pdf);
    Assert(ascii.StartsWith("%PDF-1.4\n"), "PDFヘッダー");
    Assert(ascii.Contains("/Subtype /Image"), "Image XObject");
    Assert(ascii.Contains("xref\n"), "xrefテーブル");
    Assert(ascii.EndsWith("%%EOF\n"), "EOFマーカー");
});

// 9. TLE 軌道近似と人工衛星フィルタ
RunTest("TLE: パース・ISS除外・軌道位置計算", () =>
{
    const string sampleGroup = """
        ISS (ZARYA)
        1 25544U 98067A   26350.50000000  .00016717  00000-0  29812-3 0  9997
        2 25544  51.6416 247.4627 0006703 130.5360 325.0288 15.72125391563537
        TEST SAT
        1 43013U 17073A   26350.50000000  .00000100  00000-0  10000-4 0  9991
        2 43013  98.7000 100.0000 0001200  90.0000 270.0000 14.20000000123456
        """;

    var group = TlePropagator.ParseGroup(sampleGroup, excludeIss: true);
    AssertEqual(group.Count, 1, "ISSが除外されること");
    AssertEqual(group[0].NoradId, 43013, "残った衛星ID");

    var iss = TlePropagator.ParseTle(sampleGroup.Split("TEST SAT")[0]);
    Assert(iss is not null, "ISS TLEパース");
    var pos = TlePropagator.PropagateEci(iss!, iss!.EpochUnixSeconds);
    Assert(pos.R > 6600 && pos.R < 7100, $"ISS軌道半径が妥当であること: {pos.R}");

    // 昼間は人工衛星を表示しない
    double noonUtc = new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
    var daytimeSats = TlePropagator.GetVisibleSatellites(group, noonUtc, 35.68, 139.69);
    AssertEqual(daytimeSats.Count, 0, "昼間は人工衛星0件");
});

// 10. 航空機フィルタと adsbdb キャッシュ
RunTest("航空機フィルタ: 地上機除外・仰角フィルタ・キャッシュTTL", () =>
{
    AssertEqual(AircraftFilter.CleanCallsign("ANA123@@@@ "), "ANA123", "コールサイン整形");
    string adsbJson = """
        {
          "ac": [
            { "hex": "84ab12", "flight": "JAL100  ", "lat": 34.23, "lon": 135.18, "alt_baro": 30000, "track": 250 },
            { "hex": "84cd34", "flight": "GND1", "lat": 34.23, "lon": 135.17, "alt_baro": "ground" },
            { "hex": "84ef56", "flight": "LOW1", "lat": 34.90, "lon": 135.17, "alt_baro": 1000 }
          ]
        }
        """;
    var acs = AircraftFilter.ParseAdsbFiResponse(adsbJson, 34.23, 135.17);
    AssertEqual(acs.Count, 1, "高高度機のみ残ること");
    AssertEqual(acs[0].Callsign, "JAL100", "コールサイン");

    var cache = new Dictionary<string, AircraftCacheEntry>();
    string key = AircraftFilter.BuildCacheKey(acs[0])!;
    AircraftFilter.StoreCache(cache, key, new AircraftMeta("B738", "RJTT", "RJBB", null, "KIX", "HND"), "ok", 1000);
    var roundTrip = AircraftFilter.ParseCache(AircraftFilter.SerializeCache(cache));
    var (metaFresh, refreshFresh) = AircraftFilter.LookupCache(roundTrip, key, 1000 + 60);
    Assert(metaFresh is not null && !refreshFresh && metaFresh.Origin == "RJTT" && metaFresh.OriginIata == "HND" && metaFresh.DestinationIata == "KIX", "8列キャッシュ有効（出発/到着IATA含む）");
    var (metaRouteOld, refreshRouteOld) = AircraftFilter.LookupCache(roundTrip, key, 1000 + AircraftFilter.RouteTtlSeconds + 1);
    Assert(metaRouteOld is not null && metaRouteOld.TypeCode == "B738" && metaRouteOld.Origin is null && metaRouteOld.OriginIata is null && metaRouteOld.DestinationIata is null && refreshRouteOld, "路線のみ期限切れ");

    // 旧 6 列 TSV 行の後方互換読み込み（出発IATA欠損時は再取得対象）
    var legacyCache6 = AircraftFilter.ParseCache("84ab12|JAL100\t1000\tok\tB738\tRJTT\tRJBB\n");
    var (legacyMeta6, legacyRefresh6) = AircraftFilter.LookupCache(legacyCache6, "84ab12|JAL100", 1060);
    Assert(legacyMeta6 is not null && legacyRefresh6 && legacyMeta6.Origin == "RJTT" && legacyMeta6.OriginIata is null && legacyMeta6.DestinationIata is null, "旧6列TSV互換と再取得トリガ");

    // 旧 7 列 TSV 行の後方互換読み込み（出発IATA欠損時は再取得対象）
    var legacyCache7 = AircraftFilter.ParseCache("84ab12|JAL100\t1000\tok\tB738\tRJTT\tRJBB\tKIX\n");
    var (legacyMeta7, legacyRefresh7) = AircraftFilter.LookupCache(legacyCache7, "84ab12|JAL100", 1060);
    Assert(legacyMeta7 is not null && legacyRefresh7 && legacyMeta7.Origin == "RJTT" && legacyMeta7.OriginIata is null && legacyMeta7.DestinationIata == "KIX", "旧7列TSV互換と再取得トリガ");

    // adsbdb 出発・到着 IATA 抽出と2段表示ラベル / 経路不明時フォールバック
    var parsedMeta = AircraftFilter.ParseAdsbdbResponse("""
        {
          "response": {
            "aircraft": { "icao_type": "B738", "registration": "JA301J" },
            "flightroute": {
              "origin": { "icao_code": "RJBB", "iata_code": "kix" },
              "destination": { "icao_code": "RJTT", "iata_code": "hnd" }
            }
          }
        }
        """);
    Assert(parsedMeta is not null && parsedMeta.OriginIata == "KIX" && parsedMeta.DestinationIata == "HND", "origin/destination.iata_code大文字抽出");

    var acWithIata = new AircraftInfo { Hex = "84ab12", Callsign = "JAL100", Meta = parsedMeta };
    var (p1, r1) = AircraftFilter.FormatLabelLines(acWithIata);
    AssertEqual(p1, "JAL100", "2段ラベル1段目（コールサイン）");
    AssertEqual(r1, "KIX→HND", "2段ラベル2段目（出発→到着IATA）");
    AssertEqual(AircraftFilter.FormatLabel(acWithIata), "JAL100\nKIX→HND", "2段ラベル改行結合");

    var acMissingOrigin = new AircraftInfo { Hex = "84ab12", Callsign = "JAL100", Meta = new AircraftMeta("B738", null, "RJTT", null, "HND", null) };
    AssertEqual(AircraftFilter.FormatLabel(acMissingOrigin), "JAL100", "出発地不明時は2段目なし");

    var acMissingDest = new AircraftInfo { Hex = "84ab12", Callsign = "JAL100", Meta = new AircraftMeta("B738", "RJBB", null, null, null, "KIX") };
    AssertEqual(AircraftFilter.FormatLabel(acMissingDest), "JAL100", "到着地不明時は2段目なし");

    var acIcaoOnly = new AircraftInfo { Hex = "84ab12", Callsign = "JAL100", Meta = new AircraftMeta("B738", "RJBB", "RJTT") };
    AssertEqual(AircraftFilter.FormatLabel(acIcaoOnly), "JAL100", "ICAO4桁のみは2段目なし");

    var acFallbackCallsign = new AircraftInfo { Hex = "84ab12", Callsign = "JAL100" };
    AssertEqual(AircraftFilter.FormatLabel(acFallbackCallsign), "JAL100", "メタ欠損時はコールサインのみ");

    var acFallbackHex = new AircraftInfo { Hex = "84ab12" };
    AssertEqual(AircraftFilter.FormatLabel(acFallbackHex), "84ab12", "コールサイン欠損時はhex表示");

    var acFallbackUnknown = new AircraftInfo();
    AssertEqual(AircraftFilter.FormatLabel(acFallbackUnknown), "?", "識別名欠損時は?");
});

RunTest("星図ラベル衝突回避: 近接ラベル非重複・アイコン回避・境界クランプ", () =>
{
    var bounds = new LabelRect(4f, 4f, 300f, 200f);
    var occupied = new List<LabelRect>
    {
        new(100f - 11f, 100f - 11f, 22f, 22f), // 1機目アイコン
        new(105f - 11f, 105f - 11f, 22f, 22f), // 2機目アイコン
    };

    var first = StarLabelPlacer.PlaceNearPoint(100f, 100f, 70f, 30f, 13f, occupied, bounds, padding: 3f);
    Assert(!first.Intersects(occupied[0], 1f), "1機目ラベルが自アイコンと重ならないこと");
    occupied.Add(first);

    var second = StarLabelPlacer.PlaceNearPoint(105f, 105f, 70f, 30f, 13f, occupied, bounds, padding: 3f);
    Assert(!second.Intersects(first, 1f), "2機目ラベルが1機目ラベルと重ならないこと");
    Assert(!second.Intersects(occupied[1], 1f), "2機目ラベルが自アイコンと重ならないこと");

    var clamped = StarLabelPlacer.PlaceNearPoint(295f, 195f, 80f, 32f, 13f, Array.Empty<LabelRect>(), bounds, padding: 2f);
    Assert(clamped.X >= bounds.X && clamped.Right <= bounds.Right, "X方向が境界内にクランプされること");
    Assert(clamped.Y >= bounds.Y && clamped.Bottom <= bounds.Bottom, "Y方向が境界内にクランプされること");
});

RunTest("バックアップ往復・検証: 設定と履歴のJSONエクスポート/インポート・不正形式拒否", () =>
{
    var original = new AppSettings
    {
        ProfileId = "custom_obs",
        Theme = "dark",
        FontFamily = "Meiryo UI",
        RedMode = true,
        StarAircraft = true,
        SwitchBotEnabled = true,
        SwitchBotHomeDeviceId = "MTR1",
        SwitchBotDevices = new List<SwitchBotDeviceEntry>
        {
            new() { Id = "MTR1", Label = "観測室" },
        },
        GoogleCalendarEnabled = true,
        GoogleCalendars = new List<CalendarEntry>
        {
            new() { Key = "cal_1", Label = "天文予定" },
        },
        CustomLocations = new List<CustomLocationEntry>
        {
            new()
            {
                Id = "custom_obs",
                Label = "観測地サンプル",
                Latitude = 35.1234,
                Longitude = 135.5678,
                WeatherPresetId = "osaka",
            },
        },
        WeatherRefreshIntervalMinutes = 30,
        AircraftRefreshIntervalMinutes = 5,
    };
    original.Normalize();

    const string tempCsv = "1800000000,MTR1,21.5,48\n1800000900,MTR1,21.0,50\n";
    const string batCsv = "1800000000,85,0,0\n1800000300,84,0,0\n";
    var exportedAt = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    string backupJson = AppDataBackup.Serialize(original, tempCsv, batCsv, exportedAt);
    Assert(backupJson.Contains("\"includesSecrets\": false"), "認証情報を含まないフラグ");
    Assert(!backupJson.Contains("switchBotToken", StringComparison.OrdinalIgnoreCase), "トークン項目が含まれない");
    Assert(!backupJson.Contains("switchBotSecret", StringComparison.OrdinalIgnoreCase), "シークレット項目が含まれない");
    Assert(!backupJson.Contains("icalUrl", StringComparison.OrdinalIgnoreCase), "非公開URL項目が含まれない");

    Assert(AppDataBackup.TryDeserialize(backupJson, out var restored, out var err) && restored is not null && err is null,
        $"正常バックアップの復元に成功すること: {err}");
    AssertEqual(restored!.Settings.ProfileId, "custom_obs", "復元後の地点ID");
    AssertEqual(restored.Settings.FontFamily, "Meiryo UI", "復元後のフォント");
    AssertEqual(restored.Settings.RedMode, true, "復元後の赤色モード");
    AssertEqual(restored.Settings.CustomLocations.Count, 1, "復元後のカスタム地点数");
    AssertEqual(restored.Settings.SwitchBotDevices.Count, 1, "復元後のSwitchBotデバイス数");
    AssertEqual(restored.Settings.GoogleCalendars.Count, 1, "復元後のカレンダー数");
    AssertEqual(restored.Settings.WeatherRefreshIntervalMinutes, 30, "復元後の天気更新頻度");
    AssertEqual(restored.Settings.AircraftRefreshIntervalMinutes, 5, "復元後の飛行機更新頻度");
    AssertEqual(restored.TemperatureHistoryCsv, tempCsv, "復元後の気温履歴CSV");
    AssertEqual(restored.BatteryHistoryCsv, batCsv, "復元後の電池履歴CSV");
    AssertEqual(restored.TemperatureSampleCount, 2, "気温履歴サンプル数");
    AssertEqual(restored.BatterySampleCount, 2, "電池履歴サンプル数");

    // CopyFrom のディープコピー分離確認
    var target = new AppSettings();
    target.CopyFrom(restored.Settings);
    restored.Settings.CustomLocations[0].Label = "変更後";
    AssertEqual(target.CustomLocations[0].Label, "観測地サンプル", "CopyFromがカスタム地点をディープコピー");

    // 不正形式はすべてエラーを返して拒否すること
    var invalidCases = new (string Name, string? Json)[]
    {
        ("空文字", ""),
        ("破損JSON", "{broken"),
        ("ルートが配列", "[]"),
        ("format不一致", """{"format":"other","schemaVersion":1,"settings":{},"histories":{}}"""),
        ("未対応schemaVersion", """{"format":"astroframe-windows-backup","schemaVersion":99,"settings":{},"histories":{}}"""),
        ("settings欠損", """{"format":"astroframe-windows-backup","schemaVersion":1,"histories":{}}"""),
        ("settings型不正", """{"format":"astroframe-windows-backup","schemaVersion":1,"settings":{"photoIntervalSeconds":"abc"},"histories":{}}"""),
        ("histories欠損", """{"format":"astroframe-windows-backup","schemaVersion":1,"settings":{}}"""),
        ("気温CSV不正", """{"format":"astroframe-windows-backup","schemaVersion":1,"settings":{},"histories":{"temperatureCsv":"bad,row","batteryCsv":""}}"""),
        ("電池CSV不正", """{"format":"astroframe-windows-backup","schemaVersion":1,"settings":{},"histories":{"temperatureCsv":"","batteryCsv":"1800000000,150,0,0"}}"""),
    };
    foreach (var (name, json) in invalidCases)
    {
        Assert(!AppDataBackup.TryDeserialize(json, out var badData, out var badErr)
            && badData is null
            && !string.IsNullOrWhiteSpace(badErr),
            $"不正バックアップ拒否: {name}");
    }
});

// 11. SwitchBot 署名・電池履歴
RunTest("SwitchBot署名と応答解釈", () =>
{
    string sig = SwitchBotSigner.ComputeSignature("token", "secret", "1700000000000", "nonce123");
    Assert(sig.Length > 20, "HMAC-SHA256 Base64署名生成");
    var (t, h, err) = SwitchBotSigner.ParseStatusResponse("""{ "body": { "temperature": 18.4, "humidity": 52 } }""");
    Assert(err is null && t == 18.4 && h == 52, "温湿度応答解釈");

    var (devs, devErr) = SwitchBotSigner.ParseDevicesResponse("""
        {
          "statusCode": 100,
          "body": {
            "deviceList": [
              { "deviceId": "BOT1", "deviceName": "照明ボット", "deviceType": "Bot" },
              { "deviceId": "MTR1", "deviceName": "リビング温湿度計", "deviceType": "MeterPlus" },
              { "deviceId": "HUB2", "deviceName": "寝室ハブ", "deviceType": "Hub 2" }
            ]
          }
        }
        """);
    Assert(devErr is null && devs.Count == 3, "デバイス一覧パース件数");
    Assert(devs[0].IsTemperatureCapable && devs[1].IsTemperatureCapable && !devs[2].IsTemperatureCapable, "温湿度候補が先頭");
    AssertEqual(devs[2].DeviceId, "BOT1", "非温湿度デバイスは後ろ");

    var (_, apiErr) = SwitchBotSigner.ParseDevicesResponse("""{ "statusCode": 190, "message": "wrong token" }""");
    Assert(apiErr is not null && apiErr.Contains("190"), "statusCode!=100でエラー返却");
    var (_, emptyErr) = SwitchBotSigner.ParseDevicesResponse("");
    Assert(emptyErr is not null, "空応答でエラー返却");
    var (_, badJsonErr) = SwitchBotSigner.ParseDevicesResponse("{broken");
    Assert(badJsonErr is not null, "不正JSONでエラー返却");

    AssertEqual(
        SwitchBotSigner.FormatHomeSummary(new SwitchBotReading("MTR1", "リビング", 22.5, 48, DateTimeOffset.Now)),
        "リビング 気温 22.5℃ 湿度 48%",
        "ホーム表示は表示名を前に付け気温・湿度を表示");
    AssertEqual(
        SwitchBotSigner.FormatHomeSummary(new SwitchBotReading("MTR1", "リビング", 22.5, null, DateTimeOffset.Now)),
        "リビング 気温 22.5℃",
        "湿度欠損時は表示名と気温のみ");
    AssertEqual(
        SwitchBotSigner.FormatHomeSummary(new SwitchBotReading("MTR1", "リビング", null, null, null, "err")),
        "取得不可",
        "取得失敗時は取得不可");
});

RunTest("電池履歴: 放電速度と7日保持", () =>
{
    long now = 1_800_000_000;
    var samples = new[]
    {
        new BatterySample(now - 8 * 86400, 99, false, false),
        new BatterySample(now - 2 * 3600, 80, false, false),
        new BatterySample(now - 3600, 75, false, false),
        new BatterySample(now, 70, false, false),
    };
    string csv = BatteryHistoryStore.FormatCsv(samples, now);
    var parsed = BatteryHistoryStore.ParseCsv(csv);
    AssertEqual(parsed.Count, 3, "8日前の記録が除外されること");
    double? rate = BatteryHistoryStore.CalculateDrainRatePercentPerHour(parsed);
    Assert(rate.HasValue, "放電速度が計算されること");
    AssertNear(rate!.Value, 5.0, 0.01, "放電速度5%/時");
});

// 12. プレイリスト
RunTest("写真プレイリスト: 空フォルダ安全・連続重複回避", () =>
{
    var empty = new PhotoPlaylist();
    Assert(empty.Next() is null, "空リストでもnullを返し落ちないこと");

    var pl = new PhotoPlaylist(new[] { "a.jpg", "b.jpg", "c.jpg" }, max => 0);
    string? prev = null;
    for (int i = 0; i < 10; i++)
    {
        string? cur = pl.Next();
        Assert(cur is not null && cur != prev, $"連続重複しないこと: {cur}");
        prev = cur;
    }
});

// 13. 気象庁予報区カタログ（オフライン同梱データ）
RunTest("気象庁予報区カタログ: 件数・出典・整合性・既存9プリセット一致", () =>
{
    var cat = JmaAreaCatalog.Default;
    AssertEqual(cat.Centers.Count, 11, "centers件数");
    AssertEqual(cat.Offices.Count, 58, "offices件数");
    AssertEqual(cat.Class10Areas.Count, 142, "class10s件数");
    AssertEqual(cat.Municipalities.Count, 1805, "class20s件数");

    AssertEqual(JmaAreaCatalog.SourceName, "気象庁", "出典名");
    Assert(JmaAreaCatalog.SourceLicense.Contains("公共データ利用規約（第1.0版）", StringComparison.Ordinal), "利用規約明記");
    AssertEqual(JmaAreaCatalog.FetchedDate, "2026-12-20", "取得日");

    foreach (var area in cat.Class10Areas)
    {
        Assert(cat.FindOffice(area.OfficeCode) is not null, $"親office存在: {area.Code} -> {area.OfficeCode}");
        Assert(!string.IsNullOrWhiteSpace(area.AreaLabel), $"AreaLabel非空: {area.Code}");
        Assert(!string.IsNullOrWhiteSpace(area.WeeklyLabel), $"WeeklyLabel非空: {area.Code}");
        Assert(!string.IsNullOrWhiteSpace(area.DefaultMunicipalityCode), $"代表市区町村コード非空: {area.Code}");
        Assert(area.MunicipalityCodes.Count > 0, $"紐づく市区町村1件以上: {area.Code}");
    }

    foreach (var preset in LocationProfile.Defaults)
    {
        var office = cat.FindOffice(preset.JmaOffice);
        var c10 = cat.FindClass10(preset.JmaSubarea);
        var mun = cat.FindMunicipality(preset.MunicipalityCode);
        Assert(office is not null, $"プリセットoffice一致: {preset.Id} ({preset.JmaOffice})");
        Assert(c10 is not null && c10.OfficeCode == preset.JmaOffice, $"プリセットclass10一致: {preset.Id} ({preset.JmaSubarea})");
        Assert(mun is not null && mun.OfficeCode == preset.JmaOffice, $"プリセット市区町村一致: {preset.Id} ({preset.MunicipalityCode})");
        AssertEqual(c10!.DefaultMunicipalityCode, preset.MunicipalityCode, $"プリセット代表市区町村一致: {preset.Id}");
    }

    // 配信オフィスコード読み替え（十勝・奄美）
    AssertEqual(JmaWeatherParser.GetForecastOfficeCode("014030"), "014100", "十勝は014100へ読み替え");
    AssertEqual(JmaWeatherParser.GetForecastOfficeCode("460040"), "460100", "奄美は460100へ読み替え");
    AssertEqual(JmaWeatherParser.GetForecastOfficeCode("300000"), "300000", "和歌山はそのまま");
    Assert(JmaWeatherParser.GetForecastUrl("014030").EndsWith("/014100.json", StringComparison.Ordinal), "十勝予報URL");
    Assert(JmaWeatherParser.GetForecastUrl("460040").EndsWith("/460100.json", StringComparison.Ordinal), "奄美予報URL");
});

RunTest("気象庁予報区カタログ: 検索と優先順位・市区町村検索", () =>
{
    var cat = JmaAreaCatalog.Default;
    AssertEqual(cat.SearchClass10(null).Count, 142, "null検索は全142件");
    AssertEqual(cat.SearchClass10("   ").Count, 142, "空白検索は全142件");
    AssertEqual(cat.SearchClass10("和歌山").Count, 2, "和歌山は2件");
    AssertEqual(cat.SearchClass10("北海道").Count, 16, "北海道は16件");
    AssertEqual(cat.SearchClass10("近畿").Count, 11, "近畿は11件");

    var kyotoHits = cat.SearchClass10("京都");
    Assert(kyotoHits.Count >= 2, "京都検索が2件以上");
    AssertEqual(kyotoHits[0].OfficeCode, "260000", "京都検索1位が京都府");
    AssertEqual(kyotoHits[1].OfficeCode, "260000", "京都検索2位が京都府");

    var andHits = cat.SearchClass10("和歌山　南部");
    AssertEqual(andHits.Count, 1, "全角スペースAND検索");
    AssertEqual(andHits[0].Code, "300020", "和歌山県南部");

    var nahaHits = cat.SearchClass10("那覇");
    Assert(nahaHits.Any(a => a.Code == "471010"), "市区町村名（那覇）で沖縄本島中南部がヒット");

    var karuizawaHits = cat.SearchClass10("軽井沢");
    Assert(karuizawaHits.Any(a => a.Code == "200020"), "市区町村名（軽井沢）で長野県中部がヒット");

    var wkMuns = cat.GetMunicipalitiesForClass10("300010");
    Assert(wkMuns.Count > 0 && wkMuns[0].Code == "3020100", "和歌山県北部の先頭が和歌山市");

    var tanabeHits = cat.SearchMunicipalities("たなべ", "300020");
    Assert(tanabeHits.Any(m => m.Code == "3020601"), "かな検索で田辺市田辺がヒット");
});

RunTest("予報区選択からLocationProfile生成・気温エリア選択・設定永続化", () =>
{
    var kyoto = LocationProfile.FromClass10("obs_kyoto", "京都観測地", 35.01, 135.76, "260010");
    AssertEqual(kyoto.JmaOffice, "260000", "京都office");
    AssertEqual(kyoto.JmaSubarea, "260010", "京都subarea");
    AssertEqual(kyoto.AreaLabel, "京都府南部", "京都AreaLabel");
    AssertEqual(kyoto.WeeklyLabel, "京都府", "京都WeeklyLabel");
    AssertEqual(kyoto.MunicipalityCode, "2610000", "京都代表市区町村コード");
    AssertEqual(kyoto.Municipality, "京都市", "京都代表市区町村名");
    AssertEqual(kyoto.JmaTempArea, string.Empty, "未登録プリセットの気温地点は空（先頭代表）");

    var wkSouth = LocationProfile.FromClass10("obs_shionomisaki", "紀南観測地", 33.45, 135.76, "300020", "3020601", "潮岬");
    AssertEqual(wkSouth.JmaOffice, "300000", "紀南office");
    AssertEqual(wkSouth.JmaSubarea, "300020", "紀南subarea");
    AssertEqual(wkSouth.MunicipalityCode, "3020601", "紀南市区町村コード");
    AssertEqual(wkSouth.JmaTempArea, "潮岬", "紀南気温地点");

    // プリセットへの予報区上書きと Resolve
    var s = new AppSettings { ProfileId = "wakayama" };
    s.WeatherAreaOverrides["wakayama"] = new WeatherAreaOverride
    {
        JmaClass10Code = "300020",
        MunicipalityCode = "3020601",
        JmaTempArea = "潮岬",
    };
    s.CustomLocations.Add(new CustomLocationEntry
    {
        Id = "custom_tokachi",
        Label = "十勝観測地",
        Latitude = 42.92,
        Longitude = 143.20,
        JmaClass10Code = "014030",
    });
    s.Normalize();

    var overriddenWakayama = LocationProfile.Resolve(s);
    AssertEqual(overriddenWakayama.JmaSubarea, "300020", "プリセット上書きsubarea");
    AssertEqual(overriddenWakayama.AreaLabel, "和歌山県南部", "プリセット上書きAreaLabel");
    AssertEqual(overriddenWakayama.MunicipalityCode, "3020601", "プリセット上書き市区町村");
    AssertEqual(overriddenWakayama.JmaTempArea, "潮岬", "プリセット上書き気温地点");

    s.ProfileId = "custom_tokachi";
    var resolvedTokachi = LocationProfile.Resolve(s);
    AssertEqual(resolvedTokachi.JmaOffice, "014030", "十勝office");
    AssertEqual(resolvedTokachi.AreaLabel, "十勝地方", "十勝AreaLabel");

    // JSON 往復・CopyFrom・Backup 往復
    var rt = AppSettings.FromJson(s.ToJson());
    Assert(rt.WeatherAreaOverrides.ContainsKey("wakayama"), "JSON往復 プリセット上書き保持");
    AssertEqual(rt.WeatherAreaOverrides["wakayama"].JmaClass10Code, "300020", "JSON往復 上書きclass10");
    AssertEqual(rt.CustomLocations[0].JmaClass10Code, "014030", "JSON往復 カスタムclass10");

    var copy = new AppSettings();
    copy.CopyFrom(rt);
    rt.WeatherAreaOverrides["wakayama"].JmaTempArea = "変更後";
    AssertEqual(copy.WeatherAreaOverrides["wakayama"].JmaTempArea, "潮岬", "CopyFromが予報区上書きをディープコピー");

    string backupJson = AppDataBackup.Serialize(copy, "", "");
    Assert(AppDataBackup.TryDeserialize(backupJson, out var restoredBackup, out _) && restoredBackup is not null, "バックアップ往復成功");
    AssertEqual(restoredBackup!.Settings.WeatherAreaOverrides["wakayama"].JmaTempArea, "潮岬", "バックアップ往復 予報区上書き");

    // 複数気温エリアを持つ予報 JSON からの抽出と代表地点・明示地点の選択
    const string multiTempForecastJson = """
        [
          {
            "publishingOffice": "和歌山地方気象台",
            "reportDatetime": "2026-12-20T17:00:00+09:00",
            "timeSeries": [
              {
                "timeDefines": ["2026-12-20T17:00:00+09:00", "2026-12-21T00:00:00+09:00"],
                "areas": [
                  { "area": { "name": "北部", "code": "300010" }, "weatherCodes": ["100", "101"], "weathers": ["晴れ", "晴れ時々くもり"], "winds": ["北西", "北"] },
                  { "area": { "name": "南部", "code": "300020" }, "weatherCodes": ["101", "200"], "weathers": ["晴れ時々くもり", "くもり"], "winds": ["西", "北西"] }
                ]
              },
              {
                "timeDefines": ["2026-12-21T00:00:00+09:00"],
                "areas": [
                  { "area": { "name": "北部", "code": "300010" }, "pops": ["10"] },
                  { "area": { "name": "南部", "code": "300020" }, "pops": ["30"] }
                ]
              },
              {
                "timeDefines": ["2026-12-21T00:00:00+09:00", "2026-12-21T09:00:00+09:00"],
                "areas": [
                  { "area": { "name": "和歌山", "code": "65042" }, "temps": ["4", "11"] },
                  { "area": { "name": "潮岬", "code": "65356" }, "temps": ["9", "15"] }
                ]
              }
            ]
          }
        ]
        """;
    var tempAreas = JmaWeatherParser.ExtractTempAreas(multiTempForecastJson);
    AssertEqual(tempAreas.Count, 2, "気温エリア抽出件数");
    AssertEqual(tempAreas[0], "和歌山", "先頭気温エリア");
    AssertEqual(tempAreas[1], "潮岬", "2件目気温エリア");

    var fcDefaultTemp = JmaWeatherParser.ParseForecast(multiTempForecastJson, "300020", "");
    Assert(fcDefaultTemp is not null, "空気温エリア名で解析成功");
    AssertEqual(fcDefaultTemp!.SelectedTempArea, "和歌山", "未指定時は先頭（代表地点）を選択");
    AssertEqual(fcDefaultTemp.Days[1].TempMin, 4, "代表地点の最低気温");

    var fcExplicitTemp = JmaWeatherParser.ParseForecast(multiTempForecastJson, "300020", "潮岬");
    Assert(fcExplicitTemp is not null, "明示気温エリア名で解析成功");
    AssertEqual(fcExplicitTemp!.SelectedTempArea, "潮岬", "明示指定時は潮岬を選択");
    AssertEqual(fcExplicitTemp.Days[1].TempMin, 9, "潮岬の最低気温");
    AssertEqual(fcExplicitTemp.Days[1].TempMax, 15, "潮岬の最高気温");
});

RunTest("旧設定互換（第5版以前）と不正予報区コードの正規化", () =>
{
    const string legacyV5Json = """
        {
          "profileId": "custom_old",
          "customLocations": [
            {
              "id": "custom_old",
              "label": "旧カスタム（自動）",
              "latitude": 35.60,
              "longitude": 139.70
            },
            {
              "id": "custom_old_osaka",
              "label": "旧カスタム（明示大阪）",
              "latitude": 35.00,
              "longitude": 135.75,
              "weatherPresetId": "osaka"
            }
          ],
          "theme": "auto"
        }
        """;
    var loaded = AppSettings.FromJson(legacyV5Json);
    AssertEqual(loaded.WeatherAreaOverrides.Count, 0, "旧設定の予報区上書きは空");
    AssertEqual(LocationProfile.Resolve(loaded).JmaOffice, "130000", "旧自動カスタムは東京流用を維持");

    loaded.ProfileId = "custom_old_osaka";
    AssertEqual(LocationProfile.Resolve(loaded).JmaOffice, "270000", "旧明示プリセットカスタムは大阪流用を維持");

    // 不正 class10 や別 office の市区町村コードは安全に除去される
    const string invalidCodesJson = """
        {
          "profileId": "wakayama",
          "weatherAreaOverrides": {
            "wakayama": {
              "jmaClass10Code": "999999",
              "municipalityCode": "1310100",
              "jmaTempArea": "   "
            },
            "unknown_preset": {
              "jmaClass10Code": "260010"
            }
          },
          "customLocations": [
            {
              "id": "custom_bad",
              "label": "不正コード検証",
              "latitude": 34.23,
              "longitude": 135.17,
              "jmaClass10Code": "BAD",
              "municipalityCode": "1310100"
            }
          ]
        }
        """;
    var sanitized = AppSettings.FromJson(invalidCodesJson);
    AssertEqual(sanitized.WeatherAreaOverrides.Count, 0, "不正・全null上書きは除去される");
    Assert(sanitized.CustomLocations[0].JmaClass10Code is null, "不正class10コードはnull");
    Assert(sanitized.CustomLocations[0].MunicipalityCode is null, "別office市区町村コードはnull");
});

RunTest("地点マッピング手動上書きフラグ: 保存・復元・旧JSON互換・座標変更時保持・自動戻し・プリセット複製", () =>
{
    // 1. フラグの JSON 往復・CopyFrom・バックアップ往復
    var s = new AppSettings { ProfileId = "custom_flags" };
    s.CustomLocations.Add(new CustomLocationEntry
    {
        Id = "custom_flags",
        Label = "手動保持テスト",
        Latitude = 34.23,
        Longitude = 135.17,
        JmaClass10Code = "300020",
        MunicipalityCode = "3020601",
        JmaTempArea = "潮岬",
        IsManualForecastArea = true,
        IsManualWarningMunicipality = true,
        IsManualTempArea = true,
    });
    s.WeatherAreaOverrides["wakayama"] = new WeatherAreaOverride
    {
        JmaClass10Code = "300020",
        MunicipalityCode = "3020601",
        JmaTempArea = "潮岬",
        IsManualForecastArea = true,
        IsManualWarningMunicipality = true,
        IsManualTempArea = true,
    };
    s.Normalize();

    string json = s.ToJson();
    Assert(json.Contains("\"isManualForecastArea\": true"), "JSON出力に isManualForecastArea");
    Assert(json.Contains("\"isManualWarningMunicipality\": true"), "JSON出力に isManualWarningMunicipality");
    Assert(json.Contains("\"isManualTempArea\": true"), "JSON出力に isManualTempArea");

    var rt = AppSettings.FromJson(json);
    AssertEqual(rt.CustomLocations[0].IsManualForecastArea, true, "JSON往復 custom Forecastフラグ");
    AssertEqual(rt.CustomLocations[0].IsManualWarningMunicipality, true, "JSON往復 custom Warningフラグ");
    AssertEqual(rt.CustomLocations[0].IsManualTempArea, true, "JSON往復 custom Tempフラグ");
    AssertEqual(rt.WeatherAreaOverrides["wakayama"].IsManualForecastArea, true, "JSON往復 preset Forecastフラグ");
    AssertEqual(rt.WeatherAreaOverrides["wakayama"].IsManualWarningMunicipality, true, "JSON往復 preset Warningフラグ");
    AssertEqual(rt.WeatherAreaOverrides["wakayama"].IsManualTempArea, true, "JSON往復 preset Tempフラグ");

    var copied = new AppSettings();
    copied.CopyFrom(rt);
    rt.CustomLocations[0].IsManualTempArea = false;
    AssertEqual(copied.CustomLocations[0].IsManualTempArea, true, "CopyFrom が手動フラグを独立コピー");

    string backupJson = AppDataBackup.Serialize(copied, "", "");
    Assert(AppDataBackup.TryDeserialize(backupJson, out var restored, out _) && restored is not null, "バックアップ往復成功");
    AssertEqual(restored!.Settings.CustomLocations[0].IsManualForecastArea, true, "バックアップ往復 Forecastフラグ");
    AssertEqual(restored.Settings.CustomLocations[0].IsManualWarningMunicipality, true, "バックアップ往復 Warningフラグ");
    AssertEqual(restored.Settings.CustomLocations[0].IsManualTempArea, true, "バックアップ往復 Tempフラグ");

    // 2. 旧 JSON（フラグ無し）の互換読み込み: フラグは既定 false、既存値は保持
    const string legacyNoFlagsJson = """
        {
          "profileId": "custom_legacy_area",
          "customLocations": [
            {
              "id": "custom_legacy_area",
              "label": "旧地点",
              "latitude": 34.23,
              "longitude": 135.17,
              "jmaClass10Code": "300020",
              "municipalityCode": "3020601",
              "jmaTempArea": "潮岬"
            }
          ]
        }
        """;
    var legacyLoaded = AppSettings.FromJson(legacyNoFlagsJson);
    var legacyEntry = legacyLoaded.CustomLocations[0];
    AssertEqual(legacyEntry.IsManualForecastArea, false, "旧JSON Forecastフラグ既定false");
    AssertEqual(legacyEntry.IsManualWarningMunicipality, false, "旧JSON Warningフラグ既定false");
    AssertEqual(legacyEntry.IsManualTempArea, false, "旧JSON Tempフラグ既定false");
    var legacyResolved = LocationProfile.Resolve(legacyLoaded);
    AssertEqual(legacyResolved.JmaSubarea, "300020", "旧JSON 既存予報区を保持");
    AssertEqual(legacyResolved.MunicipalityCode, "3020601", "旧JSON 既存市区町村を保持");
    AssertEqual(legacyResolved.JmaTempArea, "潮岬", "旧JSON 既存気温地点を保持");

    // 3. 座標変更時の再マッピングと手動フラグ保持
    // 3a. 自動（フラグ全false）: 和歌山 -> 東京へ移動で自動再マッピング
    var autoEntry = new CustomLocationEntry
    {
        Id = "auto_move",
        Label = "自動移動",
        Latitude = 34.23,
        Longitude = 135.17,
    };
    var movedAuto = LocationProfile.UpdateCustomLocationCoordinates(autoEntry, 35.68, 139.69);
    AssertEqual(movedAuto.JmaSubarea, "130010", "自動: 東京予報区へ再マッピング");
    AssertEqual(movedAuto.MunicipalityCode, "1310100", "自動: 千代田区へ再マッピング");
    AssertEqual(movedAuto.JmaTempArea, "東京", "自動: 東京気温地点へ再マッピング");

    // 3b. 全手動（フラグ全true）: 東京座標へ移動しても3項目すべて保持
    var manualAll = new CustomLocationEntry
    {
        Id = "manual_all",
        Label = "全手動",
        Latitude = 34.23,
        Longitude = 135.17,
        JmaClass10Code = "300020",
        MunicipalityCode = "3020601",
        JmaTempArea = "潮岬",
        IsManualForecastArea = true,
        IsManualWarningMunicipality = true,
        IsManualTempArea = true,
    };
    var movedAll = LocationProfile.UpdateCustomLocationCoordinates(manualAll, 35.68, 139.69, "全手動（移動後）");
    AssertEqual(manualAll.Label, "全手動（移動後）", "名称更新");
    AssertNear(movedAll.Latitude, 35.68, 1e-6, "緯度更新");
    AssertEqual(movedAll.JmaSubarea, "300020", "全手動: 予報区保持");
    AssertEqual(movedAll.MunicipalityCode, "3020601", "全手動: 警報市区町村保持");
    AssertEqual(movedAll.JmaTempArea, "潮岬", "全手動: 気温地点保持");
    Assert(manualAll.IsManualForecastArea && manualAll.IsManualWarningMunicipality && manualAll.IsManualTempArea, "全手動: フラグ保持");

    // 3c. 部分手動（予報区・気温のみ手動、警報は自動）
    var manualPartial = new CustomLocationEntry
    {
        Id = "manual_partial",
        Label = "部分手動",
        Latitude = 34.23,
        Longitude = 135.17,
        JmaClass10Code = "300020",
        JmaTempArea = "潮岬",
        IsManualForecastArea = true,
        IsManualWarningMunicipality = false,
        IsManualTempArea = true,
    };
    var movedPartial = LocationProfile.UpdateCustomLocationCoordinates(manualPartial, 35.68, 139.69);
    AssertEqual(movedPartial.JmaSubarea, "300020", "部分手動: 予報区保持");
    AssertEqual(movedPartial.JmaTempArea, "潮岬", "部分手動: 気温地点保持");
    AssertEqual(manualPartial.IsManualWarningMunicipality, false, "部分手動: 警報は自動のまま");
    AssertEqual(manualPartial.MunicipalityCode, null, "部分手動: 警報コードは自動（null）");

    // 3d. 気温のみ手動（予報区・警報は自動）
    var tempOnly = new CustomLocationEntry
    {
        Id = "temp_only",
        Label = "気温のみ手動",
        Latitude = 34.23,
        Longitude = 135.17,
        JmaTempArea = "潮岬",
        IsManualTempArea = true,
    };
    var movedTempOnly = LocationProfile.UpdateCustomLocationCoordinates(tempOnly, 35.68, 139.69);
    AssertEqual(movedTempOnly.JmaSubarea, "130010", "気温のみ手動: 予報区は東京へ再マッピング");
    AssertEqual(movedTempOnly.MunicipalityCode, "1310100", "気温のみ手動: 警報は千代田区へ再マッピング");
    AssertEqual(movedTempOnly.JmaTempArea, "潮岬", "気温のみ手動: 気温地点は保持");
    AssertEqual(tempOnly.IsManualTempArea, true, "気温のみ手動: 気温フラグ保持");

    // 4. 自動に戻す導線
    var resetProfile = LocationProfile.ResetAutoWeatherMapping(manualAll);
    AssertEqual(manualAll.IsManualForecastArea, false, "自動戻し Forecastフラグfalse");
    AssertEqual(manualAll.IsManualWarningMunicipality, false, "自動戻し Warningフラグfalse");
    AssertEqual(manualAll.IsManualTempArea, false, "自動戻し Tempフラグfalse");
    AssertEqual(resetProfile.JmaSubarea, "130010", "自動戻し後 座標基準の東京へ再計算");

    // 5. 手動適用ヘルパー
    Assert(LocationProfile.ApplyManualForecastArea(autoEntry, "260010"), "手動予報区適用 成功");
    AssertEqual(autoEntry.IsManualForecastArea, true, "手動予報区フラグtrue");
    AssertEqual(autoEntry.JmaClass10Code, "260010", "手動予報区コード設定");
    Assert(LocationProfile.ApplyManualWarningMunicipality(autoEntry, "2610000"), "手動市区町村適用 成功");
    AssertEqual(autoEntry.IsManualWarningMunicipality, true, "手動市区町村フラグtrue");
    Assert(!LocationProfile.ApplyManualWarningMunicipality(autoEntry, "1310100"), "別office市区町村適用は拒否");
    LocationProfile.ApplyManualTempArea(autoEntry, "京都");
    AssertEqual(autoEntry.IsManualTempArea, true, "手動気温フラグtrue");
    LocationProfile.ApplyManualTempArea(autoEntry, null);
    AssertEqual(autoEntry.IsManualTempArea, false, "空指定で手動気温フラグ解除");

    // 6. 既定プリセット複製と GetMappingFlags
    var dupSettings = new AppSettings { ProfileId = "wakayama" };
    var cleanFlags = LocationProfile.GetMappingFlags(dupSettings);
    Assert(cleanFlags.IsPreset && !cleanFlags.HasAnyManualOverride, "既定プリセットの初期フラグ");

    var dup1 = LocationProfile.DuplicatePresetAsCustom(dupSettings, "wakayama");
    var dup2 = LocationProfile.DuplicatePresetAsCustom(dupSettings, "wakayama");
    Assert(!LocationProfile.IsPresetId(dup1.Id) && dup1.Id != dup2.Id, "複製IDがユニークで非プリセット");
    Assert(dup1.Label != dup2.Label, "連続複製時に別ラベルが付与される");
    AssertEqual(dup1.IsManualForecastArea, false, "上書き無しプリセット複製時は自動");

    dupSettings.WeatherAreaOverrides["wakayama"] = new WeatherAreaOverride
    {
        JmaClass10Code = "300020",
        MunicipalityCode = "3020601",
        JmaTempArea = "潮岬",
    };
    var ovFlags = LocationProfile.GetMappingFlags(dupSettings);
    Assert(ovFlags.IsPreset && ovFlags.HasLegacyPresetOverride && ovFlags.HasAnyManualOverride, "旧上書きプリセットのフラグ検出");

    var dupFromOverride = LocationProfile.DuplicatePresetAsCustom(dupSettings, "wakayama");
    AssertEqual(dupFromOverride.JmaClass10Code, "300020", "旧上書きの予報区を複製");
    AssertEqual(dupFromOverride.IsManualForecastArea, true, "旧上書きの予報区を手動として引き継ぎ");
    AssertEqual(dupFromOverride.IsManualWarningMunicipality, true, "旧上書きの市区町村を手動として引き継ぎ");
    AssertEqual(dupFromOverride.IsManualTempArea, true, "旧上書きの気温地点を手動として引き継ぎ");

    dupSettings.ProfileId = dupFromOverride.Id;
    var customFlags = LocationProfile.GetMappingFlags(dupSettings);
    Assert(!customFlags.IsPreset && customFlags.IsManualForecastArea && customFlags.IsManualWarningMunicipality && customFlags.IsManualTempArea,
        "カスタム地点のフラグ検出");

    // 7. Normalize で不正・空コードに対応するフラグをクリア
    var dirty = new AppSettings
    {
        ProfileId = "dirty_flags",
        CustomLocations = new List<CustomLocationEntry>
        {
            new()
            {
                Id = "dirty_flags",
                Label = "不正フラグ検証",
                Latitude = 34.23,
                Longitude = 135.17,
                JmaClass10Code = "BAD",
                MunicipalityCode = "1310100",
                JmaTempArea = "   ",
                IsManualForecastArea = true,
                IsManualWarningMunicipality = true,
                IsManualTempArea = true,
            },
        },
    };
    dirty.Normalize();
    AssertEqual(dirty.CustomLocations[0].IsManualForecastArea, false, "不正class10でForecastフラグクリア");
    AssertEqual(dirty.CustomLocations[0].IsManualWarningMunicipality, false, "別office市区町村でWarningフラグクリア");
    AssertEqual(dirty.CustomLocations[0].IsManualTempArea, false, "空白気温地点でTempフラグクリア");
});

RunTest("気象庁警報: 警戒レベル判定・配色・最高レベル算出・グループ化", () =>
{
    // 特別警報 (32〜37): 名称あり・名称空のコードフォールバック
    foreach (var code in new[] { "32", "33", "34", "35", "36", "37" })
    {
        var w = new WeatherWarning(code, JmaWeatherParser.GetWarningName(code));
        AssertEqual(w.Level, WarningAlertLevel.Level5, $"特別警報 {code} プロパティ");
        AssertEqual(JmaWeatherParser.GetWarningLevel(code, ""), WarningAlertLevel.Level5, $"特別警報 {code} コードのみ");
    }

    // 危険警報（名称接尾辞: 「警報」へ誤マッチしないこと）
    var danger1 = new WeatherWarning("42", "大雨危険警報");
    var danger2 = new WeatherWarning("99", "洪水危険警報");
    AssertEqual(danger1.Level, WarningAlertLevel.Level4, "大雨危険警報");
    AssertEqual(danger2.Level, WarningAlertLevel.Level4, "洪水危険警報");

    // 警報 (02〜08): 名称あり・名称空
    foreach (var code in new[] { "02", "03", "04", "05", "06", "07", "08" })
    {
        var w = new WeatherWarning(code, JmaWeatherParser.GetWarningName(code));
        AssertEqual(w.Level, WarningAlertLevel.Level3, $"警報 {code} プロパティ");
        AssertEqual(JmaWeatherParser.GetWarningLevel(code, ""), WarningAlertLevel.Level3, $"警報 {code} コードのみ");
    }

    // 注意報 (10, 12〜26): 名称あり・名称空
    var advisoryCodes = new[] { "10", "12", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23", "24", "25", "26" };
    foreach (var code in advisoryCodes)
    {
        var w = new WeatherWarning(code, JmaWeatherParser.GetWarningName(code));
        AssertEqual(w.Level, WarningAlertLevel.Level2, $"注意報 {code} プロパティ");
        AssertEqual(JmaWeatherParser.GetWarningLevel(code, ""), WarningAlertLevel.Level2, $"注意報 {code} コードのみ");
    }

    // 未知コード・欠番・空文字・null
    var unknown99 = new WeatherWarning("99", JmaWeatherParser.GetWarningName("99"));
    AssertEqual(unknown99.Level, WarningAlertLevel.Unknown, "未知コード99");
    AssertEqual(JmaWeatherParser.GetWarningLevel("11", ""), WarningAlertLevel.Unknown, "欠番コード11");
    AssertEqual(JmaWeatherParser.GetWarningLevel("", ""), WarningAlertLevel.Unknown, "空コード・空名称");
    AssertEqual(JmaWeatherParser.GetWarningLevel((WeatherWarning?)null), WarningAlertLevel.Unknown, "null WeatherWarning");

    // 最高レベル算出
    var wAdvisory = new WeatherWarning("14", "雷注意報");
    var wAdvisory2 = new WeatherWarning("15", "強風注意報");
    var wWarning = new WeatherWarning("03", "大雨警報");
    var wDanger = new WeatherWarning("42", "大雨危険警報");
    var wEmergency = new WeatherWarning("33", "大雨特別警報");

    Assert(JmaWeatherParser.GetHighestWarningLevel(null) is null, "null一覧の最高レベル");
    Assert(JmaWeatherParser.GetHighestWarningLevel(Array.Empty<WeatherWarning>()) is null, "空一覧の最高レベル");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wAdvisory }), WarningAlertLevel.Level2, "注意報のみ");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wAdvisory, wWarning }), WarningAlertLevel.Level3, "注意報+警報");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wWarning, wDanger }), WarningAlertLevel.Level4, "警報+危険警報");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wAdvisory, wDanger, wEmergency, wWarning }), WarningAlertLevel.Level5, "全レベル混在");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { unknown99 }), WarningAlertLevel.Unknown, "未知のみ");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wAdvisory, unknown99 }), WarningAlertLevel.Unknown, "注意報+未知は格下げしない");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wWarning, unknown99 }), WarningAlertLevel.Level3, "警報+未知は警報");
    AssertEqual(JmaWeatherParser.GetHighestWarningLevel(new[] { wEmergency, unknown99 }), WarningAlertLevel.Level5, "特別警報+未知は特別警報");

    // グループ化
    AssertEqual(JmaWeatherParser.GroupWarningsByLevel(Array.Empty<WeatherWarning>()).Count, 0, "空グループ化");

    var singleGroup = JmaWeatherParser.GroupWarningsByLevel(new[] { wAdvisory, wAdvisory2 });
    AssertEqual(singleGroup.Count, 1, "単一レベルグループ数");
    AssertEqual(singleGroup[0].Level, WarningAlertLevel.Level2, "単一レベル区分");
    AssertEqual(singleGroup[0].Warnings.Count, 2, "単一レベル件数");
    AssertEqual(singleGroup[0].Warnings[0].Code, "14", "単一レベル順序1");
    AssertEqual(singleGroup[0].Warnings[1].Code, "15", "単一レベル順序2");

    var mixed4 = JmaWeatherParser.GroupWarningsByLevel(new[] { wAdvisory, wWarning, wDanger, wEmergency });
    AssertEqual(mixed4.Count, 4, "4レベル混在グループ数");
    AssertEqual(mixed4[0].Level, WarningAlertLevel.Level5, "4レベル1位");
    AssertEqual(mixed4[1].Level, WarningAlertLevel.Level4, "4レベル2位");
    AssertEqual(mixed4[2].Level, WarningAlertLevel.Level3, "4レベル3位");
    AssertEqual(mixed4[3].Level, WarningAlertLevel.Level2, "4レベル4位");

    var advUnknown = JmaWeatherParser.GroupWarningsByLevel(new[] { wAdvisory, unknown99 });
    AssertEqual(advUnknown.Count, 2, "注意報+未知グループ数");
    AssertEqual(advUnknown[0].Level, WarningAlertLevel.Unknown, "注意報+未知でUnknown先頭");
    AssertEqual(advUnknown[1].Level, WarningAlertLevel.Level2, "注意報+未知でLevel2次位");

    var warnUnknownAdv = JmaWeatherParser.GroupWarningsByLevel(new[] { wAdvisory, unknown99, wWarning });
    AssertEqual(warnUnknownAdv.Count, 3, "警報+未知+注意報グループ数");
    AssertEqual(warnUnknownAdv[0].Level, WarningAlertLevel.Level3, "警報+未知+注意報 1位");
    AssertEqual(warnUnknownAdv[1].Level, WarningAlertLevel.Unknown, "警報+未知+注意報 2位");
    AssertEqual(warnUnknownAdv[2].Level, WarningAlertLevel.Level2, "警報+未知+注意報 3位");

    // 配色定義とコントラスト文字色・ラベル
    var s5 = WarningLevelColors.GetStyle(WarningAlertLevel.Level5);
    AssertEqual(s5.Background.Hex, "#000000", "Level5背景");
    AssertEqual(s5.Foreground.Hex, "#FFFFFF", "Level5文字");
    AssertEqual(s5.Label, "警戒レベル5相当", "Level5ラベル");

    var s4 = WarningLevelColors.GetStyle(WarningAlertLevel.Level4);
    AssertEqual(s4.Background.Hex, "#AA00AA", "Level4背景");
    AssertEqual(s4.Foreground.Hex, "#FFFFFF", "Level4文字");
    AssertEqual(s4.Label, "警戒レベル4相当", "Level4ラベル");

    var s3 = WarningLevelColors.GetStyle(WarningAlertLevel.Level3);
    AssertEqual(s3.Background.Hex, "#FF2800", "Level3背景");
    AssertEqual(s3.Foreground.Hex, "#FFFFFF", "Level3文字");
    AssertEqual(s3.Label, "警戒レベル3相当", "Level3ラベル");

    var s2 = WarningLevelColors.GetStyle(WarningAlertLevel.Level2);
    AssertEqual(s2.Background.Hex, "#FAF500", "Level2背景");
    AssertEqual(s2.Foreground.Hex, "#000000", "Level2文字");
    AssertEqual(s2.Label, "警戒レベル2相当", "Level2ラベル");

    var sU = WarningLevelColors.GetStyle(WarningAlertLevel.Unknown);
    AssertEqual(sU.Background.Hex, "#FF2800", "Unknown背景");
    AssertEqual(sU.Foreground.Hex, "#FFFFFF", "Unknown文字");
    AssertEqual(sU.Label, "警戒レベル不明", "Unknownラベル");
});

Console.WriteLine();
Console.WriteLine($"結果: 成功 {passed} 件 / 失敗 {failed} 件");
return failed == 0 ? 0 : 1;

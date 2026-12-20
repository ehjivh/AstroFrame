using System.Text;
using AstroFrame.Core.Aircraft;
using AstroFrame.Core.Astronomy;
using AstroFrame.Core.Calendar;
using AstroFrame.Core.Diagnostics;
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

    foreach (var t in new[] { "dark", "light", "auto", "system" })
    {
        var ts = new AppSettings { Theme = t };
        ts.Normalize();
        AssertEqual(ts.Theme, t, $"テーマ許容値 {t}");
    }
    var invalidTheme = new AppSettings { Theme = "sepia" };
    invalidTheme.Normalize();
    AssertEqual(invalidTheme.Theme, "auto", "不正テーマはautoへフォールバック");

    // 最寄りプリセット自動選択と明示指定
    var settings = new AppSettings
    {
        ProfileId = "custom_auto",
        Theme = "system",
        RedMode = true,
        StarAircraft = false,
        StarSatellites = true,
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
    AssertEqual(roundTripped.RedMode, true, "JSON往復 赤色表示モードON");
    AssertEqual(roundTripped.StarAircraft, false, "JSON往復 飛行機既定OFF");
    AssertEqual(roundTripped.StarSatellites, true, "JSON往復 人工衛星既定ON");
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
          "html_url": "https://github.com/ehjivh/Windows-Kindle-Astroframe/releases/tag/v0.2.0",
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
    AssertEqual(fc.Weekly.Count, 1, "週間予報件数");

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
    AircraftFilter.StoreCache(cache, key, new AircraftMeta("B738", "RJTT", "RJBB"), "ok", 1000);
    var roundTrip = AircraftFilter.ParseCache(AircraftFilter.SerializeCache(cache));
    var (metaFresh, refreshFresh) = AircraftFilter.LookupCache(roundTrip, key, 1000 + 60);
    Assert(metaFresh is not null && !refreshFresh && metaFresh.Origin == "RJTT", "キャッシュ有効");
    var (metaRouteOld, refreshRouteOld) = AircraftFilter.LookupCache(roundTrip, key, 1000 + AircraftFilter.RouteTtlSeconds + 1);
    Assert(metaRouteOld is not null && metaRouteOld.TypeCode == "B738" && metaRouteOld.Origin is null && refreshRouteOld, "路線のみ期限切れ");
});

// 11. SwitchBot 署名・電池履歴
RunTest("SwitchBot署名と応答解釈", () =>
{
    string sig = SwitchBotSigner.ComputeSignature("token", "secret", "1700000000000", "nonce123");
    Assert(sig.Length > 20, "HMAC-SHA256 Base64署名生成");
    var (t, h, err) = SwitchBotSigner.ParseStatusResponse("""{ "body": { "temperature": 18.4, "humidity": 52 } }""");
    Assert(err is null && t == 18.4 && h == 52, "温湿度応答解釈");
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

Console.WriteLine();
Console.WriteLine($"結果: 成功 {passed} 件 / 失敗 {failed} 件");
return failed == 0 ? 0 : 1;

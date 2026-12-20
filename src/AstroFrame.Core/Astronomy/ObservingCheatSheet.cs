namespace AstroFrame.Core.Astronomy;

public sealed record CheatSheetItem(string Name, string Kind, string DistanceLightYears, string Note);

public sealed record CheatSheetSeason(string Key, string Label, IReadOnlyList<CheatSheetItem> Items);

/// <summary>
/// 季節別の主な観望天体チートシート。Kindle 版 astroframe_logic.lua から移植。
/// 距離（光年）は公開カタログに基づく概算値（2026-12-16 確認）。
/// デネブ・ベテルギウス・ガーネットスターや銀河の距離には大きな不確かさがある。
/// </summary>
public static class ObservingCheatSheet
{
    public static IReadOnlyList<CheatSheetSeason> Seasons { get; } = new[]
    {
        new CheatSheetSeason("spring", "春", new[]
        {
            new CheatSheetItem("レグルス", "恒星", "約79", "しし座α・4重星系"),
            new CheatSheetItem("アルギエバ", "二重星", "約130", "しし座γ・金と橙"),
            new CheatSheetItem("デネボラ", "恒星", "約36", "しし座β"),
            new CheatSheetItem("スピカ", "連星", "約250", "おとめ座α"),
            new CheatSheetItem("イザール", "二重星", "約210", "うしかい座ε・プルケリマ"),
            new CheatSheetItem("アークトゥルス", "恒星", "約37", "うしかい座α・橙色巨星"),
            new CheatSheetItem("イオタ", "二重星", "約330", "かに座ι・金と青"),
            new CheatSheetItem("ミザール・アルコル", "多重星", "約83／81", "おおぐま座ζ・視力検査の星"),
            new CheatSheetItem("北極星", "多重星", "約430", "こぐま座α・変光星"),
            new CheatSheetItem("M44 プレセペ", "散開星団", "約580", "かに座・約1,000個、年齢約6億年"),
            new CheatSheetItem("M67", "散開星団", "約2,700", "かに座・約500個、年齢約40億年"),
            new CheatSheetItem("M3", "球状星団", "約3.4万", "りょうけん座・約50万個"),
            new CheatSheetItem("M51 子持ち銀河", "渦巻銀河", "約2,300万", "りょうけん座・伴銀河と相互作用"),
            new CheatSheetItem("M81・M82", "銀河", "約1,200万", "おおぐま座・渦巻と不規則"),
            new CheatSheetItem("M104 ソンブレロ", "渦巻銀河", "約2,900万", "おとめ座・暗黒帯"),
        }),
        new CheatSheetSeason("summer", "夏", new[]
        {
            new CheatSheetItem("M7 トレミー星団", "散開星団", "約980", "さそり座・約80個"),
            new CheatSheetItem("M13", "球状星団", "約2.2万", "ヘルクレス座・数十万個"),
            new CheatSheetItem("M57 リング星雲", "惑星状星雲", "約2,300", "こと座・直径約1.3光年"),
            new CheatSheetItem("ベガ", "恒星", "約25", "こと座α・夏の大三角"),
            new CheatSheetItem("デネブ", "恒星", "約2,600", "はくちょう座α・白色超巨星、距離は不確か"),
            new CheatSheetItem("アルビレオ", "二重星", "約420", "はくちょう座β・金と青"),
            new CheatSheetItem("アルタイル", "恒星", "約17", "わし座α・高速自転"),
            new CheatSheetItem("アンタレス", "連星", "約550", "さそり座α・赤色超巨星"),
        }),
        new CheatSheetSeason("autumn", "秋", new[]
        {
            new CheatSheetItem("フォーマルハウト", "恒星", "約25", "みなみのうお座α"),
            new CheatSheetItem("M2", "球状星団", "約3.8万", "みずがめ座"),
            new CheatSheetItem("M15", "球状星団", "約3.4万", "ペガスス座"),
            new CheatSheetItem("M34", "散開星団", "約1,500", "ペルセウス座・約100個"),
            new CheatSheetItem("二重星団", "散開星団×2", "約7,500", "ペルセウス座・hとχ"),
            new CheatSheetItem("ガーネットスター", "恒星", "約3,000〜5,300", "ケフェウス座μ・赤色超巨星、距離は不確か"),
            new CheatSheetItem("NGC 288", "球状星団", "約2.9万", "ちょうこくしつ座"),
            new CheatSheetItem("アルマク", "多重星", "約350", "アンドロメダ座γ・金と青"),
            new CheatSheetItem("M33 さんかく座銀河", "渦巻銀河", "約273万", "局所銀河群"),
        }),
        new CheatSheetSeason("winter", "冬", new[]
        {
            new CheatSheetItem("リゲル", "多重星", "約860", "オリオン座β・青色超巨星"),
            new CheatSheetItem("ベテルギウス", "恒星", "約550", "オリオン座α・赤色超巨星、距離は不確か"),
            new CheatSheetItem("アルデバラン", "恒星", "約65", "おうし座α・橙色巨星"),
            new CheatSheetItem("カペラ", "連星", "約43", "ぎょしゃ座α"),
            new CheatSheetItem("ポルックス", "恒星", "約34", "ふたご座β・惑星あり"),
            new CheatSheetItem("カストル", "6重星系", "約51", "ふたご座α"),
            new CheatSheetItem("プロキオン", "連星", "約11", "こいぬ座α"),
            new CheatSheetItem("シリウス", "連星", "約8.6", "おおいぬ座α・白色矮星を伴う"),
            new CheatSheetItem("M35", "散開星団", "約2,800", "ふたご座・約200個"),
            new CheatSheetItem("M36", "散開星団", "約4,100", "ぎょしゃ座・約60個"),
            new CheatSheetItem("M37", "散開星団", "約4,500", "ぎょしゃ座・明るい星約150個"),
            new CheatSheetItem("M38", "散開星団", "約4,200", "ぎょしゃ座・約100個"),
            new CheatSheetItem("M45 すばる", "散開星団", "約440", "おうし座・約1,000個"),
            new CheatSheetItem("NGC 7789", "散開星団", "約7,600", "カシオペヤ座・約1,000個"),
            new CheatSheetItem("M42 オリオン大星雲", "散光星雲", "約1,340", "星形成領域"),
            new CheatSheetItem("M79", "球状星団", "約4.1万", "うさぎ座"),
        }),
    };

    public static string SeasonKeyForMonth(int month) => month switch
    {
        >= 3 and <= 5 => "spring",
        >= 6 and <= 8 => "summer",
        >= 9 and <= 11 => "autumn",
        _ => "winter",
    };

    public static CheatSheetSeason GetSeasonForMonth(int month)
    {
        string key = SeasonKeyForMonth(month);
        return Seasons.First(s => s.Key == key);
    }
}

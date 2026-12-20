# 出典・ライセンス表示（NOTICE）

## 同梱データ

### 星図データ（`src/AstroFrame.Core/Data/stardata.json`）

- 日本式星座線（藤井結び）の線分定義と恒星座標の一部は
  Astro_Commons（https://github.com/ehjivh/Astro_Commons）の
  `hip/hip_constellation_line_ja.csv` および
  `hip/hip_constellation_line_star.csv` に由来する。
  ライセンスは CC BY 4.0 である。
- 座標が不足した恒星の補完には HYG Database v4.1
  （https://github.com/astronexus/HYG-Database）を使用した。
  ライセンスは CC BY-SA 4.0 であり、HYG 由来データを含む
  `stardata.json` の再配布時は CC BY-SA 4.0 の条件
  （表示・継承）に従うこと。
- 赤緯の符号が欠落していた10星は Kindle 版作成時の HYG 照合により補正済みである。

### 流星群データ

- 主な流星群11群の出現期間・極大日・ZHR・日本付近の予想出現数は
  国立天文台「主な流星群」
  （https://www.nao.ac.jp/astro/basic/major-meteor-shower.html 、
  IMO データに基づく表）による。

### 季節別観望天体チートシート

- Kindle 版 `astroframe` の `main.lua` / `astroframe_logic.lua` から移植した。
  距離（光年）は公開カタログに基づく概算値（2026-12-16 確認）であり、
  デネブ・ベテルギウス・ガーネットスターおよび銀河の距離には大きな不確かさがある。

### 天気・警報データ

- 気象庁防災情報 JSON（https://www.jma.go.jp/bosai/）をアプリが直接取得して表示する。
  画面には出典として気象庁と発表時刻・取得時刻を明示する。
  データの利用は気象庁の利用規約に従う。

### 人工衛星・飛行機データ

- ISS と明るい人工衛星の軌道要素（TLE）は CelesTrak
  （https://celestrak.org/）から直接取得し、12時間キャッシュしてアプリ内で位置を計算する。
  軌道伝播は Kepler＋J2 永年項による近似であり、SGP4 ではない。
- 星図の飛行機レイヤーを ON にしたときのみ、航空機の位置を
  adsb.fi Open Data（https://opendata.adsb.fi/ 、個人・非商用利用、出典表示が必要）から、
  機種・路線の補完を adsbdb.com（https://www.adsbdb.com/）から取得する。
  取得は星図表示中またはホーム星図表示中に限って120秒間隔とし、
  画面には取得時刻（`AC HH:MM`）を表示する。adsbdb の応答はローカルキャッシュのみに保持し、再配布しない。

### 天文計算

- `src/AstroFrame.Core/Astronomy/AstronomyCalculator.cs` は Kindle 版
  `astroframe_astronomy.lua`（元は Astro_Observing_MCP の `src/Astronomy.php`）を
  C# へ移植したものである。計算式は Meeus『Astronomical Algorithms』の低精度式と
  JPL 近似ケプラー要素に基づく。精度は観望支援用であり、太陽は約0.01°、月は約0.3°、
  惑星は数分角〜0.1°、出入り・薄明は数分程度である。

## 本アプリのコード

MIT License（Copyright (c) 2026 Tatsuki Yonezawa）である。
ライセンス文はリポジトリ直下の `LICENSE` にある。
ただし上記の同梱データ（星図データ等）には各データのライセンスが適用され、
MIT License の対象はコードおよびドキュメントである。

# 出典・ライセンス表示（NOTICE）

## 同梱データ

### 星図データ（`src/AstroFrame.Core/Data/stardata.json`）

- 星座線等：Astro Commons（https://github.com/ehjivh/Astro_Commons）の
  `hip/hip_constellation_line_ja.csv` および
  `hip/hip_constellation_line_star.csv` に由来する（日本式星座線・藤井結び）。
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

### 気象庁予報区カタログ（`src/AstroFrame.Core/Data/jma-area.json`）

- 出典：気象庁防災情報 `https://www.jma.go.jp/bosai/common/const/area.json`
- 利用規約：公共データ利用規約（第1.0版）
- 取得日：2026-12-20（centers 11 / offices 58 / class10s 142 / class15s 375 / class20s 1805）
- 実行時にエリア定義 API を呼び出さず、オフラインでも予報区・市区町村を選択できるようアプリへ埋め込みデータとして同梱する。

### 天気・警報データ

- 気象庁（公共データ利用規約（第1.0版））に基づき、気象庁防災情報 JSON
  （https://www.jma.go.jp/bosai/）をアプリが直接取得して表示する。
  取得頻度は設定で変更可能（既定 15 分、下限 5 分）。
  天気画面では発表時刻・取得時刻を表示する。

### 人工衛星・飛行機データ

- ISS と明るい人工衛星の軌道要素（TLE）は CelesTrak
  （https://celestrak.org/）から直接取得し、ローカルキャッシュしてアプリ内で位置を計算する
  （取得頻度は設定で変更可能、既定 120 分、下限 120 分。CelesTrak 利用ポリシーが GP データ更新間隔2時間ごとの取得を求めるため）。
  軌道伝播は Kepler＋J2 永年項による近似であり、SGP4 ではない。
- 星図の飛行機レイヤーを ON にしたときのみ、航空機の位置を
  adsb.fi Open Data（https://adsb.fi/ 、個人・非商用利用、出典表示とホームページへのリンクが必要）から、
  機種・路線の補完を adsbdb.com（https://www.adsbdb.com/）から取得する。
  取得は星図表示中またはホーム星図表示中に限り設定された取得頻度（既定 15 分、下限 2 分）とし、
  画面には取得時刻（`AC HH:MM`）を表示する。adsbdb の路線データは David Taylor 氏と Jim Mason 氏の著作であり、本アプリは照会結果を表示するのみで、複製・出版・他データベースへの組み込みは行わない。応答は短時間のメモリキャッシュのみに保持し、保存・再配布しない。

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

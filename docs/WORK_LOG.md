# 作業記録（WORK_LOG）

## 実装範囲

Kindle 版 `astroframe`（v0.35.1）をベースに、.NET 11 / WinUI 3 / Win2D 構成で `/home/hatch/workspace/astroframe-windows-port/repo/` 配下に一式を新規作成し、`ehjivh/Windows-Kindle-Astroframe` へ push した。

- **基盤ファイル**: `.gitignore`, `.gitattributes`（LF 固定）, `LICENSE`（MIT）, `AstroFrame.sln`
- **コアライブラリ（`src/AstroFrame.Core/`, `net11.0`, 外部 NuGet なし）**:
  - 天文計算（太陽・月・惑星7天体・太陽中心8惑星・出没・南中・薄明・二十四節気・旧暦概算・閏月）
  - 星図データ `Data/stardata.json`（`astroframe_stardata.lua` から 1:1 変換: 恒星 794、線分 768、星座名 88、明るい星 100）
  - 観望スコア採点、主な流星群 11 群、季節別観望天体チートシート
  - TLE 軌道近似（Kepler＋J2 永年項、SGP4 ではない）と ISS 可視通過／人工衛星抽出
  - 地点プロファイル 10 地点＋手動座標オーバーライド、設定モデル
  - 画面遷移・時間帯自動切替・深夜減光オーバーレイ・祝日計算・プレイリスト・リリース JSON 解釈・新規警報検出
  - 気象庁防災 JSON（予報・週間・令和 8 年形式警報マージ）パーサー
  - Google カレンダー iCal（RRULE / EXDATE）パーサー
  - 航空機フィルタ（adsb.fi / adsbdb.com）と永続キャッシュ
  - SwitchBot API v1.1 署名・応答解釈・気温履歴 CSV、電池履歴 CSV・放電速度計算
- **自己テスト（`tests/AstroFrame.Core.Tests/`, `net11.0`, 外部 NuGet なし）**:
  - 天文既知値、星図整合性、観望スコア、流星群、地点・設定往復、自動切替境界、日本の祝日、バージョン比較、気象庁 JSON、iCal 繰り返し、TLE、航空機フィルタ、SwitchBot 署名、電池履歴、プレイリストを検証するコンソールランナー
- **WinUI 3 アプリ（`src/AstroFrame.App/`, `net11.0-windows10.0.19041.0`, 単一プロジェクト MSIX）**:
  - 参照パッケージ: `Microsoft.WindowsAppSDK` `1.8.*`、`Microsoft.Graphics.Win2D` `1.4.*`、`Microsoft.Windows.SDK.BuildTools` `10.0.*`
  - サービス群（LocalState、PasswordVault、電源状態／スリープ抑止、スタートアップタスク、外部通信キャッシュ、写真スキャン、端末情報、状態管理コントローラー）
  - Win2D 描画（月相、アナログ時計、天気アイコン、今の空／黄道図／太陽系、電池履歴・気温履歴グラフ）
  - 7 画面（ホーム／カレンダー／時計／天文／天気／星図／設定）＋フルスクリーン＋減光オーバーレイ＋焼き付き防止微小シフト
- **パッケージング・CI・ドキュメント**:
  - `packaging/ensure-assets.ps1`、`packaging/build-msix.ps1`
  - `.github/workflows/windows-astroframe-build.yml`（`windows-latest`、`setup-dotnet` `11.0.x`、テスト実行、プレースホルダ画像生成、自己署名 MSIX、成果物アップロード、タグ `v*` Release 添付）
  - `README.md`, `NOTICE.md`, `docs/SPEC-WINDOWS.md`, `docs/INSTALL.md`, `docs/WORK_LOG.md`

## Linux 上で検証したこと

- 全テキストファイルが UTF-8 かつ LF 改行（CR なし）であり、バイナリファイルを含まないこと
- 個人情報・正確な自宅座標・認証情報（トークン／シークレット／非公開 URL）が含まれていないこと
- 全 `.xaml` / `.xml` / `.csproj` / `.appxmanifest` / `.manifest` / `.pubxml` の XML 整形式
- 各 XAML の `x:Class` およびイベントハンドラ名が対応する `.xaml.cs` に定義されていること
- `stardata.json` の JSON 妥当性、件数、全インデックス・星座略符の範囲チェック（元データ側の略符表記揺れ `Cvn` → `CVn`、`Tra` → `TrA` の 4 線分を正規化して解消済み）
- `AstroFrame.sln` のプロジェクト参照パスと TFM（`net11.0` / `net11.0-windows10.0.19041.0`）およびワークフローの `11.0.x` 指定
- 全 `.cs` ファイルの波括弧バランス確認

## GitHub Actions で検証したこと（2026-12-20）

ワークフローは `.github/workflows/windows-astroframe-build.yml` として配置された（GitHub App の workflows 権限の都合で手動配置）。

- 実行 #1: `IcalParser.cs` の変数名再宣言（CS0136）で自己テスト前のビルドが失敗。改名して修正した（commit `e9306c5`）。
- 実行 #2: Core 自己テスト 18 件合格。MSIX 生成時に一時証明書ファイル参照が無く失敗した。自己署名証明書をビルド前に生成する形へ修正した（commit `3cf4512`）。
- 実行 #3: マニフェスト内の実行ファイル名プレースホルダ `$targetnametoken$.exe` が拡張要素で置換されず MakeAppx 検証で失敗。実名 `AstroFrame.App.exe` とし、署名は未署名パッケージ生成後の signtool 方式へ戻した（commit `4f357e8`）。
- 実行 #4: 成功。Core 自己テスト 18 件合格／0 件失敗、WinUI Release ビルド、MSIX 生成と signtool 署名（`AstroFrame.App_0.1.0.0_x64.msix`）まで通った。成果物 artifact「AstroFrame-Windows-x64」（88.9 MB、自己完結型のため大きい、有効期限 2027-01-18）に署名済み MSIX、公開鍵証明書 `AstroFrameWindows.cer`、INSTALL.md が含まれる。

## 第2版改良（2026-12-20）

以下の改良を `repo/` 配下に反映した（`.github/workflows/` は未変更、push なし）。

- **全体**: アプリ名を「AstroFrame for Windows」へ統一（`Package.appxmanifest`・`MainWindow`・ドキュメント）。タイトルバー色をダーク＝黒、ライト＝白（赤色表示モード時は赤系統）に追従。下部タブから数字を削除し、選択中タブはラベル上部に線を表示して太字化（キーボード `1`〜`7` は維持）。
- **ホーム**: 電源表示（AC 給電・電池残量）と空フォルダ注意書きを削除し、写真が無い場合は静かに星図へフォールバック。
- **カレンダー・天文**: Kindle 版の罫線・余白・見出し配置へ統一。カレンダーは日クリック／タップで詳細画面へ遷移し、月の図（月齢・輝面比描画）とクリックした該当日の天気のみを表示（`JmaWeatherParser.FindForecastForDate`）。
- **天気**: 今日・明日の左右配置を維持し枠線・塗りを削除。週間予報を Kindle 版スクリーンショット準拠の区切り線＋7列縦並び（日付・曜日・天気アイコン・天気文・降水確率・最低/最高気温）へ再構成。`JmaWeatherParser.GetIconKind` で `201`/`210`/`211` を `partly_cloudy` に対応。
- **星図・設定**: 星図・設定のページ切替／タブの番号表示を削除。地点プリセットから旧2地点を外して「和歌山県」（和歌山市付近の概略座標・和歌山県北部予報区）を配置し、9プリセット＋カスタム地点追加（名称・緯度・経度・予報区選択または最寄り自動流用・選択状態の永続化）を実装。
- **設定項目の整理**: 電源モード・超省電力・深夜減光・画面の明るさ調整を削除し通常動作へ一本化。テーマを「ダーク／ライト／自動／デバイスに合わせる」の4択（既定「自動」）に変更。暗順応用の赤色表示モード（既定 OFF）を追加。認証情報保存表記を「このPCに保存」へ変更（実装は PasswordVault のまま）。旧 `settings.json` 読み込み時の互換・移行処理と自己テストを追加。
- **ドキュメント**: `README.md`、`docs/SPEC-WINDOWS.md`、`docs/INSTALL.md`、`docs/STORE-SUBMISSION.md`（開発者登録・発行者表示名・無料・アプリ名予約をチェック済み、Identity 値未受領）を現状へ更新。

## 第3版改良（2026-12-20）

以下の改良を `repo/` 配下に反映した（`.github/workflows/` は未変更、push なし、外部 NuGet 追加なし、TFM `net11.0` / `net11.0-windows10.0.19041.0` 維持）。

- **地点切替クラッシュ修正**:
  - 原因1: `SettingsView.Refresh()` が地点選択やデータ更新のたびに `ProfileCombo.Items.Clear()` を実行しており、WinUI `ComboBox` の選択イベント／レイアウト処理と衝突して例外を誘発していた。
  - 原因2: 地点切替時に別市町村・別予報区の `Weather` / `_knownWarningCodes` がリセットされず、さらに `RefreshAllAsync` が `_isBusy` 中の切替要求を破棄し、旧地点の取得完了結果で上書きしていた。
  - 修正: `PopulateProfilesIfChanged()` で構成変更時のみ項目再構築する形へ変更。`AppStateController.SwitchProfile()` を新設して天気・警報ベースラインをリセットし、`RefreshAllAsync()` に世代トークン（`_refreshGeneration`）と保留再実行キュー（`_pendingRefresh`）を追加。`JmaWeatherParser.FindArea` に先頭要素フォールバックを追加し、各 `CanvasControl` の `Draw` に `ActualWidth/ActualHeight` ガードを追加。
- **全体**: 「更新」「全画面（解除）」「閉じる」をアイコンボタン化（ツールチップ／`AutomationProperties.Name` 日本語、タブ上線は維持）。主要 `TextBlock` に `IsTextSelectionEnabled="True"` を設定。天文・天気・カレンダー・カレンダー詳細・星図に PNG / PDF エクスポートボタンを追加（`ExportService` + 外部 NuGet 不要の最小 PDF 1.4 生成器 `MinimalPdfWriter` + `FileSavePicker`、設定で表示/非表示と形式を切替）。
- **ホーム**: 左ペイン星図の枠線・塗りを削除。右ペインを中央揃え＋罫線・余白の Kindle 版ホーム意匠へ統一。細分化された星図設定と選択フォントを反映。
- **カレンダー・天文**: カレンダー詳細の注記を「おすすめ観望時間に天気は考慮しておりません。」へ変更し、複数カレンダー統合予定を表示。天文の ISS 注意書きを「時刻は数分程度ずれることがあります。」のみに簡素化。
- **天気**: 「今日＋今日の時系列（降水確率・気温）」「明日」「週間予報」の順へ再構成。`JmaWeatherParser.BuildTodayTimeline` を追加。
- **設定**: 電池履歴タブ・パネル・ボタンを削除し、ヘルプを一番右へ移動して見出し・箇条書きで構造化。地点追加フォームと端末情報の枠線・塗りを削除し、設定群と端末情報の間に縦区切り線を追加。フォント変更（`FontHelper`）を追加。赤色表示モードの後ろの説明文を削除。時間帯自動切替の既定を OFF に変更（旧設定の `true` は尊重）。Google カレンダー複数登録（URL／公開 ID 対応、`PasswordVault` 保存、表記「このPCに保存」、個別キャッシュ・削除対応）を実装。星図表示設定を 12 項目に細分化（旧 `starLabels` 移行対応）。
- **自己テスト・ドキュメント**: `tests/AstroFrame.Core.Tests/Program.cs` を新モデル・地点切替回帰・今日の時系列・複数カレンダー・最小 PDF 生成へ追随・拡充。`README.md`、`docs/SPEC-WINDOWS.md`、`docs/WORK_LOG.md` を更新。

## 検証できていないこと（Windows 実機で確認が必要）

- 第3版改良後の Windows 環境での `dotnet run` 自己テスト、WinUI Release ビルド、MSIX パッケージング
- Windows 実機へのインストールとアンインストール（証明書の信頼登録を含む）
- 実機での全 7 画面表示、地点切替（プリセット／カスタム／オフライン）、PNG / PDF エクスポートとファイル保存ダイアログ、フォント切替、タイトルバー色追従、システムテーマ切替追従、赤色表示モードの視認性、フルスクリーン切替、スタートアップタスク動作
- 外部 API（気象庁、CelesTrak、adsb.fi / adsbdb.com、SwitchBot、複数 Google カレンダー、GitHub Releases）の実通信

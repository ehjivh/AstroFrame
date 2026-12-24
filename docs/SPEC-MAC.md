# AstroFrame for Mac 仕様書（Avalonia 案）

2026-12-20 に決定した Mac 版の仕様である。Windows 版（WinUI 3 + Win2D）と同一リポジトリで開発し、`AstroFrame.Core` を共有する。表示内容・設定項目は Windows 版第6版改良後と同等を目標とし、Mac 固有の作法に合わせて読み替える項目は本書で明示する。

## 1. 目的と範囲

- macOS 上で動作する横置きフォトフレーム兼天文・天気ダッシュボードを作る。
- 画面はホーム／カレンダー／時計／天文／天気／星図／設定の7画面とし、Windows 版と同等の情報・操作を提供する。
- 天文計算、気象庁天気・警報の解析、iCal 解析、飛行機フィルタ、SwitchBot 署名、予報区カタログ等のロジックは `src/AstroFrame.Core` を Windows 版と共有し、複製しない。
- 設定および履歴の JSON バックアップ形式は Windows 版と互換にし、両 OS 間で移行できるようにする。認証情報はバックアップに含めない。

## 2. 技術構成

| 項目 | 仕様 |
|---|---|
| UI | Avalonia UI（C# / XAML）。Windows 版の XAML 構成を参考に新規作成する |
| 描画 | 星図・時計・月相・天気アイコン・履歴グラフは Avalonia 標準描画（Skia）で再実装する。Win2D 依存コードは持ち込まない |
| 共通ロジック | `src/AstroFrame.Core`（現行 `net11.0`、外部 NuGet なし）をプロジェクト参照する |
| Mac アプリ | `src/AstroFrame.Mac/` を新設する。Windows 版 `src/AstroFrame.App/` には手を入れない |
| 対象 | Apple Silicon（`osx-arm64`）を第一対象とする。Intel（`osx-x64`）は将来候補とし、初期リリースの必須条件にしない |
| 対応 OS | macOS 13 以降を暫定対象とする。実装開始時に Avalonia と .NET の対応範囲を確認して確定する |
| 配布形態 | 自己完結型 `.app` バンドルを入れた DMG。利用者に .NET ランタイムの導入を求めない |

### 実装開始時の確認事項

- Avalonia の最新安定版が対象 .NET バージョンに対応しているか確認する。対応が遅れている場合は、Mac プロジェクト側の対象フレームワークを下げ、あわせて `AstroFrame.Core` のマルチターゲット化（例: `net10.0;net11.0`）を検討する。Windows 版のビルドを壊さないことを優先する。
- Avalonia のバージョンは実装開始時点で固定し、`Directory.Packages.props` 等で一元管理する。プレビュー版は使わない。

## 3. リポジトリ構成

```text
src/
  AstroFrame.Core/    共通ロジック（Windows / Mac 共用）
  AstroFrame.App/     Windows 版（WinUI 3 + Win2D、現行のまま）
  AstroFrame.Mac/     Mac 版（Avalonia、新規）
tests/
  AstroFrame.Core.Tests/  Core 自己テスト（両 OS 共用）
packaging/
  macos/              .app 組み立て・アイコン・DMG 生成スクリプト、ワークフロー案、配布手順書（新規）
docs/
  SPEC-WINDOWS.md     Windows 版仕様
  SPEC-MAC.md         本書
```

- リポジトリ名は2026-12-24に `Windows-Astroframe` から `AstroFrame` へ改名した。GitHub Pages の URL 変更に伴い、Microsoft Store へ登録したプライバシーポリシー URL は v1.1.0 更新提出時に新 URL へ差し替える。
- リリースは OS ごとに分け、タグは `win-vX.Y.Z` / `mac-vX.Y.Z` の形で区別する。バージョン番号は OS 間で無理に同期しない。

## 4. 画面仕様

Windows 版と同等とし、差分のみ記す。

| 画面 | 仕様 |
|---|---|
| 共通 | 下部タブで7画面を切り替える。選択中タブは上線＋太字、番号なし。右側に更新・フルスクリーン・閉じるのアイコンボタンを置く。主要テキストは選択・コピー可能にする |
| ホーム | 左に写真／星図／太陽系、右に時刻・月・日の出入り・今日の天気・警報（警戒レベル別配色・赤色表示モードでも維持）。SwitchBot 設定時は温度・湿度の値のみ表示する |
| カレンダー | 月表示と日別詳細（月図、旧暦、二十四節気は当日のみ、流星群、おすすめ観望時間、該当日の天気、Google カレンダー予定）。PNG / PDF エクスポート対応 |
| 時計 | デジタル／アナログ切替（1〜12の数字あり）。日付と曜日、地点と月齢を2段表示 |
| 天文 | 月・太陽・惑星・ISS 可視通過・流星群・季節別観望天体チートシート。PNG / PDF エクスポート対応 |
| 天気 | 気象庁予報を「今日＋時系列」「明日」「週間予報」の順に表示し、警報・注意報は警戒レベル別配色（5相当＝黒／4相当＝紫／3相当＝赤／2相当＝黄／不明＝赤安全側）とレベル表記で表示する（複数レベル混在時は色分け表示、赤色表示モードでも維持）。PNG / PDF エクスポート対応 |
| 星図 | 今の空（日本式星座線）／黄道図／太陽系の3ページ。人工衛星・ISS・飛行機レイヤー対応。飛行機ラベルは1段目に機体名、経路が分かる場合は2段目に出発地→到着地（IATA コード）を白縁取り・衝突回避付きで表示する。PNG / PDF エクスポート対応 |
| 設定 | 地点、表示、連携、取得頻度、バックアップ、ヘルプ、端末情報。項目は第5節のとおり |

### ウィンドウと操作

- ウィンドウはリサイズ可能とし、最小サイズを設ける。サイズと位置を記憶し、次回起動時に復元する。
- フルスクリーン切替に対応する。起動時フルスクリーン設定を持つ。
- ショートカットは Mac の作法に合わせる。`⌘1`〜`⌘7` で画面切替、`⌘R` で更新、`⌃⌘F` でフルスクリーン切替、`Esc` でフルスクリーン解除、`⌘Q` で終了。左右矢印キーでの画面切替も維持する。
- メニューバーに「AstroFrame／表示／ウィンドウ／ヘルプ」を用意し、主要操作をメニューからも実行できるようにする。
- 閉じる操作では確認ダイアログを出し、タイマーとスリープ抑止を確実に解除する。
- ボタン等には日本語のツールチップと読み上げ名（VoiceOver 対応）を付ける。

## 5. 設定項目

Windows 版と同等とし、Mac 向けの読み替えを明示する。

| 項目 | 仕様 |
|---|---|
| 地点 | 9プリセット（和歌山県・札幌・仙台・東京・名古屋・大阪・広島・福岡・那覇）＋カスタム地点の追加・編集。気象庁予報区カタログ（58府県予報区・142予報区・1805市区町村、オフライン同梱）から検索選択でき、警報対象市区町村と気温対象地点も変更できる |
| 現在地取得 | 設定画面のボタンで CoreLocation から現在地を1回だけ取得し、地点名を編集して登録できる。常時取得はしない。権限が拒否された場合は理由を表示し、手入力へ誘導する |
| ホーム表示・写真 | 写真／星図／太陽系の切替、写真フォルダ指定（フォルダ選択ダイアログ）、送り間隔、一時停止。フォルダが見つからない場合は星図表示へフォールバックし、設定画面で警告する |
| テーマ | ダーク／ライト／自動（日の出・日没連動）／システムに合わせる、の4択。既定は「自動」。赤色表示モード（暗順応用、既定 OFF）を持つ |
| フォント | macOS の日本語フォント（ヒラギノ角ゴシック等）から選択でき、アプリ全体と星図・グラフへ即時反映する |
| 時間帯自動切替 | 既定 OFF。ON 時は Windows 版と同じ時間帯割り当てとし、手動切替後30分保持する |
| 星図表示設定 | 12項目（星座線・星座名・恒星名・惑星・惑星名・人工衛星・人工衛星名・飛行機・飛行機名・ISS・黄道線・グリッド）を個別 ON/OFF でき、ホーム星図と星図画面の両方へ反映する |
| Google カレンダー | 複数登録（非公開 iCal URL または公開カレンダー ID）。設定 ON 時のみ通信する。繰り返し予定表示と予定日の点は個別切替可能 |
| SwitchBot | デバイス一覧の自動取得＋選択反映（手入力も維持）。設定 ON 時のみ通信する。気温履歴（直近7日間、枠線・塗りなしグラフ）を記録する |
| 外部データ取得頻度 | 情報種別ごとに設定でき、既定15分。下限は飛行機2分／天気・警報・SwitchBot・Google カレンダー5分／人工衛星15分、上限1440分 |
| バックアップ | 設定と履歴（気温・電池）を1つの JSON ファイルへエクスポート／インポートする。認証情報は含めない。不正形式はエラー表示して既存データを保持する。Windows 版で書き出したファイルも読み込めること |
| エクスポート | PNG / PDF の形式選択と、エクスポートボタンの表示切替 |
| ログイン時起動 | macOS のログイン項目（SMAppService、macOS 13 以降）へ登録・解除できる |
| スリープ抑止 | フォトフレーム用途向けに、表示中は画面スリープを抑止するオプション（既定 OFF）を持つ。終了時に必ず解除する |
| アップデート確認 | GitHub Releases の最新版を確認し、リリースページへ誘導する。自動更新は行わない |

### Windows 版から持ち込まない項目

- MSIX 関連（スタートアップタスク、Store 提出、自己署名証明書）は対象外とする。
- 電池履歴グラフは Windows 版で削除済みのため、Mac 版でも初期実装には含めない。端末情報に現在の電源状態（電池残量・給電状態）のみ表示する。バックアップ形式の互換のため、履歴データ自体の読み書きは維持する。

## 6. データ保存とセキュリティ

| 種類 | 保存先 |
|---|---|
| 設定・キャッシュ・履歴・ログ | `~/Library/Application Support/AstroFrame/` 配下 |
| 認証情報（SwitchBot トークン／シークレット、Google カレンダー非公開 URL） | macOS キーチェーン。平文ファイルへ保存しない |
| 写真 | 利用者が指定したフォルダを参照する。アプリ内へコピーしない |

- キーチェーンへのアクセスは Security フレームワーク（SecItem）へのネイティブ相互運用で行い、シェルコマンド経由で認証情報を扱わない。
- 位置情報は「現在地を取得」ボタンを押したときだけ取得し、保存するのは利用者が登録した地点の緯度・経度のみとする。`Info.plist` に位置情報の利用目的を日本語で明記する。
- 外部通信は、気象庁（天気・警報）、CelesTrak（軌道要素）、GitHub Releases（更新確認）、および設定 ON 時の SwitchBot、Google カレンダー、飛行機レイヤー（adsb.fi / adsbdb.com）に限る。ON にしていない連携では通信しない。
- ログには認証情報と非公開 URL を書かない。
- プライバシーポリシーは Windows 版と共通のものを流用し、Mac 版固有の保存先（Application Support、キーチェーン）と位置情報の扱いを追記する。

## 7. 自動動作

Windows 版と同等とする。

- **時間帯自動切替（既定 OFF）**: 6〜9時＝天気、9〜17時＝ホーム、17時〜天文薄明終了＝ホーム、夜＝星図、23〜6時＝時計。手動切替後30分保持。
- **新規警報割り込み**: 新規の警報・注意報を検出したらホーム画面へ戻して表示する。地点切替時と設定画面表示中は誤遷移させない。
- **焼き付き防止**: 30分ごとに描画位置を0〜1pxだけ巡回シフトする。
- **取得失敗時**: 前回値を表示し、取得時刻を明示する。画面を空白にしない。
- **ISS 時刻**: Kindle 版・Windows 版と同じ Kepler＋J2 永年項近似とし、「時刻は数分程度ずれることがあります」と明記する。SGP4 精密計算は将来候補とする。

## 8. 配布と署名

- 配布は GitHub Releases の DMG とする。DMG には `AstroFrame.app` と Applications フォルダへのリンクを入れ、ドラッグで導入できる形にする。
- 初期リリースは Apple Developer Program へ加入せず、ad-hoc 署名で配布する。Apple Silicon では ad-hoc 署名がないと実行できないため、`.app` 全体への署名は必須とする。
- ad-hoc 署名では Gatekeeper の警告が出る。README とリリースページに、初回起動時に「システム設定 → プライバシーとセキュリティ → このまま開く」で例外許可する手順を明記する。あわせて DMG の SHA-256 チェックサムを公開する。
- 検疫属性を外すターミナルコマンドは、公式手順としては案内しない。案内が必要な場合は、チェックサム確認とセットで上級者向け補助として書く。
- Developer ID 署名＋公証（警告なし配布）と Mac App Store 配布は、Apple Developer Program（有料、年99米ドル）加入を前提とする将来判断とする。加入する場合は、Hardened Runtime 有効化、公証用資格情報の CI への安全な登録、サンドボックス対応（App Store の場合）を別途仕様化する。
- Bundle Identifier は実装開始時に確定する（候補: `com.github.ehjivh.astroframe`）。一度配布したら変更しない。
- アイコンは Windows 版の正式アイコン素材から `.icns` を生成する。星・土星・月等のモチーフが小さい表示で消えないことを確認する。

## 9. ビルドと CI

- ローカルビルドは Mac 上の .NET SDK で行う。想定コマンドは次のとおり（実装時に確定する）。

```bash
dotnet run --project tests/AstroFrame.Core.Tests/AstroFrame.Core.Tests.csproj -c Release
dotnet publish src/AstroFrame.Mac/AstroFrame.Mac.csproj -c Release -r osx-arm64 --self-contained
./packaging/macos/build-dmg.sh
```

- GitHub Actions は macOS ランナーで Core 自己テスト、Mac アプリのビルド、DMG 生成、チェックサム算出を行い、artifact として保存する。
- ワークフローは Windows 版と同じく手動実行のみとし、push や pull_request では自動実行しない。ワークフローファイルの配置・変更は手動で行う。
- Windows 版の CI と成果物に影響を与えないこと。Core を変更した場合は両 OS の自己テストを通す。

## 10. フェーズ計画と合格ライン

| フェーズ | 内容 | 合格ライン | 状態 |
|---|---|---|---|
| 1. 骨格 | Avalonia プロジェクト新設、7画面のタブ切替、ホーム・時計・星図の描画、テーマ切替 | Mac 実機で起動し、ホーム・時計・星図が Windows 版と同等の内容で表示される。Core 自己テスト合格 | Mac実機でビルド・起動確認済み（2026-12-21） |
| 2. 同等化 | 天気・カレンダー・天文・設定（地点、予報区カタログ、写真、フォント、星図表示設定） | 気象庁の実データで天気・警報が表示され、カレンダー詳細と設定変更が保存・再起動後も維持される | Mac実機で起動確認済み（2026-12-21） |
| 3. 連携・エクスポート | SwitchBot、Google カレンダー、人工衛星・飛行機レイヤー、PNG / PDF エクスポート、バックアップ、現在地取得、ログイン時起動、スリープ抑止、更新確認＋細部修正 | 各連携が設定 ON 時のみ通信し、認証情報がキーチェーンに保存される。Windows 版のバックアップ JSON を読み込める | 実装済み（静的検証のみ・Mac実機未検証、2026-12-21） |
| 4. 配布 | DMG 生成、ad-hoc 署名、アイコン、README・プライバシーポリシー更新、CI 手動実行、チェックサム公開 | 別アカウント／クリーンな環境で DMG から導入し、Gatekeeper 例外許可の手順どおりに初回起動できる | 実装済み（静的検証のみ・Mac実機未検証、2026-12-21） |

### フェーズ1 実装済み範囲と未検証項目（2026-12-20）

- 実装済み（静的検証のみ）:
  - `src/AstroFrame.Mac/` 新設（`net11.0`、Avalonia **12.2.1** 固定：`Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent`、`Info.plist` テンプレート）。
  - メインウィンドウ（下部7タブ、選択中上線＋太字、右側アイコンボタン、ショートカット `⌘1`〜`⌘7` / `⌘R` / `⌃⌘F` / `Esc` / 左右矢印、終了確認ダイアログ、ウィンドウサイズ・位置・選択画面・テーマの `~/Library/Application Support/AstroFrame/settings-mac.json` 保存・復元）。
  - テーマ（ダーク／ライト／自動／システムに合わせる）と赤色表示モード。Windows 版 `ThemePalette` の RGB 値を流用。
  - ホーム（左に簡易星図、右に時刻・日付・月相図・月齢・輝面比・月の出入り・日の出入り・天文薄明・地点名、1分更新）。
  - 時計（デジタル／アナログ切替、1〜12数字付き文字盤、日付と曜日／地点と月齢の2段表示、秒更新）。
  - 星図（「今の空」描画：恒星・日本式星座線・星座名・恒星名・太陽・月・惑星・方位ラベル・高度円／黄道線。黄道図・太陽系・人工衛星・飛行機はフェーズ2プレースホルダ）。
  - カレンダー（当月グリッド・今日の強調・祝日・主要月相。日別詳細はフェーズ2）、天文（月・太陽・暦・惑星7天体。ISS・流星群・チートシートはフェーズ2）、天気（外部通信なしのフェーズ2プレースホルダ）、設定（地点プリセット9件・テーマ4択・赤色モード・起動時フルスクリーン・端末情報）。
- 未検証（この環境に .NET SDK および macOS 実機がないため）:
  - `dotnet restore` / `dotnet build` / コンパイル済みバインディングを含むビルド成功確認。
  - macOS 実機での起動、7画面切替、ショートカット動作、日本語フォント（Hiragino Sans）描画、テーマ切替、星図・月相・アナログ時計の描画、設定ファイルの保存・復元、フルスクリーン・終了確認ダイアログ。
- 検証済み（Mac 実機、2026-12-20〜21）:
  - V-M01: Core 自己テスト28件すべて合格（失敗0件）。
  - Mac アプリ本体がエラーなくビルド・実行できた（Avalonia 12 の `GetPlatformSettings()` 移行修正後、commit `402c926`）。7画面の表示内容の詳細確認は未報告。

### フェーズ2 実装済み範囲と未検証項目（2026-12-21）

- 実装済み（静的検証のみ）:
  - 天気・ISS TLE 取得サービス（`MacNetworkDataService`）: 気象庁 forecast / warning 取得、予報区コード読み替え（`014030→014100`、`460040→460100`）、警報取得のフォールバック、`~/Library/Application Support/AstroFrame/` 配下へのアトミックなキャッシュ保存、失敗時の前回値・取得時刻・stale 表示（偽データ非生成）。取得間隔は既定15分・下限5分（天気）／15分（ISS TLE）。`overview` 専用パーサーは Core に存在せず Windows 版も未使用のため `forecast` / `warning` を使用。
  - 天気画面（`WeatherView`）と天気アイコン描画（`WeatherIconControl`）: 「今日＋時系列（降水確率棒・気温）」「明日」「週間予報（7列）」、警報・注意報バナー、前回値／古いデータ通知バナー、出典・取得時刻。
  - ホーム画面（`HomeView`）: 左ペインで写真スライドショー（`.jpg` / `.jpeg` / `.png` / `.bmp` / `.webp`、赤色モード時オーバーレイ、一時停止／再開、クリック送り、フォルダ不在・0枚時は星図へフォールバック）／星図／太陽系を切替。右ペインで今日の天気・警報・ステータス通知を表示。
  - 新規警報割り込み: 新規の警報・注意報検出時にホームへ戻して表示（地点切替時・設定画面表示中は誤遷移させない）。
  - カレンダー日別詳細（`CalendarView`）: 月表示の日付クリックで詳細表示（月図・月齢・輝面比・月の出入・南中・旧暦・二十四節気は当日のみ・流星群・おすすめ観望時間＋16時間帯バー＋天気非考慮注記・日の出入・薄明・20:00の惑星・該当日の天気）。Google カレンダー予定統合はフェーズ3として明記。
  - 天文画面（`AstroView`）: 1ページ目に ISS 可視通過（近似計算の注記＋TLE 取得時刻付き）と主な流星群を追加。2ページ目に季節別観望天体チートシート（`ObservingCheatSheet`）を実装し切替対応。
  - 星図（`StarChartControl` / `StarChartView`）: 今の空（ISS 通過経路追加）・黄道図・太陽系の3ページを描画。人工衛星・飛行機レイヤーはフェーズ3プレースホルダを維持。
  - 設定画面（`SettingsView`）: 3タブ構成（基本設定／表示・取得頻度／ヘルプ）。カスタム地点の追加・編集・削除、気象庁142予報区・1805市区町村の検索選択、気温対象地点選択、ホーム表示・写真フォルダ選択ダイアログ（`StorageProvider.OpenFolderPickerAsync`）・送り間隔・一時停止、macOS 日本語フォント選択（`MacFontCatalog`、Core の Windows フォント正規化を避けるため `settings-mac.json` の `macFontFamily` に保存）、星図表示設定12項目個別 ON/OFF、取得頻度（天気・人工衛星。飛行機・SwitchBot・Google カレンダーはフェーズ3まで非表示＋注記）、時間帯自動切替（既定 OFF・手動切替後30分保持）、焼き付き防止（30分ごとに0〜1px巡回シフト）。
  - メニューバー（`NativeMenu`）: `App.axaml.cs` に「AstroFrame」（について／設定／終了）、`MainWindow.axaml.cs` に「表示」「ウィンドウ」「ヘルプ」を構築し、画面切替・更新・フルスクリーン・ヘルプタブ遷移・終了をメニューから実行可能に。
- 未検証（この環境に .NET SDK および macOS 実機がないため）:
  - `dotnet restore` / `dotnet build`（Avalonia 12.2.1 およびコンパイル済みバインディングでのコンパイル成功）。
  - macOS 実機での気象庁・CelesTrak 実データ取得、天気・警報表示、新規警報割り込み、写真スライドショー表示とフォルダ選択ダイアログ、日本語フォント反映、カレンダー日別詳細、天文2ページ目、黄道図・太陽系描画、`NativeMenu` 動作、設定の再起動後維持。
- 検証済み（Mac 実機、2026-12-21）:
  - Mac 実機でフェーズ2の無事起動を確認済み（細部指摘4件をフェーズ3で反映）。

### フェーズ3＋細部修正 実装済み範囲と未検証項目（2026-12-21）

- 細部修正（2026-12-21 利用者指摘）:
  - ホーム: 日付横の場所名を削除し日付のみ表示（`DateLocationText`）。月の表示順を「月齢 ○○　月相名」へ変更。天気の「今日:」接頭辞を削除。輝面比の行を削除し余白を詰めた。
  - 時計: 「アナログ時計へ切替／デジタル時計へ切替」ボタンを削除し画面クリックのみで切替。秒表示 ON/OFF 設定（`settings-mac.json` の `clockShowSeconds`、既定 `true`）を追加し、デジタル時計の秒とアナログ時計の秒針の両方へ反映。
  - 天文情報: 出現期間中の流星群がない日は見出し・罫線ごと非表示にし余白を詰めた。
  - 設定再編: 5タブ構成（基本設定／地点／表示・連携／気温履歴／ヘルプ）へ再編し、カスタム地点の追加・編集・削除・座標入力・現在地取得・142予報区検索選択・警報対象市区町村・気温対象地点を新設の「地点」タブへ集約。基本設定タブの地点欄は選択のみとし、既存の保存済み設定互換を維持。
- フェーズ3 実装済み（静的検証のみ）:
  - SwitchBot 連携（`MacKeychainService` / `MacNetworkDataService` / `TemperatureHistoryChartControl`）: 設定 ON 時のみ通信。トークン・シークレットは macOS キーチェーン（`/usr/bin/security` generic password、サービス名 `com.github.ehjivh.astroframe`）へ保存し、設定 JSON・バックアップ・ログへ平文を出さず入力欄へ再表示しない。保存・削除・存在確認 UI、デバイス自動取得＋選択反映、ホーム1台表示（値のみ）、天気画面全台表示、直近7日間気温履歴グラフ（枠線・塗りなし）を実装。
  - Google カレンダー連携: 設定 ON 時のみ取得（新規既定 60分、既存設定の保存値は維持）。非公開 iCal URL／公開カレンダー ID をキーチェーンへ保存し、複数登録・削除・カレンダー月表示の予定日ドット・日別詳細の予定統合（繰り返し予定設定連動）・非公開 URL をログへ出さない保護を実装。
  - 人工衛星・飛行機レイヤー（`StarChartControl` / `StarChartView`）: 今の空に人工衛星（CelesTrak visual 群、既定 ON）と飛行機（adsb.fi、既定 OFF、半径50NM・仰角15°以上・最大5機、adsbdb.com 補完）を追加。飛行機は進行方向回転シルエット＋2段ラベル（機体名／IATA 経路、白／背景色縁取り・`StarLabelPlacer` 衝突回避）。フェーズ2で非表示だった飛行機・SwitchBot・Google カレンダーの取得頻度 UI を復帰し、星図表示12項目の「フェーズ3」注記を撤去。
  - エクスポート（`MacExportService`）: Avalonia `RenderTargetBitmap` と `Core.Export.MinimalPdfWriter`（`WriteableBitmap.Decode` + `ILockedFramebuffer` で BGRA8 変換、`unsafe` 不使用）により PNG / PDF 保存を実装。天文（1・2ページ目）・カレンダー（月表示・日別詳細＝観望計画）・天気・星図の各エクスポートボタン、および「表示」メニューからの PNG / PDF 保存に対応。
  - バックアップ: Windows 版互換 JSON（`AppDataBackup`）による設定・履歴（気温・電池）のエクスポート／インポートを実装。認証情報は含めず、インポート時に形式検証・確認ダイアログ・書き込み失敗時ロールバックを行い、Mac 固有設定（ウィンドウ配置・フォント・実際の LaunchAgent 状態）とキーチェーンは保持。
  - 現在地取得（`MacLocationService`）: Objective-C ランタイム P/Invoke（`libobjc.A.dylib` + `CoreLocation.framework`、`objc_msgSend` 戻り値型別宣言）で `CLLocationManager` から1回だけ取得し、地点候補として入力欄へ提示（自動上書きなし、偽座標非生成）。許可拒否・サービス無効・タイムアウト・非 `.app` バンドル実行時の案内を表示し手入力へ誘導。
  - ログイン時起動（`MacAutostartService`）: LaunchAgent（`~/Library/LaunchAgents/com.github.ehjivh.astroframe.plist`）の作成／削除で切替。実行パスは `Environment.ProcessPath` を使用し、`dotnet` ホスト経由時はエントリ `.dll` を引数に付与。
  - スリープ抑止（`MacPowerService`）: `/usr/bin/caffeinate -d -i -w <pid>` のプロセス管理で ON/OFF（アプリ終了・異常終了時に解除）。端末情報に `/usr/bin/pmset -g batt` による電源状態（電池残量・給電状態）を表示。
  - アップデート確認: GitHub Releases API から最新版（`html_url` 優先）を確認。手動ボタン＋設定 ON 時の起動時1回確認（上部通知バー表示・自動更新なし）。
- 仕様書（第5・6節）との差分と判断理由:
  - キーチェーンは第6節の SecItem ネイティブ相互運用案に対し、実装指示書および静的検証環境での安全性・確実性を優先し `/usr/bin/security` generic password 経由（`UseShellExecute = false` + `ArgumentList`、シェル非経由）とした。
  - ログイン時起動は第5節の `SMAppService` 案に対し、実装指示書に従い LaunchAgent plist（`~/Library/LaunchAgents/`）方式とした。`.app` バンドル・`dotnet run` の両方で構成可能で、Apple Developer Program 未加入環境でも動作する。
  - スリープ抑止は `/usr/bin/caffeinate -d -i -w <pid>` 方式を採用した（アプリ終了時の自動解除を OS 側で保証するため）。
  - Mac 固有の追加設定（`clockShowSeconds` / `preventSleep` / `checkUpdatesOnStartup`）は `Core.AppSettings` を変更しない方針のため `settings-mac.json` の `MacSettingsDocument` へ格納した（バックアップ JSON の互換性にも影響しない）。
- 未検証（この環境に .NET SDK および macOS 実機がないため）:
  - `dotnet build`（Avalonia 12.2.1 コンパイル、`RenderTargetBitmap` / `WriteableBitmap.Decode` / `StorageProvider.SaveFilePickerAsync` / `Launcher.LaunchUriAsync` / `TextBox.PasswordChar`）。
  - macOS 実機での `/usr/bin/security` キーチェーン保存・取得・存在確認・削除（`errSecNotFound` 44 等）。
  - LaunchAgent plist の登録・解除および次回ログイン時の起動。
  - `caffeinate` によるスリープ抑止・解除および `pmset -g batt` 表示。
  - `MacLocationService` の CoreLocation P/Invoke（arm64 ABI・`objc_allocateClassPair` デリゲートコールバック・TCC 許可ダイアログ・`.app` バンドル実行時動作）。
  - SwitchBot API、Google カレンダー iCal、CelesTrak visual 群、adsb.fi / adsbdb.com、GitHub Releases の実データ取得。
  - PNG / PDF エクスポート結果ファイルの実表示、Windows 版バックアップ JSON の実ファイル相互インポート、全画面の実機表示・レイアウト確認。

### フェーズ4 実装済み範囲と未検証項目（2026-12-21）

- 実装済み（静的検証のみ）:
  - アプリアイコン原画: `src/AstroFrame.App/Assets/Square150x150Logo.scale-400.png`（600×600 px）を可逆 RGBA 変換して `src/AstroFrame.Mac/Assets/AppIcon.png` へ複製。`docs/store-assets/icon-1024.png`（1024×1024）は実ピクセル確認で前面モチーフが背景同色の暗色になっており不適なため不採用。原画が 1024px 未満のため、`icon_512x512@2x.png`（1024×1024）生成時に約 1.71 倍の拡大となる。
  - アイコン生成スクリプト: `packaging/macos/build-icon.sh`（macOS 上で `sips` + `iconutil` により 16〜1024px の 10 サイズ iconset から `AppIcon.icns` を生成）。
  - `src/AstroFrame.Mac/Info.plist`: `CFBundleIconFile`（`AppIcon`）および `NSLocationWhenInUseUsageDescription`（文言は既存 `NSLocationUsageDescription` と同一）を追加。既存 `NSLocationUsageDescription` も互換のため保持。
  - `src/AstroFrame.Mac/AstroFrame.Mac.csproj`: `<Version>0.1.0</Version>` を追加（`AppSettings.CurrentVersion` および `Info.plist` と整合）。
  - `.app` バンドル生成スクリプト: `packaging/macos/build-app.sh`（`osx-arm64` 自己完結型 `dotnet publish`、`Contents/MacOS/` 配置、`PkgInfo` 生成、`build-icon.sh` 呼び出し、`Info.plist` 配置・`PlistBuddy` によるバージョン反映・`plutil -lint`、`xattr -cr` でビルド時メタデータ清掃、ad-hoc 署名、`codesign --verify --deep --strict`、実行権限付与）。
  - DMG 生成スクリプト: `packaging/macos/build-dmg.sh`（既定で `build-app.sh` を呼ぶ一括入口、`AstroFrame.app` + `/Applications` シンボリックリンク、`AstroFrame-<version>-macos-arm64.dmg` 生成、`hdiutil verify`、`.sha256` 出力と自己照合）。
  - GitHub Actions ワークフロー案: `packaging/macos/macos-build.yml`（`.github/workflows/macos-build.yml` へ手動配置する案。`workflow_dispatch` のみ、`macos-15`、.NET 11 SDK、Core 自己テスト、DMG 生成、artifact アップロード。Releases 自動作成は行わない）。
  - 配布手順書: `packaging/macos/RELEASE-MAC.md`（ローカル生成、Actions 手動配置・実行、Releases 手動添付、リリースノート記載テンプレート、Gatekeeper 初回起動手順〔警告後に「システム設定 → プライバシーとセキュリティ → このまま開く」、Sequoia 以降は右クリック→「開く」不可、`xattr` 除去は公式手順として不記載〕）。
  - ドキュメント更新: `README.md`（Mac 版配布・Gatekeeper・チェックサム確認・ビルド手順追記）、`docs/PRIVACY.md`（Mac 版の保存先・キーチェーン・位置情報・削除手順追記）、本書（ディレクトリ名・フェーズ4状態同期）。
- 仕様書との差分と判断理由:
  - 第3節・第9節の旧ディレクトリ名 `packaging/mac/` に対し、フェーズ4実装指示書に合わせて `packaging/macos/` を採用し、本書も更新した。
  - ワークフロー案は GitHub App の `workflows` 権限不足のため `.github/workflows/` へ直接置かず `packaging/macos/macos-build.yml` へ配置し、管理者が手動配置する運用とした。
- 未検証（この環境に .NET SDK および macOS 実機がないため）:
  - `build-icon.sh` による実 `.icns` 生成と、1024px 拡大時・小サイズ（16px/32px）でのアイコン視認性確認。
  - `build-app.sh` による `dotnet publish`（`osx-arm64` 自己完結型）、`Info.plist` バージョン反映、ad-hoc 署名・`codesign --verify` 合格。
  - `build-dmg.sh` による DMG 生成・`hdiutil verify`・マウント・`/Applications` へのドラッグ導入・SHA-256 照合。
  - V-M10: 別アカウントまたはクリーン環境での初回起動と Gatekeeper 例外許可手順（システム設定 → プライバシーとセキュリティ → このまま開く）の再現確認、位置情報ダイアログ表示（`NSLocationWhenInUseUsageDescription`）確認。
  - GitHub Actions（`macos-15` + .NET 11 SDK）での手動配置・実行・artifact 取得。

## 11. 検証項目

実装完了の報告では、検証済みと未検証を分けて示す。最低限、次の項目を確認する。

- V-M01: Core 自己テストが macOS 上で合格する。
- V-M02: 7画面すべてが表示され、タブ・ショートカット・メニューで切り替えられる。
- V-M03: 星図（今の空・黄道図・太陽系）と飛行機2段ラベルが描画され、ラベル衝突回避が働く。
- V-M04: 天気・警報・予報区選択が実データで動作し、取得失敗時に前回値と取得時刻が表示される。
- V-M05: 設定が再起動後も維持され、Windows 版バックアップ JSON のインポートで地点・表示設定が復元される（認証情報は復元されない）。
- V-M06: SwitchBot・Google カレンダーの認証情報がキーチェーンに保存され、設定ファイルとログに平文で残らない。
- V-M07: 現在地取得の許可・拒否の両経路で、クラッシュせず適切に表示される。
- V-M08: フルスクリーン、ログイン時起動、スリープ抑止とその解除が実機で動作する。
- V-M09: PNG / PDF エクスポートが開けるファイルとして生成される。
- V-M10: DMG からの導入と Gatekeeper 例外許可手順が、記載どおりに再現できる。

## 12. 対象外・将来候補

- Mac App Store 配布、Developer ID 署名＋公証（第8節の将来判断）。
- Intel Mac（`osx-x64`）版と universal バイナリ。
- WidgetKit ウィジェット、メニューバー常駐。Avalonia では実現が難しいため、必要になった場合は Swift 拡張の併設を別途検討する。
- iCloud 同期、自動更新（Sparkle 等）。
- SGP4 精密軌道計算。
- リポジトリ名の `AstroFrame` への改名（第3節）。

## 13. 未決定事項

| ID | 項目 | 備考 |
|---|---|---|
| D-M01 | 対応 macOS の下限 | 暫定 macOS 13 以降。Avalonia と .NET の対応確認後に確定 |
| D-M02 | Bundle Identifier | 候補 `com.github.ehjivh.astroframe`。配布前に確定し、以後変更しない |
| D-M03 | Apple Developer Program 加入の要否と時期 | 初期は加入なし。利用者数と警告の負担を見て判断 |
| D-M04 | Intel 版の要否 | 需要が確認できたら追加 |
| D-M05 | リポジトリ改名の時期 | Mac 版リリース時が候補。Pages URL と Store 登録 URL の更新を伴う |

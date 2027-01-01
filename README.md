# AstroFrame

Windows / Mac / Web 用の横置きフォトフレーム兼天文・天気ダッシュボードである。
写真、時刻、カレンダー、天文情報、天気、星図を1つの画面で切り替えて表示する。
Windows 版は Windows 10 バージョン 1809 以降（x64 / ARM64、ARM64 版は実機未検証）向けにインストーラー exe（GitHub Releases）として配布し、Microsoft Store でも配布している（[AstroFrame for Windows](https://apps.microsoft.com/detail/9NL695MW2M41)）。
Mac 版は Apple Silicon・macOS 13 以降向けに DMG として配布する。Web 版は [GitHub Pages](https://ehjivh.github.io/AstroFrame/) で公開している。表示内容・設定項目は各版で同等を目標とし、
天文計算等の共通処理（`src/AstroFrame.Core/`）を共有する。

## 画面

- **ホーム**：写真または星図と、時刻・月・日の出入り・今日の天気・警報・注意報（警戒レベル別配色）を表示する。SwitchBot 温湿度計を設定した場合は実測値も表示する。
- **カレンダー**：月表示と、日をクリックして開く詳細画面。月図、旧暦、二十四節気（当日のみ）、流星群、おすすめ観望時間、該当日の天気、Google カレンダーの予定を表示する。
- **時計**：デジタル／アナログ切替。日付と曜日、地点、月齢を表示する。
- **天文**：月・太陽・惑星・ISS 可視通過・流星群・季節別観望天体を表示する。
- **天気**：気象庁の予報を「今日＋時系列」「明日」「週間予報」の順に表示し、警報・注意報は気象庁の警戒レベル別配色（レベル5相当＝黒／4相当＝紫／3相当＝赤／2相当＝黄）で表示する。
- **星図**：今の空（日本式星座線）、黄道図、太陽系の3ページ。人工衛星、ISS、飛行機のレイヤーを表示できる。飛行機ラベルは1段目に機体名（コールサイン等）、経路が分かる場合は2段目に出発地→到着地（IATA コード）を表示する。
- **設定**：基本設定／地点／表示・連携／気温履歴／ヘルプの5タブと端末情報。基本設定では地点の選択のみを行い、カスタム地点の追加・編集・削除・座標入力・現在地取得・天気予報区の設定は「地点」タブで行う。

下部のタブ、左右矢印キー、数字キー `1`〜`7` で画面を切り替える。
`F11` でフルスクリーン、`Esc` で解除、`F5` で更新する。
主要な文字は選択してコピーできる。
天文・天気・カレンダー・カレンダー詳細・星図は、PNG または PDF へエクスポートできる。

## スクリーンショット

| ホーム | カレンダー |
|---|---|
| ![ホーム](docs/screenshots/01-home.png) | ![カレンダー](docs/screenshots/02-calendar.png) |

| 時計 | 天文 |
|---|---|
| ![時計](docs/screenshots/03-clock.png) | ![天文](docs/screenshots/04-astronomy.png) |

| 天気 | 星図 |
|---|---|
| ![天気](docs/screenshots/05-weather.png) | ![星図](docs/screenshots/06-starchart.png) |

## 主な機能

- 地点プリセット9件（和歌山県・札幌・仙台・東京・名古屋・大阪・広島・福岡・那覇）とカスタム地点の追加・編集・削除。設定は Mac 版と同じ「基本設定／地点／表示・連携／気温履歴／ヘルプ」の5タブ構成で、基本設定タブではプリセットおよび登録済みカスタム地点の選択のみを行う。「地点」タブではカスタム地点の追加・編集・削除・座標（緯度・経度）入力、アプリ同梱の気象庁予報区カタログ（58府県予報区・142予報区・1805市区町村、オフライン動作）からの都道府県・地方名・予報区名・市区町村名での検索選択、選択中地点の予報区上書き・解除（「既定に戻す」）、警報対象市区町村および予報JSON内の気温対象地点の変更ができる（カスタム地点の既定値は最寄りプリセット流用）。「地点」タブの「現在地を取得」ボタンで現在地を1回だけ取得し、地点名を編集して登録できる（常時取得はしない。位置情報の利用は設定で有効・無効を切り替えられる）。最後に選んだ地点を次回起動時にも使う。
- 設定および履歴（気温履歴・電池履歴）の JSON エクスポート／インポート機能。認証情報（SwitchBot トークン／シークレット、Google カレンダー非公開 URL）はバックアップに含めない。
- テーマはダーク／ライト／自動（日の出・日没連動）／デバイスに合わせる、の4択。暗順応用の赤色表示モードもある（警報・注意報バナーは安全情報として警戒レベル別配色をそのまま維持する）。
- フォント変更、写真フォルダ指定と送り間隔、起動時フルスクリーン、Windows スタートアップ起動。
- 星図の表示項目を個別に切替できる（星座線、星座名、恒星名、惑星、人工衛星、飛行機、ISS、黄道線、グリッドと各ラベル）。
- Google カレンダー連携（複数登録可）と SwitchBot 連携（デバイス一覧の自動取得可）。いずれも設定で ON にした場合のみ通信する。
- 外部データの取得頻度を情報ごとに設定できる（天気は既定15分、人工衛星・ISSはCelesTrakの利用ポリシーにより120分以上）。
- 時間帯による画面の自動切替（既定 OFF）と、新規警報時のホーム表示。
- 設定はインストール先の外に保存し、アップデートや配布形態の切替（MSIX 版／exe 版）でも引き継ぐ。保存時には直前の内容をバックアップとして残し、破損時は復旧する。

天文計算はアプリ内で行う。外部から取得するのは、気象庁の天気・警報、CelesTrak の軌道要素、
更新確認時の GitHub Releases 情報、および設定で ON にした SwitchBot、Google カレンダー、
飛行機レイヤー（adsb.fi / adsbdb.com）のデータだけである。
ISS の時刻は近似計算のため、数分程度ずれることがある。


## Web 版

[https://ehjivh.github.io/AstroFrame/](https://ehjivh.github.io/AstroFrame/) で公開している。インストール不要で、ブラウザだけでホーム／カレンダー／時計／天文／天気／星図／設定の7画面を使える。PWA 対応のためホーム画面へ追加でき、オフラインでも起動できる。

- 認証情報を使う連携（SwitchBot、Google カレンダー）と飛行機レイヤーは Web 版にはない。それ以外の星図・人工衛星・ISS・天気・警報・カレンダー・時計・天文・写真スライドショー・PNG 保存・カスタム地点・設定エクスポート／インポート・スリープ抑止・フルスクリーン・フォント選択・時間帯自動切替・焼き付き防止を使える。
- 既定地点は和歌山県北部である。カスタム地点の追加時は、気象庁予報区カタログ（58オフィス・142予報区・1,805市区町村）を検索時にダウンロードしてキャッシュし、予報区・市区町村を検索できる。
- 設定はブラウザの localStorage に保存する。写真は端末内でのみ表示し、再訪時には保持されない。
- 実体は `docs/index.html`（単一ファイル）と `docs/data/jma-area-catalog.json`、`docs/manifest.webmanifest`、`docs/sw.js` である。

## インストール

- **Windows 版（インストーラー exe / GitHub Releases）**：GitHub Releases から環境に応じて x64 用（`AstroFrame-<version>-windows-x64-setup.exe`）または ARM64 用（`AstroFrame-<version>-windows-arm64-setup.exe`、**実機未検証**）をダウンロードして実行する（ユーザー単位インストールのため管理者権限不要、.NET ランタイム事前導入不要）。未署名のため初回は SmartScreen 警告で **「詳細情報」→「実行」** を選ぶ。手順・チェックサム確認・削除方法は [docs/INSTALL.md](docs/INSTALL.md) および [packaging/RELEASE-WINDOWS.md](packaging/RELEASE-WINDOWS.md) を参照。
- **Windows 版（Microsoft Store）**：[Microsoft Store](https://apps.microsoft.com/detail/9NL695MW2M41) からインストールできる。更新はStore経由で自動配信される。
- **Mac 版（DMG / GitHub Releases）**：下記の Mac 版節および [packaging/macos/RELEASE-MAC.md](packaging/macos/RELEASE-MAC.md) を参照。

## 開発

- `src/AstroFrame.Core/`：天文計算、天気・カレンダー解析、設定モデル等（`net11.0`）
- `src/AstroFrame.App/`：WinUI 3 + Win2D のアプリ本体（`net11.0-windows10.0.19041.0`）
- `tests/AstroFrame.Core.Tests/`：外部 NuGet 非依存の自己テスト
- `src/AstroFrame.Mac/`：Avalonia 12.2.1 ベースの Mac 版アプリ本体（`net11.0`）
- `packaging/`：MSIX 生成、Store 提出用パッケージ生成、unpackaged publish、NSIS インストーラー exe 生成、アイコン生成、Windows / 両 OS 向け CI ワークフロー案、配布手順書
- `packaging/macos/`：Mac 版のアイコン・`.app`・DMG 生成スクリプト、CI ワークフロー案、配布手順書
- `docs/`：Web 版（GitHub Pages）、仕様書、プライバシーポリシー

Windows 環境（.NET 11 SDK）での実行例：

```powershell
dotnet run --project tests/AstroFrame.Core.Tests/AstroFrame.Core.Tests.csproj -c Release
# GitHub Releases 配布用インストーラー exe（NSIS 3 が必要）
./packaging/build-installer.ps1
./packaging/build-installer.ps1 -RuntimeIdentifier win-arm64 -Platform ARM64
# MSIX（自己署名: x64 / ARM64）
./packaging/build-msix.ps1 -Configuration Release -Platform x64 -CreateSelfSignedCert
./packaging/build-msix.ps1 -Configuration Release -Platform ARM64 -CreateSelfSignedCert
# Microsoft Store 提出用 MSIX バンドル（既定: x64|ARM64、単一指定も可）
./packaging/build-store-package.ps1
./packaging/build-store-package.ps1 -Configuration Release -Platform x64
```

### Mac 版

`src/AstroFrame.Mac/` は Avalonia（12.2.1）ベースの macOS 版である（仕様は [docs/SPEC-MAC.md](docs/SPEC-MAC.md)、配布手順は [packaging/macos/RELEASE-MAC.md](packaging/macos/RELEASE-MAC.md) を参照）。
画面切替は下部タブ、左右矢印キー、`⌘1`〜`⌘7` で行い、`⌘R` で更新、`⌃⌘F` でフルスクリーン切替、`Esc` で解除する。メニューバー（AstroFrame／表示／ウィンドウ／ヘルプ）からも操作できる。
設定は「基本設定／地点／表示・連携／気温履歴／ヘルプ」の5タブ構成で、基本設定では地点の選択のみを行い、カスタム地点の追加・座標・天気予報区の設定は「地点」タブで行う。時計の秒表示は設定で切り替えられる。

- **配布形態**：Apple Silicon（`osx-arm64`）・macOS 13 以降向けの自己完結型 `.app` を入れた DMG（`AstroFrame-<version>-macos-arm64.dmg`）を GitHub Releases で配布する。利用者に .NET ランタイムの導入は求めない。
- **初回起動時の注意（Gatekeeper）**：Apple Developer Program 未加入のため ad-hoc 署名で配布する。初回起動時は警告が表示されるため、一度アプリを開こうとして警告を出した後、**「システム設定」→「プライバシーとセキュリティ」→「このまま開く」** から許可すること（macOS Sequoia 以降は右クリック→「開く」が使えない）。
- **チェックサム確認**：DMG とあわせて公開される `.sha256` ファイルを同じフォルダに置き、`shasum -a 256 -c AstroFrame-<version>-macos-arm64.dmg.sha256` で `OK` と表示されることを確認する。
- **認証情報の保存**：SwitchBot のトークン・シークレットおよび Google カレンダーの非公開 iCal URL は macOS キーチェーン（`/usr/bin/security` generic password、サービス名 `com.github.ehjivh.astroframe`）へ保存し、設定 JSON・バックアップ・ログには平文を書かず画面にも再表示しない。
- **位置情報の扱い**：「地点」タブの「現在地を取得」を押したときだけ CoreLocation から1回取得し、地点候補として入力欄へ提示する（自動上書きはしない）。macOS の位置情報許可が必要であり、許可が得られない場合や `.app` バンドル外からの起動時は案内を表示し手入力へ誘導する。

Mac 環境（.NET 11 SDK）での起動・パッケージ生成例：

```bash
dotnet run --project src/AstroFrame.Mac
chmod +x packaging/macos/*.sh
./packaging/macos/build-dmg.sh
```

## ドキュメント

- [docs/INSTALL.md](docs/INSTALL.md)：インストーラー exe / MSIX の導入・削除と証明書の信頼登録
- [packaging/RELEASE-WINDOWS.md](packaging/RELEASE-WINDOWS.md)：Windows 版インストーラー exe 生成・配布・SmartScreen 初回手順・Mac 版との同時添付
- [packaging/macos/RELEASE-MAC.md](packaging/macos/RELEASE-MAC.md)：Mac 版の DMG 生成・配布・Gatekeeper 初回起動手順
- [docs/PRIVACY.md](docs/PRIVACY.md)：プライバシーポリシー
- [docs/SPEC-WINDOWS.md](docs/SPEC-WINDOWS.md)：Windows 版仕様
- [docs/SPEC-MAC.md](docs/SPEC-MAC.md)：Mac 版仕様
- [docs/STORE-SUBMISSION.md](docs/STORE-SUBMISSION.md)：Microsoft Store 提出チェックリスト
- [NOTICE.md](NOTICE.md)：同梱データおよび外部 API の出典・ライセンス

## ライセンス

コードおよびドキュメントは [MIT License](LICENSE) である。
同梱データにはそれぞれのライセンスが適用されるため、[NOTICE.md](NOTICE.md) を参照すること。

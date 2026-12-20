# アプリアイコン画像について

バイナリファイル（PNG・ICO）はリポジトリに含めず、ビルド時に `packaging/ensure-assets.ps1` が不足分のプレースホルダ画像を自動生成する。正式なアイコン画像をこのフォルダへ置けば、スクリプトは既存ファイルを上書きせずそのまま使用する。

必要なファイル一覧:

- `StoreLogo.png` (50x50)
- `Square44x44Logo.scale-200.png` (88x88)
- `Square44x44Logo.targetsize-24_altform-unplated.png` (24x24)
- `Square150x150Logo.scale-200.png` (300x300)
- `Wide310x150Logo.scale-200.png` (620x300)
- `LockScreenLogo.scale-200.png` (48x48)
- `SplashScreen.scale-200.png` (1240x600)
- `app.ico` (任意・ウィンドウアイコン用)

; AstroFrame for Windows NSIS インストーラースクリプト（ユーザー単位・管理者権限不要・日本語 UI）
; build-installer.ps1 から /INPUTCHARSET UTF8 /D... オプション付きで呼び出される想定。

Unicode True
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!insertmacro GetSize
!insertmacro un.GetParameters
!insertmacro un.GetOptions

; --- 既定値（makensis /D で上書き可能） ---
!ifndef APP_NAME
  !define APP_NAME "AstroFrame for Windows"
!endif
!ifndef APP_SHORT_NAME
  !define APP_SHORT_NAME "AstroFrame"
!endif
!ifndef APP_PUBLISHER
  !define APP_PUBLISHER "Tatsuki"
!endif
!ifndef APP_EXE
  !define APP_EXE "AstroFrame.App.exe"
!endif
!ifndef APP_URL
  !define APP_URL "https://github.com/ehjivh/Windows-Astroframe"
!endif
!ifndef APP_VERSION
  !define APP_VERSION "0.1.0"
!endif
!ifndef APP_VERSION_NUMERIC
  !define APP_VERSION_NUMERIC "0.1.0.0"
!endif
!ifndef PUBLISH_DIR
  !define PUBLISH_DIR "..\..\dist\windows-unpackaged"
!endif
!ifndef OUTPUT_FILE
  !define OUTPUT_FILE "..\..\dist\windows\AstroFrame-${APP_VERSION}-windows-x64-setup.exe"
!endif
!ifndef UNINSTALL_REG_KEY
  !define UNINSTALL_REG_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AstroFrameWindows"
!endif
!ifndef RUN_REG_KEY
  !define RUN_REG_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!endif
!ifndef RUN_VALUE_NAME
  !define RUN_VALUE_NAME "AstroFrameWindows"
!endif

; --- 基本設定 ---
Name "${APP_NAME} ${APP_VERSION}"
OutFile "${OUTPUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\${APP_SHORT_NAME}"
InstallDirRegKey HKCU "${UNINSTALL_REG_KEY}" "InstallLocation"
BrandingText "${APP_NAME}"

; --- バージョン情報（ファイルプロパティ） ---
VIProductVersion "${APP_VERSION_NUMERIC}"
VIAddVersionKey /LANG=1041 "ProductName" "${APP_NAME}"
VIAddVersionKey /LANG=1041 "FileDescription" "${APP_NAME} セットアップ"
VIAddVersionKey /LANG=1041 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=1041 "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=1041 "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey /LANG=1041 "LegalCopyright" "Copyright (c) 2026 ${APP_PUBLISHER}"

; --- Modern UI 2 設定 ---
!define MUI_ABORTWARNING
!ifdef APP_ICON
  ; インストーラーとアンインストーラーは必ず同一の .ico を指定してサイズ不一致を防ぐ
  !define MUI_ICON "${APP_ICON}"
  !define MUI_UNICON "${APP_ICON}"
  !define SHORTCUT_ICON "$INSTDIR\AstroFrame.ico"
!else
  !define SHORTCUT_ICON "$INSTDIR\${APP_EXE}"
!endif

!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "${APP_NAME} を起動する"

; --- ウィザードページ ---
!insertmacro MUI_PAGE_WELCOME
!ifdef LICENSE_FILE
  !insertmacro MUI_PAGE_LICENSE "${LICENSE_FILE}"
!endif
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

; --- 言語（日本語 UI） ---
!insertmacro MUI_LANGUAGE "Japanese"

Function .onInit
  SetShellVarContext current
FunctionEnd

Function un.onInit
  SetShellVarContext current
FunctionEnd

; --- インストールセクション ---
Section "AstroFrame 本体（必須）" SecMain
  SectionIn RO

  ; 実行中チェック（既存 EXE がロックされていれば中止）
  ${If} ${FileExists} "$INSTDIR\${APP_EXE}"
    ClearErrors
    FileOpen $R9 "$INSTDIR\${APP_EXE}" a
    ${If} ${Errors}
      MessageBox MB_ICONEXCLAMATION|MB_OK "${APP_NAME} が起動中です。アプリを終了してから再実行してください。"
      Abort
    ${EndIf}
    FileClose $R9
  ${EndIf}

  ; 上書きインストール時: 旧アンインストーラーを実行して旧配布ファイルを整理する
  ; /KEEP_STARTUP によりスタートアップ登録を維持し、%LocalAppData%\AstroFrameWindows の設定・履歴も保持する
  ${If} ${FileExists} "$INSTDIR\Uninstall.exe"
    DetailPrint "以前のバージョンのファイルを整理しています..."
    ExecWait '"$INSTDIR\Uninstall.exe" /S /KEEP_STARTUP _?=$INSTDIR' $R0
    Delete "$INSTDIR\Uninstall.exe"
  ${EndIf}

  ; 配布ファイルの配置
  !ifdef INSTALL_FILES_NSH
    !include "${INSTALL_FILES_NSH}"
  !else
    SetOutPath "$INSTDIR"
    File /r "${PUBLISH_DIR}\*.*"
  !endif

  !ifdef APP_ICON
    SetOutPath "$INSTDIR"
    File "/oname=AstroFrame.ico" "${APP_ICON}"
  !endif

  ; アンインストーラー生成
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  ; スタートメニューショートカット（ユーザー単位）
  CreateDirectory "$SMPROGRAMS\${APP_SHORT_NAME}"
  SetOutPath "$INSTDIR"
  CreateShortCut "$SMPROGRAMS\${APP_SHORT_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "${SHORTCUT_ICON}" 0

  ; コントロールパネル / 「インストールされているアプリ」登録（HKCU）
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "Publisher" "${APP_PUBLISHER}"
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "DisplayIcon" "${SHORTCUT_ICON}"
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKCU "${UNINSTALL_REG_KEY}" "URLInfoAbout" "${APP_URL}"
  WriteRegDWORD HKCU "${UNINSTALL_REG_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_REG_KEY}" "NoRepair" 1

  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTALL_REG_KEY}" "EstimatedSize" "$0"
SectionEnd

Section "デスクトップにショートカットを作成" SecDesktop
  SetOutPath "$INSTDIR"
  CreateShortCut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "${SHORTCUT_ICON}" 0
SectionEnd

; --- コンポーネント説明 ---
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "${APP_NAME} 本体とスタートメニューのショートカットをインストールします。"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "デスクトップに ${APP_NAME} を起動するショートカットを作成します。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; --- アンインストールセクション ---
Section "Uninstall"
  ; 実行中チェック
  ${If} ${FileExists} "$INSTDIR\${APP_EXE}"
    ClearErrors
    FileOpen $R9 "$INSTDIR\${APP_EXE}" a
    ${If} ${Errors}
      MessageBox MB_ICONEXCLAMATION|MB_OK "${APP_NAME} が起動中です。アプリを終了してからアンインストールしてください。"
      Abort
    ${EndIf}
    FileClose $R9
  ${EndIf}

  ; ショートカット削除
  Delete "$SMPROGRAMS\${APP_SHORT_NAME}\${APP_NAME}.lnk"
  RMDir "$SMPROGRAMS\${APP_SHORT_NAME}"
  Delete "$DESKTOP\${APP_NAME}.lnk"

  ; 配布ファイル・ディレクトリの削除
  !ifdef UNINSTALL_FILES_NSH
    !include "${UNINSTALL_FILES_NSH}"
  !else
    Delete "$INSTDIR\${APP_EXE}"
    Delete "$INSTDIR\AstroFrame.App.dll"
    Delete "$INSTDIR\AstroFrame.Core.dll"
    Delete "$INSTDIR\resources.pri"
    RMDir /r "$INSTDIR\Assets"
  !endif

  Delete "$INSTDIR\AstroFrame.ico"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  ; アンインストール情報削除
  DeleteRegKey HKCU "${UNINSTALL_REG_KEY}"

  ; 通常アンインストール時のみスタートアップ登録（HKCU\...\Run）を削除する
  ; 上書きインストール時の /KEEP_STARTUP 指定中は維持する
  ${un.GetParameters} $R0
  ClearErrors
  ${un.GetOptions} $R0 "/KEEP_STARTUP" $R1
  ${If} ${Errors}
    DeleteRegValue HKCU "${RUN_REG_KEY}" "${RUN_VALUE_NAME}"
  ${EndIf}

  ; 注: ユーザーデータ（%LocalAppData%\AstroFrameWindows）は保持し、ここでは削除しない。
SectionEnd

#!/usr/bin/env bash
# AstroFrame for Mac アイコン（AppIcon.icns）生成スクリプト
# macOS 上で sips と iconutil を使い、原画 PNG から 16〜1024px の .iconset を作成して .icns を生成する。

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"

DEFAULT_INPUT="$REPO_ROOT/src/AstroFrame.Mac/Assets/AppIcon.png"
DEFAULT_OUTPUT="$REPO_ROOT/src/AstroFrame.Mac/Assets/AppIcon.icns"

usage() {
    cat <<EOF
使い方: $(basename "$0") [入力PNG] [出力ICNS]

オプション:
  -h, --help  このヘルプを表示する

既定値:
  入力PNG : src/AstroFrame.Mac/Assets/AppIcon.png
  出力ICNS: src/AstroFrame.Mac/Assets/AppIcon.icns
EOF
}

die() {
    echo "エラー: $*" >&2
    exit 1
}

if [ "$#" -gt 0 ]; then
    case "$1" in
        -h|--help)
            usage
            exit 0
            ;;
    esac
fi

if [ "$#" -gt 2 ]; then
    usage >&2
    die "引数が多すぎます。"
fi

INPUT_PNG="${1:-$DEFAULT_INPUT}"
OUTPUT_ICNS="${2:-$DEFAULT_OUTPUT}"

if [ "$(uname -s)" != "Darwin" ]; then
    die "このスクリプトは macOS 上でのみ実行できます（sips / iconutil が必要です）。"
fi

command -v sips >/dev/null 2>&1 || die "sips コマンドが見つかりません。macOS 標準環境で実行してください。"
command -v iconutil >/dev/null 2>&1 || die "iconutil コマンドが見つかりません。Xcode Command Line Tools 等を確認してください。"

[ -f "$INPUT_PNG" ] || die "入力 PNG ファイルが見つかりません: $INPUT_PNG"

WIDTH="$(sips -g pixelWidth "$INPUT_PNG" 2>/dev/null | awk '/pixelWidth:/ {print $2; exit}')"
HEIGHT="$(sips -g pixelHeight "$INPUT_PNG" 2>/dev/null | awk '/pixelHeight:/ {print $2; exit}')"

if [ -z "$WIDTH" ] || [ -z "$HEIGHT" ]; then
    die "入力 PNG の解像度を取得できませんでした: $INPUT_PNG"
fi

echo "原画アイコン: $INPUT_PNG (${WIDTH}x${HEIGHT})"

if [ "$WIDTH" -ne "$HEIGHT" ]; then
    echo "警告: 原画が正方形ではありません (${WIDTH}x${HEIGHT})。リサイズ時に縦横比が変わる可能性があります。" >&2
fi

if [ "$WIDTH" -lt 1024 ] || [ "$HEIGHT" -lt 1024 ]; then
    echo "注意: 原画解像度が 1024px 未満のため、icon_512x512@2x.png (1024x1024) への拡大時にわずかな画質劣化が生じる可能性があります。" >&2
fi

TMP_DIR="$(mktemp -d "${TMPDIR:-/tmp}/astroframe-icon-XXXXXX")"
cleanup() {
    rm -rf "$TMP_DIR"
}
trap cleanup EXIT

ICONSET_DIR="$TMP_DIR/AppIcon.iconset"
mkdir -p "$ICONSET_DIR"

generate_size() {
    local filename="$1"
    local px="$2"
    if ! sips -s format png -z "$px" "$px" "$INPUT_PNG" --out "$ICONSET_DIR/$filename" >/dev/null; then
        die "アイコンサイズの生成に失敗しました: $filename (${px}x${px})"
    fi
}

echo "iconset を生成中 (16〜1024px)..."
generate_size "icon_16x16.png" 16
generate_size "icon_16x16@2x.png" 32
generate_size "icon_32x32.png" 32
generate_size "icon_32x32@2x.png" 64
generate_size "icon_128x128.png" 128
generate_size "icon_128x128@2x.png" 256
generate_size "icon_256x256.png" 256
generate_size "icon_256x256@2x.png" 512
generate_size "icon_512x512.png" 512
generate_size "icon_512x512@2x.png" 1024

OUTPUT_DIR="$(dirname "$OUTPUT_ICNS")"
mkdir -p "$OUTPUT_DIR"

echo "icns を生成中: $OUTPUT_ICNS"
if ! iconutil -c icns "$ICONSET_DIR" -o "$OUTPUT_ICNS"; then
    die "iconutil による icns 生成に失敗しました: $OUTPUT_ICNS"
fi

if [ ! -s "$OUTPUT_ICNS" ]; then
    die "生成された icns ファイルが空、または存在しません: $OUTPUT_ICNS"
fi

echo "完了: $OUTPUT_ICNS"

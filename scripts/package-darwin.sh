#!/usr/bin/env bash
set -euo pipefail

# End-to-end macOS packaging script for Cirrus:
#   1. Publish Cirrus.DarwinBridge (.NET NativeAOT + DotSwift -> lib/swift/CirrusCore)
#   2. Archive Cirrus.app with xcodebuild
#   3. Export/extract signed Cirrus.app and verify bundle integrity & signature
#   4. Package Cirrus-<version>-<build>-<arch>.dmg with /Applications symlink and SHA-256 checksum

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

BRIDGE_CSPROJ="$REPO_ROOT/src/darwin/Cirrus.DarwinBridge/Cirrus.DarwinBridge.csproj"
CORE_PKG_DIR="$REPO_ROOT/lib/swift/CirrusCore"
XCODE_PROJECT="$REPO_ROOT/src/darwin/Cirrus/Cirrus.xcodeproj"
XCODE_SCHEME="Cirrus"
BASE_XCCONFIG="$REPO_ROOT/src/darwin/Cirrus/Config/Base.xcconfig"
DEFAULT_EXPORT_PLIST="$REPO_ROOT/src/darwin/Cirrus/Config/ExportOptions.plist"

CONFIGURATION="Release"
HOST_ARCH="$(uname -m)"
if [[ "$HOST_ARCH" == "arm64" ]]; then
    RID="osx-arm64"
    XCODE_ARCH="arm64"
else
    RID="osx-x64"
    XCODE_ARCH="x86_64"
fi

OUTPUT_DIR="$REPO_ROOT/publish"
EXPORT_METHOD="archive" # archive | adhoc | mac-application | developer-id
SKIP_DOTNET=0
SKIP_ARCHIVE=0
CLEAN=0
DMG_NAME=""

usage() {
    cat <<EOF
Usage: $(basename "$0") [options]

Options:
  -c, --configuration <Release|Debug>          Build configuration (default: Release)
  -r, --rid <osx-arm64|osx-x64>                .NET RuntimeIdentifier (default: $RID)
  -o, --output-dir <path>                      Output directory (default: publish/)
      --export-method <archive|adhoc|mac-application|developer-id>
                                               How to sign/obtain Cirrus.app from .xcarchive
                                               (default: archive; use adhoc for private testing
                                               without Developer ID, or developer-id for release)
      --dmg-name <filename>                    Custom DMG filename (default: Cirrus-<version>-<build>-<arch>.dmg)
      --skip-dotnet                            Skip .NET NativeAOT + DotSwift build
      --skip-archive                           Skip xcodebuild archive (reuse existing .xcarchive)
      --clean                                  Remove previous archive/export/dmg artifacts first
  -h, --help                                   Show this help message
EOF
}

log() {
    printf '\n\033[1;34m==>\033[0m %s\n' "$*"
}

warn() {
    printf '\033[1;33m[warn]\033[0m %s\n' "$*" >&2
}

die() {
    printf '\033[1;31m[error]\033[0m %s\n' "$*" >&2
    exit 1
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        -c|--configuration)
            CONFIGURATION="${2:-}"
            shift 2
            ;;
        -r|--rid)
            RID="${2:-}"
            case "$RID" in
                osx-arm64) XCODE_ARCH="arm64" ;;
                osx-x64)   XCODE_ARCH="x86_64" ;;
                *) die "Unsupported RID '$RID'. Expected osx-arm64 or osx-x64." ;;
            esac
            shift 2
            ;;
        -o|--output-dir)
            OUTPUT_DIR="${2:-}"
            shift 2
            ;;
        --export-method)
            EXPORT_METHOD="${2:-}"
            case "$EXPORT_METHOD" in
                archive|adhoc|mac-application|developer-id) ;;
                *) die "Unsupported export method '$EXPORT_METHOD'. Expected archive, adhoc, mac-application, or developer-id." ;;
            esac
            shift 2
            ;;
        --dmg-name)
            DMG_NAME="${2:-}"
            shift 2
            ;;
        --skip-dotnet)
            SKIP_DOTNET=1
            shift
            ;;
        --skip-archive)
            SKIP_ARCHIVE=1
            shift
            ;;
        --clean)
            CLEAN=1
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            die "Unknown option: $1 (use --help for usage)"
            ;;
    esac
done

resolve_dotnet() {
    if [[ -n "${DOTNET_BIN:-}" && -x "$DOTNET_BIN" ]]; then
        printf '%s\n' "$DOTNET_BIN"
        return 0
    fi
    if command -v dotnet >/dev/null 2>&1; then
        command -v dotnet
        return 0
    fi
    local candidates=(
        "$HOME/Library/Application Support/dotnetup/dotnet/dotnet"
        "/usr/local/share/dotnet/dotnet"
        "/opt/homebrew/bin/dotnet"
        "$HOME/.dotnet/dotnet"
    )
    local candidate
    for candidate in "${candidates[@]}"; do
        if [[ -x "$candidate" ]]; then
            printf '%s\n' "$candidate"
            return 0
        fi
    done
    return 1
}

read_xcconfig_value() {
    local key="$1"
    local file="$2"
    [[ -f "$file" ]] || return 1
    awk -F'=' -v k="$key" '
        $1 ~ "^[[:space:]]*" k "[[:space:]]*$" {
            val = $2
            gsub(/^[[:space:]]+|[[:space:]]+$/, "", val)
            print val
            exit
        }
    ' "$file"
}

VERSION="$(read_xcconfig_value MARKETING_VERSION "$BASE_XCCONFIG" || true)"
BUILD_NUMBER="$(read_xcconfig_value CURRENT_PROJECT_VERSION "$BASE_XCCONFIG" || true)"
VERSION="${VERSION:-0.0.0}"
BUILD_NUMBER="${BUILD_NUMBER:-1}"

if [[ -z "$DMG_NAME" ]]; then
    DMG_NAME="Cirrus-${VERSION}-${BUILD_NUMBER}-${XCODE_ARCH}.dmg"
fi

ARCHIVE_PATH="$OUTPUT_DIR/Cirrus.xcarchive"
EXPORT_DIR="$OUTPUT_DIR/export"
APP_PATH="$EXPORT_DIR/Cirrus.app"
STAGE_DIR="$OUTPUT_DIR/.dmg-stage"
DMG_PATH="$OUTPUT_DIR/$DMG_NAME"
CHECKSUM_PATH="${DMG_PATH}.sha256"

cleanup() {
    rm -rf "$STAGE_DIR"
}
trap cleanup EXIT

mkdir -p "$OUTPUT_DIR"

if [[ "$CLEAN" -eq 1 ]]; then
    log "Cleaning previous packaging artifacts in $OUTPUT_DIR"
    rm -rf "$ARCHIVE_PATH" "$EXPORT_DIR" "$STAGE_DIR" "$DMG_PATH" "$CHECKSUM_PATH"
fi

log "Packaging Cirrus v${VERSION} (${BUILD_NUMBER}) | Config: ${CONFIGURATION} | RID: ${RID} | Export: ${EXPORT_METHOD}"

# ---------------------------------------------------------------------------
# Step 1: Build .NET NativeAOT bridge & regenerate lib/swift/CirrusCore
# ---------------------------------------------------------------------------
if [[ "$SKIP_DOTNET" -eq 0 ]]; then
    DOTNET_CMD="$(resolve_dotnet)" || die "Could not find 'dotnet'. Install .NET SDK or set DOTNET_BIN."
    log "Step 1/4: Publishing .NET NativeAOT bridge via DotSwift ($("$DOTNET_CMD" --version))"
    "$DOTNET_CMD" publish "$BRIDGE_CSPROJ" \
        -c "$CONFIGURATION" \
        -r "$RID" \
        --self-contained \
        -p:_DotSwiftInAutoPublish=true

    [[ -f "$CORE_PKG_DIR/Package.swift" ]] || die "DotSwift did not produce $CORE_PKG_DIR/Package.swift"
    [[ -d "$CORE_PKG_DIR/Frameworks/CCirrusCore.xcframework" ]] || die "Missing CCirrusCore.xcframework after DotSwift publish"
else
    log "Step 1/4: Skipping .NET build (--skip-dotnet)"
    [[ -d "$CORE_PKG_DIR/Frameworks/CCirrusCore.xcframework" ]] || die "Missing $CORE_PKG_DIR/Frameworks/CCirrusCore.xcframework; run without --skip-dotnet."
fi

# ---------------------------------------------------------------------------
# Step 2: Archive macOS app with xcodebuild
# ---------------------------------------------------------------------------
if [[ "$SKIP_ARCHIVE" -eq 0 ]]; then
    log "Step 2/4: Archiving Cirrus.app with xcodebuild"
    rm -rf "$ARCHIVE_PATH"
    ARCHIVE_ARGS=(
        -project "$XCODE_PROJECT"
        -scheme "$XCODE_SCHEME"
        -configuration "$CONFIGURATION"
        -destination "generic/platform=macOS"
        "ARCHS=$XCODE_ARCH"
        ONLY_ACTIVE_ARCH=NO
        -archivePath "$ARCHIVE_PATH"
    )
    if [[ "$EXPORT_METHOD" == "adhoc" ]]; then
        # Ad-hoc builds must disable Hardened Runtime so Library Validation does not
        # reject embedded frameworks that have no Apple Developer Team ID.
        ARCHIVE_ARGS+=(
            CODE_SIGN_STYLE=Manual
            CODE_SIGN_IDENTITY=-
            DEVELOPMENT_TEAM=
            ENABLE_HARDENED_RUNTIME=NO
        )
    fi
    xcodebuild archive "${ARCHIVE_ARGS[@]}"
else
    log "Step 2/4: Skipping xcodebuild archive (--skip-archive)"
    [[ -d "$ARCHIVE_PATH" ]] || die "Archive not found at $ARCHIVE_PATH; run without --skip-archive."
fi

# ---------------------------------------------------------------------------
# Step 3: Export / extract signed Cirrus.app and verify bundle
# ---------------------------------------------------------------------------
log "Step 3/4: Preparing Cirrus.app ($EXPORT_METHOD)"
rm -rf "$EXPORT_DIR"
mkdir -p "$EXPORT_DIR"

if [[ "$EXPORT_METHOD" == "archive" || "$EXPORT_METHOD" == "adhoc" ]]; then
    ARCHIVED_APP="$ARCHIVE_PATH/Products/Applications/Cirrus.app"
    [[ -d "$ARCHIVED_APP" ]] || die "Expected archived app at $ARCHIVED_APP"
    # Use ditto to preserve framework symlinks, libminiaudio.dylib symlink, and code signature xattrs.
    ditto "$ARCHIVED_APP" "$APP_PATH"
else
    TEMP_EXPORT_PLIST="$STAGE_DIR/ExportOptions.plist"
    mkdir -p "$STAGE_DIR"
    if [[ "$EXPORT_METHOD" == "mac-application" && -f "$DEFAULT_EXPORT_PLIST" ]]; then
        cp "$DEFAULT_EXPORT_PLIST" "$TEMP_EXPORT_PLIST"
    else
        cat > "$TEMP_EXPORT_PLIST" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>method</key>
	<string>${EXPORT_METHOD}</string>
	<key>signingStyle</key>
	<string>automatic</string>
</dict>
</plist>
PLIST
    fi

    xcodebuild -exportArchive \
        -archivePath "$ARCHIVE_PATH" \
        -exportOptionsPlist "$TEMP_EXPORT_PLIST" \
        -exportPath "$EXPORT_DIR"
fi

[[ -d "$APP_PATH" ]] || die "Exported app not found at $APP_PATH"

MINIAUDIO_LINK="$APP_PATH/Contents/Frameworks/libminiaudio.dylib"
if [[ ! -L "$MINIAUDIO_LINK" || ! -e "$MINIAUDIO_LINK" ]]; then
    die "Broken or missing SoundFlow symlink: $MINIAUDIO_LINK"
fi

log "Verifying Cirrus.app code signature"
if [[ "$EXPORT_METHOD" == "adhoc" ]]; then
    SIGN_INFO="$(codesign -dvvv "$APP_PATH" 2>&1 || true)"
    if ! printf '%s\n' "$SIGN_INFO" | grep -q '^Signature=adhoc$'; then
        die "Expected an ad-hoc signed app for --export-method adhoc. Re-run without --skip-archive."
    fi
    if printf '%s\n' "$SIGN_INFO" | grep -qE '^CodeDirectory .*flags=.*\(runtime\)'; then
        die "Ad-hoc build unexpectedly has Hardened Runtime enabled, which breaks loading embedded frameworks. Re-run without --skip-archive."
    fi

    # Ensure embedded frameworks are also ad-hoc signed with no personal Team ID.
    RESIGNED_FRAMEWORK=0
    for fw in "$APP_PATH/Contents/Frameworks/"*.framework; do
        [[ -d "$fw" ]] || continue
        FW_SIGN_INFO="$(codesign -dvvv "$fw" 2>&1 || true)"
        if ! printf '%s\n' "$FW_SIGN_INFO" | grep -q '^Signature=adhoc$'; then
            log "Re-signing embedded framework with ad-hoc signature: $(basename "$fw")"
            codesign --force --sign - "$fw"
            RESIGNED_FRAMEWORK=1
        fi
    done
    if [[ "$RESIGNED_FRAMEWORK" -eq 1 ]]; then
        codesign --force --preserve-metadata=entitlements --sign - "$APP_PATH"
    fi
fi
codesign --verify --deep --strict --verbose=2 "$APP_PATH"

# ---------------------------------------------------------------------------
# Step 4: Create compressed DMG with /Applications drop link
# ---------------------------------------------------------------------------
log "Step 4/4: Creating DMG ($DMG_PATH)"
rm -rf "$STAGE_DIR" "$DMG_PATH" "$CHECKSUM_PATH"
mkdir -p "$STAGE_DIR"

# Preserve symlinks and extended attributes inside Cirrus.app.
ditto "$APP_PATH" "$STAGE_DIR/Cirrus.app"
find "$STAGE_DIR" -name '.DS_Store' -delete

if command -v create-dmg >/dev/null 2>&1; then
    create-dmg \
        --volname "Cirrus" \
        --window-pos 200 120 \
        --window-size 600 400 \
        --icon-size 100 \
        --icon "Cirrus.app" 150 190 \
        --hide-extension "Cirrus.app" \
        --app-drop-link 450 190 \
        --no-internet-enable \
        "$DMG_PATH" \
        "$STAGE_DIR"
else
    ln -s /Applications "$STAGE_DIR/Applications"
    hdiutil create \
        -volname "Cirrus" \
        -srcfolder "$STAGE_DIR" \
        -ov \
        -format UDZO \
        -imagekey zlib-level=9 \
        "$DMG_PATH"
fi

(cd "$(dirname "$DMG_PATH")" && shasum -a 256 "$(basename "$DMG_PATH")" > "$(basename "$CHECKSUM_PATH")")

DMG_SIZE="$(du -h "$DMG_PATH" | awk '{print $1}')"
SHA256="$(awk '{print $1}' "$CHECKSUM_PATH")"

log "Packaging succeeded!"
cat <<EOF
  App:      $APP_PATH
  Archive:  $ARCHIVE_PATH
  DMG:      $DMG_PATH ($DMG_SIZE)
  SHA-256:  $SHA256
EOF
if [[ "$EXPORT_METHOD" == "adhoc" ]]; then
    cat <<EOF

Note: This is an ad-hoc signed (unnotarized) build for private testing.
Recipients should drag Cirrus.app to /Applications and run once:
  xattr -dr com.apple.quarantine /Applications/Cirrus.app
EOF
fi

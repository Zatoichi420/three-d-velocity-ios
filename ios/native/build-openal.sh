#!/bin/bash
# Builds OpenAL Soft 1.25.2 (LGPL, https://github.com/kcat/openal-soft) as shared libraries wrapped as
# frameworks for the iPhone and the iOS simulator, into ios/ThreeDVelocity.iOS/native/<sdk>/OpenAL.framework.
# Needs CMake and Xcode 27.3 (the plain Xcode.app). Run from anywhere: ios/native/build-openal.sh
set -euo pipefail
export DEVELOPER_DIR="${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}"
HERE="$(cd "$(dirname "$0")" && pwd)"
OUT="$HERE/../ThreeDVelocity.iOS/native"
WORK="${OPENAL_WORK:-$HERE/work}"
mkdir -p "$WORK"
[ -d "$WORK/src" ] || git clone --depth 1 --branch 1.25.2 https://github.com/kcat/openal-soft.git "$WORK/src"
for SDK in iphoneos iphonesimulator; do
  # HAVE_WFUNCTION_EFFECTS=OFF: Xcode 27's compiler rejects one CoreAudio lambda under that strict warning.
  cmake -S "$WORK/src" -B "$WORK/build-$SDK" -G "Unix Makefiles" \
    -DCMAKE_SYSTEM_NAME=iOS -DCMAKE_OSX_SYSROOT=$SDK -DCMAKE_OSX_ARCHITECTURES=arm64 \
    -DCMAKE_OSX_DEPLOYMENT_TARGET=15.0 -DCMAKE_BUILD_TYPE=Release -DLIBTYPE=SHARED \
    -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_INSTALL=OFF -DALSOFT_TESTS=OFF \
    -DALSOFT_REQUIRE_COREAUDIO=ON -DHAVE_WFUNCTION_EFFECTS=OFF -DCMAKE_CXX_FLAGS=-Wno-function-effects
  cmake --build "$WORK/build-$SDK" -j 8
  F="$OUT/$SDK/OpenAL.framework"
  rm -rf "$F"; mkdir -p "$F"
  cp "$WORK/build-$SDK/libopenal.1.25.2.dylib" "$F/OpenAL"
  install_name_tool -id @rpath/OpenAL.framework/OpenAL "$F/OpenAL"
  PLAT=$([ "$SDK" = iphoneos ] && echo iPhoneOS || echo iPhoneSimulator)
  cat > "$F/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>OpenAL</string>
<key>CFBundleIdentifier</key><string>org.openal-soft.OpenAL</string>
<key>CFBundleName</key><string>OpenAL</string>
<key>CFBundlePackageType</key><string>FMWK</string>
<key>CFBundleShortVersionString</key><string>1.25.2</string>
<key>CFBundleVersion</key><string>1.25.2</string>
<key>CFBundleSupportedPlatforms</key><array><string>$PLAT</string></array>
<key>MinimumOSVersion</key><string>15.0</string>
</dict></plist>
PLIST
done
echo "Built frameworks in $OUT"

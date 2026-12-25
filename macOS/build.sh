#!/bin/bash
# Builds "Password Generator.app" (one app for Apple silicon and Intel Macs) and packs it into a disk image.
#
#   macOS/build.sh <version> <out folder> [more "dotnet publish" options…]
#
# It leaves two things in the out folder:
#   Password Generator.app            the app, signed for this Mac only (no Apple developer certificate)
#   PasswordGenerator_<version>.dmg   the disk image people download
# Needs a Mac with the .NET SDK and Apple's command line tools (lipo, codesign, hdiutil).
set -euo pipefail

if [ $# -lt 2 ]; then
  echo "usage: macOS/build.sh <version> <out folder> [dotnet publish options…]" >&2
  exit 2
fi
version="$1"
mkdir -p "$2"
out="$(cd "$2" && pwd)"
shift 2

here="$(cd "$(dirname "$0")" && pwd)"
project="$here/../common/src/PasswordGenerator.App"
work="$out/mac-work"
app="$out/Password Generator.app"
dmg="$out/PasswordGenerator_$version.dmg"
rm -rf "$work" "$app" "$dmg"
mkdir -p "$work"

# 1. The program, once for each kind of Mac.
for arch in arm64 x64; do
  dotnet publish "$project" -c Release -r "osx-$arch" -p:PwgVersion="$version" ${1+"$@"} -o "$work/$arch"
done

# 2. The app folder macOS expects.
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
# One program file that runs on both kinds of Mac.
lipo -create "$work/arm64/PasswordGenerator" "$work/x64/PasswordGenerator" -output "$app/Contents/MacOS/PasswordGenerator"
chmod 755 "$app/Contents/MacOS/PasswordGenerator"
# The drawing libraries sit next to it. Most already hold both kinds; the others are joined the same way.
for lib in "$work/arm64/"*.dylib; do
  name="$(basename "$lib")"
  if [ "$(lipo -archs "$lib" | wc -w)" -ge 2 ]; then
    cp "$lib" "$app/Contents/MacOS/$name"
  else
    lipo -create "$lib" "$work/x64/$name" -output "$app/Contents/MacOS/$name"
  fi
done
cp "$here/PasswordGenerator.icns" "$app/Contents/Resources/PasswordGenerator.icns"
sed -e "s/__VERSION__/$version/" -e "s/__NUMBERS__/${version%%-*}/" "$here/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"

# 3. Sign it. Without an Apple developer certificate this is a local ("ad hoc") signature: Apple silicon Macs
#    run nothing unsigned, and the signature also lets macOS notice a damaged download.
codesign --force --sign - "$app/Contents/MacOS/"*.dylib
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
lipo -archs "$app/Contents/MacOS/PasswordGenerator"

# 4. The disk image: the app next to a shortcut to Applications, to drag it there.
stage="$work/dmg"
mkdir -p "$stage"
ditto "$app" "$stage/Password Generator.app"
ln -s /Applications "$stage/Applications"
# hdiutil works out the image's size from the disk space the folder takes. A copy made on a Mac's own disk can
# share its space with the original and then counts as almost nothing ("No space left on device"), so the size
# is given here: what the files hold, a fifth more, and 64 MB. The spare room costs nothing once compressed.
bytes="$(find "$stage" -type f -exec stat -f %z {} + | awk '{ sum += $1 } END { print sum + 0 }')"
size=$(( bytes / 1048576 * 12 / 10 + 64 ))
made=""
for attempt in 1 2 3 4 5 6; do
  # "Resource busy" now and then on build machines; a second try works. First as HFS+, which every macOS
  # opens; if this Mac cannot make that, in the format it chooses itself.
  if [ "$attempt" -le 3 ]; then format="-fs HFS+"; else format=""; fi
  # shellcheck disable=SC2086
  if hdiutil create -volname "Password Generator" -srcfolder "$stage" -size "${size}m" $format -format UDZO -ov "$dmg"; then
    made=yes
    break
  fi
  sleep 5
done
[ -n "$made" ] || { echo "The disk image could not be made." >&2; exit 1; }
hdiutil verify "$dmg"
rm -rf "$work"
echo "Built $app"
echo "Built $dmg"

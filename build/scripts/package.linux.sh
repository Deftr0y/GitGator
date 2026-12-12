#!/usr/bin/env bash
# Build a framework-dependent GitGator Debian package without changing the host.
set -euo pipefail
umask 022
cd "$(dirname "$0")/../.."
version=$(tr -d '\r\n' < VERSION)
if [[ ! $version =~ ^[0-9]+(\.[0-9]+){2}$ ]]; then
    echo "Invalid VERSION" >&2
    exit 1
fi

case "${RUNTIME:-$(uname -m)}" in
    x86_64|linux-x64) runtime=linux-x64; arch=amd64 ;;
    aarch64|linux-arm64) runtime=linux-arm64; arch=arm64 ;;
    *) echo "Set RUNTIME to linux-x64 or linux-arm64" >&2; exit 1 ;;
esac

stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
root=$stage/package
app=$root/opt/gitgator
id=io.github.Deftr0y.GitGator
output="build/gitgator_${version}_${arch}.deb"

dotnet publish src/GitGator.csproj -m:1 -c Release -r "$runtime" --self-contained false \
    -p:DisableAOT=true -p:DebugType=None -o "$app"

find "$app" -type f -exec chmod 0644 {} +
chmod 0755 "$app/GitGator"
install -d "$root/DEBIAN" "$root/usr/bin"
ln -s /opt/gitgator/GitGator "$root/usr/bin/GitGator"
install -Dm644 "packaging/linux/$id.desktop" "$root/usr/share/applications/$id.desktop"
install -Dm644 packaging/linux/gitgator.png "$root/usr/share/icons/hicolor/512x512/apps/$id.png"
install -Dm644 branding/gitgator.svg "$root/usr/share/icons/hicolor/scalable/apps/$id.svg"
install -Dm644 LICENSE "$root/usr/share/doc/gitgator/copyright"

cat > "$root/DEBIAN/control" <<EOF
Package: gitgator
Version: $version
Architecture: $arch
Section: devel
Priority: optional
Maintainer: GitGator contributors
Installed-Size: $(du -sk "$root" | cut -f1)
Depends: git (>= 1:2.25.1), dotnet-runtime-10.0, libx11-6, libice6, libsm6, libfontconfig1, xdg-utils, util-linux
Description: GitGator graphical Git client
EOF

dpkg-deb --root-owner-group -Zgzip --build "$root" "$stage/result.deb"
mv "$stage/result.deb" "$output"
echo "Packaged $output"

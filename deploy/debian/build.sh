#!/bin/sh
# Builds the Debian package (ADR-0035) from the program that deploy/package.mjs left in artifacts/program:
#   deploy/debian/build.sh <version> <linux-x64|linux-arm64>
# Runs on any system with dpkg-deb; the package for ARM64 can be built on x64.
set -eu

version=${1:-}
platform=${2:-}
case "$platform" in
    linux-x64) architecture=amd64 ;;
    linux-arm64) architecture=arm64 ;;
    *) version= ;;
esac
if ! printf '%s' "$version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'; then
    echo "Usage: deploy/debian/build.sh <version, for example 1.2.3> <linux-x64|linux-arm64>" >&2
    exit 2
fi

source=$(cd "$(dirname "$0")" && pwd)
repository=$(cd "$source/../.." && pwd)
program=$repository/artifacts/program/$platform
output=$repository/artifacts/packages
if ! grep -q "\"AgFieldHub.Host/$version\"" "$program/AgFieldHub.Host.deps.json" 2>/dev/null; then
    echo "Build the program first: node deploy/package.mjs $version $platform" >&2
    exit 1
fi

# In a folder of this system: folders of other systems, such as Windows, do not keep access rights.
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT
chmod 755 "$root"

mkdir -p "$root/DEBIAN" "$root/usr/bin" "$root/usr/lib/systemd/system" "$root/usr/share/doc/agfieldhub" "$root/etc/agfieldhub"
cp -r "$program" "$root/usr/lib/agfieldhub"
# Only a trial in the program's folder leaves these behind.
rm -rf "$root/usr/lib/agfieldhub/data" "$root/usr/lib/agfieldhub/agfieldhub.json"
find "$root/usr" -type d -exec chmod 755 {} +
find "$root/usr" -type f -exec chmod 644 {} +
chmod 755 "$root/usr/lib/agfieldhub/AgFieldHub.Host" "$root/usr/lib/agfieldhub/createdump"
ln -s /etc/agfieldhub/agfieldhub.json "$root/usr/lib/agfieldhub/agfieldhub.json"
install -m 755 "$source/agfieldhub" "$root/usr/bin/agfieldhub"
install -m 644 "$source/agfieldhub.service" "$root/usr/lib/systemd/system/agfieldhub.service"
install -m 644 "$repository/LICENSE" "$root/usr/share/doc/agfieldhub/copyright"

# Debian sorts "1.0.0~beta" before "1.0.0", but "1.0.0-beta" after it.
debian_version=$(printf '%s' "$version" | sed 's/-/~/')
for script in preinst postinst prerm postrm; do
    sed "s/@VERSION@/$debian_version/g" "$source/$script" > "$root/DEBIAN/$script"
    chmod 755 "$root/DEBIAN/$script"
done
size=$(du -sk "$root/usr" | cut -f1)
sed -e "s/@VERSION@/$debian_version/" -e "s/@ARCHITECTURE@/$architecture/" -e "s/@SIZE@/$size/" "$source/control" > "$root/DEBIAN/control"

mkdir -p "$output"
package=$output/agfieldhub_${version}_$architecture.deb
# xz, as Debian could not read the zstd that Ubuntu uses by default until version 12.
dpkg-deb --root-owner-group -Zxz --build "$root" "$package" > /dev/null
echo "Written: $package"

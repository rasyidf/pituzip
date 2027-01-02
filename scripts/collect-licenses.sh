#!/bin/sh
# Copies the licence texts of everything that ships in the app.
# Usage: scripts/collect-licenses.sh <target folder> <macos|linux|win32>
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
target=$1
platform=$2
project=$root/src/PituZip.App/PituZip.App.csproj

mkdir -p "$target"
packages=$(dotnet msbuild "$project" -getProperty:NuGetPackageRoot | tr -d '\r' | tr '\134' '/')
cp "$root/LICENSE.md" "$target/PituZip.txt"
cp "$root/NOTICE.md" "$target/PituZip-notice.txt"
cp "$root"/packaging/licenses/*.txt "$target/"
dotnet_root=$(dotnet msbuild "$project" -getProperty:NetCoreRoot | tr -d '\r' | tr '\134' '/')
cp "$dotnet_root/LICENSE.txt" "$target/dotnet-LICENSE.txt"
cp "$dotnet_root/ThirdPartyNotices.txt" "$target/dotnet-ThirdPartyNotices.txt"

ids="skiasharp.nativeassets.$platform harfbuzzsharp.nativeassets.$platform communitytoolkit.mvvm system.io.hashing"
# What the encryption module brings. AgeSharp, SSH.NET and ZstdSharp have no licence file; theirs are in packaging/licenses.
ids="$ids agesharp bouncycastle.cryptography microsoft.extensions.dependencyinjection.abstractions"
ids="$ids microsoft.extensions.logging.abstractions"
[ "$platform" != win32 ] || ids="$ids avalonia.angle.windows.natives"
list=$(dotnet list "$project" package --include-transitive | tr -d '\r')
for id in $ids; do
  version=$(printf '%s\n' "$list" | awk -v id="$id" 'tolower($2) == id { print $NF }')
  [ -n "$version" ] || { echo "error: package $id not found" >&2; exit 1; }
  for file in "$packages$id/$version"/*[Ll][Ii][Cc][Ee][Nn][SsCc][Ee]* "$packages$id/$version"/*[Nn]otices* "$packages$id/$version"/*NOTICES*; do
    [ ! -f "$file" ] || cp "$file" "$target/$id-$(basename "$file")"
  done
done

#!/bin/sh
# Tests and packages the app on this Mac, and adds the disk image to the draft release of the current version.
# The workflow makes the draft with the files for the other systems. Run this on the tagged commit.
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"

[ "$(uname -s)-$(uname -m)" = Darwin-arm64 ] || { echo "error: run this on a Mac with Apple silicon" >&2; exit 1; }
tag=v$(dotnet msbuild src/PituZip.App/PituZip.App.csproj -getProperty:Version)
name=PituZip-macos-arm64.dmg

# The file has to be made from exactly the code of the tag.
[ -z "$(git status --porcelain)" ] || { echo "error: there are changes that are not committed" >&2; exit 1; }
[ "$(git rev-parse -q --verify "refs/tags/$tag^{commit}")" = "$(git rev-parse HEAD)" ] ||
  { echo "error: check out the tag $tag first" >&2; exit 1; }
[ "$(gh release view "$tag" --json isDraft -q .isDraft)" = true ] ||
  { echo "error: $tag has no draft release. Wait for the workflow, or it is published already" >&2; exit 1; }

scripts/build-engine.sh
scripts/fetch-sfx.sh
dotnet test
scripts/package-macos.sh

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
gh release download "$tag" --pattern SHA256SUMS --dir "$work"
# A second run replaces the line of the first.
{
  grep -v "  $name\$" "$work/SHA256SUMS" || true
  (cd dist && shasum -a 256 "$name")
} | sort -k 2 > "$work/sums"
mv "$work/sums" "$work/SHA256SUMS"
gh release upload "$tag" "dist/$name" "$work/SHA256SUMS" --clobber

echo "added $name to the draft of $tag. To publish it: gh release edit $tag --draft=false --latest"

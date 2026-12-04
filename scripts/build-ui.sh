#!/bin/sh
# Builds the Fides sign-in screens (WI-0031) into a static site: the F#
# engine published to .NET WebAssembly, Limen's kernel and Forma's CSS from
# the exact packages echelon-current pins, and the Fides brand compiled by
# Forma's own brand compiler. Each package tarball must match the SHA-256 in
# .conditor/authority/resolved-release-set.json, or the build stops.
#
# Needs the .NET 10 SDK with the wasm-tools workload, Node 18+ and npm.
# The site has no fides-ui.json: each deployment serves its own beside it.
set -eu
root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
out="${1:-$root/dist/ui}"
authority="$root/.conditor/authority/resolved-release-set.json"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# The version and tarball digest the Registry authority records for a system.
pinned() {
  node -e '
    const set = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8"));
    const c = set.components.find((x) => x.systemId === process.argv[2]);
    const a = c && c.artifacts.find((x) => x.purpose === "package");
    if (!a) { console.error("no package pin for " + process.argv[2]); process.exit(1); }
    console.log(c.version + " " + a.sha256);
  ' "$authority" "$1"
}

# Packs one npm package at its pinned version and refuses a different digest.
fetch() {
  system="$1"; package="$2"
  set -- $(pinned "$system")
  version="$1"; expected="$2"
  (cd "$work" && npm pack --silent "$package@$version" >/dev/null)
  tarball="$work/$(printf '%s' "$package" | sed 's#^@##; s#/#-#')-$version.tgz"
  actual="$(sha256sum "$tarball" | cut -d' ' -f1)"
  if [ "$actual" != "$expected" ]; then
    echo "$package $version: SHA-256 $actual is not the pinned $expected" >&2
    exit 1
  fi
  mkdir -p "$work/$system"
  tar xzf "$tarball" -C "$work/$system"
  echo "$package $version verified against the Registry authority" >&2
}

fetch limen @echelon-foundry/limen
fetch forma @echelon-foundry/design-system

rm -rf "$out"
mkdir -p "$out/vendor/limen" "$out/vendor/forma" "$out/brands"
cp -R "$work/limen/package/dist/." "$out/vendor/limen/"
cp "$work/forma/package/dist/all.css" "$out/vendor/forma/all.css"
cp "$work/forma/package/LICENSE" "$out/vendor/forma/LICENSE"
cp "$work/limen/package/LICENSE" "$out/vendor/limen/LICENSE"

# The brand, compiled and contrast-checked by Forma's own compiler.
mkdir -p "$work/brand"
cp "$root/ui/fides.brand.json" "$work/brand/"
dotnet run --project "$work/forma/package/tools/BrandCompiler/BrandCompiler.fsproj" -- "$work/brand" "$out/brands" >&2

dotnet publish "$root/src/Fides.UI.Wasm/Fides.UI.Wasm.csproj" -c Release -o "$work/wasm" >&2
cp -R "$work/wasm/wwwroot/_framework" "$out/_framework"

for file in index.html app.js fides.css fides-mark.svg routes.json; do
  cp "$root/ui/$file" "$out/$file"
done
echo "$out"

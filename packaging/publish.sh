#!/usr/bin/env bash
# Builds the framework-dependent Linux release: bash packaging/publish.sh [outdir]
# The default outdir is <repo>/dist/ekekei. Works from any current directory.
set -euo pipefail

repo=$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")/.." && pwd)
out=${1:-$repo/dist/ekekei}
mkdir -p "$out"
out=$(cd "$out" && pwd)

if [ "$out" = "/" ] || [ "$out" = "${HOME:-}" ]; then echo "refusing to empty $out" >&2; exit 2; fi
# Only empty a folder that is already empty or that an earlier run of this script published (marked by .ekekei-release).
if [ ! -e "$out/.ekekei-release" ] && [ -n "$(find "$out" -mindepth 1 -maxdepth 1 -print -quit)" ]; then
    echo "refusing to empty $out: not an ekekei release folder" >&2
    exit 2
fi
find "$out" -mindepth 1 -maxdepth 1 -exec rm -rf {} +

# No RuntimeIdentifier and no --self-contained on purpose (NU1101 offline on Fedora's SDK when a RID is set); the user
# installs the .NET 10 runtime.
dotnet publish "$repo/src/EkEkEi/EkEkEi.csproj" -c Release -o "$out" -p:NuGetAudit=false --disable-build-servers

# The host only probes the current RID's native folder, so keep the Linux ones only.
if [ -d "$out/runtimes" ]; then
    for rt in "$out"/runtimes/*/; do
        [ -d "$rt" ] || continue
        rt=${rt%/}
        case "${rt##*/}" in
            linux-*) ;;
            *) rm -rf "$rt" ;;
        esac
    done
fi

chmod +x "$out/ekekei" "$out/install-desktop.sh"
: > "$out/.ekekei-release"
echo "published $out"

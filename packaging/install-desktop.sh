#!/usr/bin/env bash
# Adds (or with --uninstall removes) a per-user menu entry for the release folder this script lives in. No root needed.
set -euo pipefail

dir=$(cd "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")" && pwd)
target="${XDG_DATA_HOME:-$HOME/.local/share}/applications/ekekei.desktop"

case "${1:-}" in
    --uninstall)
        rm -f "$target"
        echo "removed $target"
        exit 0
        ;;
    "")
        mkdir -p "${target%/*}"
        # Exec takes the folder inside a quoted argument (Desktop Entry spec): escape \ " ` $ with a backslash, then
        # double %. Icon takes the raw path. Quoted patterns and replacements keep every character literal.
        b='\' q='"' t='`' d='$' p='%'
        exec_dir="${dir//"$b"/"$b$b"}"
        exec_dir="${exec_dir//"$q"/"$b$q"}"
        exec_dir="${exec_dir//"$t"/"$b$t"}"
        exec_dir="${exec_dir//"$d"/"$b$d"}"
        exec_dir="${exec_dir//"$p"/"$p$p"}"
        while IFS= read -r line || [ -n "$line" ]; do
            # The quoted replacement keeps a '&' in the folder name literal (bash 5.2 patsub_replacement).
            line="${line//@APPDIR_EXEC@/"$exec_dir"}"
            printf '%s\n' "${line//@APPDIR@/"$dir"}"
        done < "$dir/ekekei.desktop.in" > "$target"
        echo "$target"
        ;;
    *)
        echo "usage: bash install-desktop.sh [--uninstall]" >&2
        exit 2
        ;;
esac

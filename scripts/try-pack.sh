#!/bin/sh
#
# AppleCat, an accessible IRC client for Linux
# Copyright (C) 2026 Jeremiah Ticket
#
# This program is free software: you can redistribute it and/or modify it under
# the terms of the GNU General Public License as published by the Free Software
# Foundation, either version 3 of the License, or (at your option) any later
# version.
#
# This program is distributed in the hope that it will be useful, but WITHOUT ANY
# WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
# PARTICULAR PURPOSE. See the GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License along with
# this program. If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Unpacks what scripts/pack.sh made, in a folder of its own, looks whether all of it is where a
# package has it, and asks each program for its version. Opens no window.
set -eu
cd "$(dirname "$0")/.."

wrong() { echo "try-pack: $1" >&2; exit 1; }

# The system packages are directories, ready to be put in the package manager.
# Only check the files, so that cross builds can use this too.
if [ "${1:-}" = --system ]; then
    for name in applecat applecat-cli; do
        folder=artifacts/$name/usr/lib/$name
        [ -s "$folder/SQLitePCLRaw.provider.e_sqlite3.dll" ] || wrong "$name has no SQLite provider"
        bundled=$(find "$folder" -name libe_sqlite3.so)
        [ -z "$bundled" ] || wrong "$name should use the system's SQLite"
    done
    exit 0
fi

place=$(mktemp -d)
trap 'rm -rf "$place"' EXIT
for file in artifacts/release/*.tar.gz; do
    tar -xzf "$file" -C "$place"
    folder=$place/$(basename "$file" .tar.gz)
    [ "$(ls -A "$folder")" = usr ] || wrong "$file has more than the folder usr"
    case $(basename "$file") in
        applecat-cli-*) name=applecat-cli; files= ;;
        *) name=applecat
           id=io.github.applecat.AppleCat
           files="applications/$id.desktop mime/packages/$id.xml metainfo/$id.metainfo.xml
                  icons/hicolor/128x128/apps/$id.png icons/hicolor/256x256/apps/$id.png
                  icons/hicolor/scalable/apps/$id.svg icons/hicolor/symbolic/apps/$id-symbolic.svg" ;;
    esac
    for its in "doc/$name/README.md" "doc/$name/CHANGELOG.md" "licenses/$name/" "man/man1/$name.1" \
        "bash-completion/completions/$name" "fish/vendor_completions.d/$name.fish" "zsh/site-functions/_$name" $files; do
        [ -r "$folder/usr/share/$its" ] || wrong "usr/share/$its isn't in $file"
    done
    others=$(find "$folder" ! -type l ! -perm -o+r)
    [ -z "$others" ] || wrong "Only the owner can read $others"
    "$folder/usr/bin/$name" --version
    # The command that starts either is in both for Linux, and finds the one that is there.
    case $file in *-macos-*) ;; *) "$folder/usr/bin/applecat" --version >/dev/null || wrong "usr/bin/applecat in $file doesn't start" ;; esac
    rm -r "$folder"
done

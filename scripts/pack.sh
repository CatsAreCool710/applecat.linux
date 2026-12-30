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
# Makes what people download, in artifacts/release: a .tar.gz of each program for this kind of
# processor, with .NET in it. Its files are where a package has them, from usr on, so those who make
# one only install what is in it. Installs and starts nothing.
#
#   scripts/pack.sh [--system] [PROGRAM...]    applecat, applecat-cli, or both
#
# With --system, for those who make packages, there are only folders, artifacts/applecat and
# artifacts/applecat-cli. The programs in them use the system's .NET and SQLite, and
# "dotnet restore --locked-mode" has to be run before.
set -eu
cd "$(dirname "$0")/.."

kind=download
if [ "${1:-}" = --system ]; then
    kind=system
    shift
fi
[ $# -gt 0 ] || set -- applecat applecat-cli

processor=${APPLECAT_PROCESSOR:-$(uname -m)}
case $processor in
    x86_64) runtime=linux-x64 ;;
    aarch64) runtime=linux-arm64 ;;
    *) echo "There are no downloads for $processor." >&2; exit 1 ;;
esac

export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo"
version=${APPLECAT_VERSION:-$(scripts/version.sh)}
mkdir -p artifacts/release

for name in "$@"; do
    case $name in
        applecat) project=src/AppleCat.Gtk ;;
        applecat-cli) project=src/AppleCat.Terminal ;;
        *) echo "There is no program $name." >&2; exit 1 ;;
    esac

    folder=artifacts/$name
    [ $kind = system ] || folder=artifacts/$name-$version-linux-$processor
    rm -rf "${folder:?}"
    program=$folder/usr/lib/$name
    mkdir -p "$program" "$folder/usr/bin" "$folder/usr/share/doc/$name" "$folder/usr/share/licenses"
    if [ $kind = system ]; then
        # shellcheck disable=SC2086 # Several options.
        dotnet publish "$project" --configuration Release --no-restore -p:AppleCatSystemSqlite=programs --output "$program" "-p:Version=$version" -p:DebugType=none $quiet
    else
        # Everything is compared with the lock files first. The other ones are for .NET itself.
        dotnet restore "$project" --locked-mode -verbosity:quiet
        # shellcheck disable=SC2086 # Several options.
        dotnet publish "$project" --configuration Release --runtime "$runtime" --self-contained --output "$program" \
            "-p:Version=$version" -p:DebugType=none -p:NuGetLockFilePath=obj/linux.lock.json $quiet
        # Only for tracing .NET itself, with a library that hardly anyone has.
        rm -f "$program/libcoreclrtraceptprovider.so"
        rm -f "$program/libclrgc.so" "$program/libclrgcexp.so" "$program/libmscordaccore.so" "$program/libmscordbi.so" "$program/createdump"
    fi

    # The libraries' own documentation is for those who write programs with them.
    rm -f "$program"/*.xml
    ln -s "../lib/$name/$name" "$folder/usr/bin/$name"
    ln -s "../../lib/$name/Licenses" "$folder/usr/share/licenses/$name"
    cp README.md CHANGELOG.md "$folder/usr/share/doc/$name/"
    share=$folder/usr/share
    mkdir -p "$share/man/man1" "$share/bash-completion/completions" "$share/fish/vendor_completions.d" "$share/zsh/site-functions"
    cp "packaging/$name.1" "$share/man/man1/"
    cp "packaging/$name.bash" "$share/bash-completion/completions/$name"
    cp "packaging/$name.fish" "$share/fish/vendor_completions.d/"
    cp "packaging/_$name" "$share/zsh/site-functions/"
    if [ "$name" = applecat ]; then
        id=io.github.applecat.AppleCat
        mkdir -p "$folder/usr/share/applications" "$folder/usr/share/mime/packages"
        cp "packaging/$id.desktop" "$folder/usr/share/applications/"
        cp "packaging/$id.xml" "$folder/usr/share/mime/packages/"
        mkdir -p "$folder/usr/share/metainfo"
        cp "packaging/$id.metainfo.xml" "$folder/usr/share/metainfo/"
        for icon in packaging/icons/*.png; do
            size=$(basename "$icon" .png)
            mkdir -p "$folder/usr/share/icons/hicolor/${size}x$size/apps"
            cp "$icon" "$folder/usr/share/icons/hicolor/${size}x$size/apps/$id.png"
        done
        icons=$folder/usr/share/icons/hicolor
        mkdir -p "$icons/scalable/apps" "$icons/symbolic/apps"
        cp packaging/icons/applecat.svg "$icons/scalable/apps/$id.svg"
        cp packaging/icons/applecat-symbolic.svg "$icons/symbolic/apps/$id-symbolic.svg"
    fi

    # Everyone can use it, whatever the rights are that this was started with.
    find "$folder" -type d -exec chmod 755 {} +
    find "$folder" -type f -exec chmod 644 {} +
    chmod 755 "$program/$name"

    if [ $kind = download ]; then
        sh scripts/check-download.sh "$program"
        tar -C artifacts --sort=name --owner=0 --group=0 --numeric-owner "--mtime=@$(git log -1 --format=%ct)" \
            -czf "artifacts/release/$name-$version-linux-$processor.tar.gz" "$(basename "$folder")"
        rm -r "${folder:?}"
    fi
done
[ $kind = system ] || ls -l artifacts/release

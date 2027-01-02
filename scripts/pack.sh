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
# On a Mac, it makes the terminal version for the Mac, which has no desktop version here.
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

system=linux
[ "$(uname -s)" != Darwin ] || system=macos
processor=${APPLECAT_PROCESSOR:-$(uname -m)}
case $system-$processor in
    linux-x86_64) runtime=linux-x64 ;;
    linux-aarch64) runtime=linux-arm64 ;;
    macos-arm64) runtime=osx-arm64; set -- applecat-cli ;;
    *) echo "There are no downloads for $processor." >&2; exit 1 ;;
esac

export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo"
version=${APPLECAT_VERSION:-$(scripts/version.sh)}
mkdir -p artifacts/release

# What's new, by development build when this is one and git can tell.
news=
case $version in
    *-dev.*)
        if git rev-parse --quiet --verify HEAD >/dev/null 2>&1; then
            news=$PWD/artifacts/news.md
            python3 scripts/release.py news "$version" >"$news"
        fi
        ;;
esac

for name in "$@"; do
    case $name in
        applecat) project=src/AppleCat.Gtk ;;
        applecat-cli) project=src/AppleCat.Terminal ;;
        *) echo "There is no program $name." >&2; exit 1 ;;
    esac

    folder=artifacts/$name
    [ $kind = system ] || folder=artifacts/$name-$version-$system-$processor
    rm -rf "${folder:?}"
    program=$folder/usr/lib/$name
    mkdir -p "$program" "$folder/usr/bin" "$folder/usr/share/doc/$name" "$folder/usr/share/licenses"
    if [ $kind = system ]; then
        # shellcheck disable=SC2086 # Several options.
        dotnet publish "$project" --configuration Release --no-restore -p:AppleCatSystemSqlite=programs --output "$program" "-p:Version=$version" ${news:+"-p:AppleCatNews=$news"} -p:DebugType=none $quiet
    else
        # Everything is compared with the lock files first. For one kind of processor, .NET is taken in
        # addition, which those files don't have, so this needs others, and the libraries are compared again.
        dotnet restore "$project" --locked-mode -verbosity:quiet
        dotnet restore "$project" --runtime "$runtime" -p:SelfContained=true -p:NuGetLockFilePath=obj/linux.lock.json \
            -p:RestoreLockedMode=false -verbosity:quiet
        python3 scripts/packages.py applecat.core/src/AppleCat.Core src/AppleCat.Forms src/AppleCat.Linux "$project"
        # ContinuousIntegrationBuild leaves out the folder that it is built in, so that anyone who builds the same
        # source gets the same files.
        # shellcheck disable=SC2086 # Several options.
        dotnet publish "$project" --configuration Release --no-restore --runtime "$runtime" --self-contained \
            --output "$program" "-p:Version=$version" ${news:+"-p:AppleCatNews=$news"} \
            -p:DebugType=none -p:ContinuousIntegrationBuild=true $quiet
        # Only for tracing .NET itself, with a library that hardly anyone has.
        rm -f "$program/libcoreclrtraceptprovider.so"
        rm -f "$program/libclrgc.so" "$program/libclrgcexp.so" "$program/libmscordaccore.so" "$program/libmscordbi.so" "$program/createdump" \
            "$program/libclrgc.dylib" "$program/libclrgcexp.dylib" "$program/libmscordaccore.dylib" "$program/libmscordbi.dylib"
    fi

    # The libraries' own documentation is for those who write programs with them.
    rm -f "$program"/*.xml
    [ "$name" = applecat ] || ln -s "../lib/$name/$name" "$folder/usr/bin/$name"
    # Starts whichever of the two fits. Both have it, and packages have it in one of its own.
    [ $system = macos ] || cp packaging/applecat.sh "$folder/usr/bin/applecat"
    ln -s "../../lib/$name/Licenses" "$folder/usr/share/licenses/$name"
    cp README.md CHANGELOG.md "$folder/usr/share/doc/$name/"
    share=$folder/usr/share
    mkdir -p "$share/man/man1" "$share/bash-completion/completions" "$share/fish/vendor_completions.d" "$share/zsh/site-functions"
    if [ $system = macos ]; then
        # The Mac has other folders, and its app is another program.
        sed -e '/^The desktop and terminal versions share/d' -e 's|^\.I ~/\.local/share/applecat$|.I ~/Library/Application Support/applecat-cli|' \
            -e 's|^\.I ~/Documents/AppleCat logs$|.I ~/AppleCat logs|' -e "s|^The usual folder for text logs, .*|The usual folder for text logs.|" \
            -e '/^\.B XDG_DATA_HOME$/,/^If this is/d' -e '/^\.B BROWSER$/,/^Helps/d' -e '/^\.SH SEE ALSO$/,$d' "packaging/$name.1" \
            | sed -e '/^\.TP$/{' -e '$!N' -e '/^\.TP\n\.TP$/D' -e '}' >"$share/man/man1/$name.1"
    else
        cp "packaging/$name.1" "$share/man/man1/"
    fi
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
    [ $system = macos ] || chmod 755 "$folder/usr/bin/applecat"

    if [ $kind = download ]; then
        sh scripts/check-download.sh "$program"
        # The tar of a Mac can't sort. GNU tar is there under another name, when it is there.
        gnu=tar
        [ $system = linux ] || gnu=$(command -v gtar) || { echo "pack: this needs GNU tar, which is gnu-tar in Homebrew" >&2; exit 1; }
        "$gnu" -C artifacts --sort=name --owner=0 --group=0 --numeric-owner "--mtime=@$(git log -1 --format=%ct)" \
            -czf "artifacts/release/$name-$version-$system-$processor.tar.gz" "$(basename "$folder")"
        rm -r "${folder:?}"
    fi
done
rm -f artifacts/news.md
[ $kind = system ] || ls -l artifacts/release

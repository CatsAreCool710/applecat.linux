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
# Run the history cases of the core twice, in separate processes.
set -eu
cd "$(dirname "$0")/.."
targets=$PWD/packaging/SystemSqlite.targets
cd applecat.core
project=tests/AppleCat.Core.Tests
export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
dotnet restore "$project" --locked-mode

set --
for fixture in Agreed Audit Audited Backup Chosen ClosedHistory Connected \
    Export Finding Fish Gap HistoryMaintenance Keeping KeptCommand \
    LogImport LogList Missed Model NewChat Outside Place \
    Routing Saving Scrollback SearchWords Store ThirdAudit WindowCommand; do
    set -- "$@" -class "AppleCat.Core.Tests.${fixture}Tests"
done

for kind in bundled tests; do
    dotnet build "$project" --no-restore --configuration Release ${jobs:+"-maxcpucount:$jobs"} -p:UseSharedCompilation=false \
        "-p:CustomAfterMicrosoftCommonTargets=$targets" "-p:AppleCatSystemSqlite=$kind"
    dotnet "$project/bin/Release/net11.0/AppleCat.Core.Tests.dll" "$@"
done

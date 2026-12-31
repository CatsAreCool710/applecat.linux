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

complete -c applecat -l connect -s c -x -d 'Connect to a network or address'
complete -c applecat -l join -x -d 'Join a channel there'
complete -c applecat -l nick -s n -x -d 'Use this nick for now'
complete -c applecat -l command -x -d 'Run a command after the start'
complete -c applecat -l no-connect -d 'Do not connect automatically'
complete -c applecat -l no-scripts -d 'Do not load scripts and plugins'
complete -c applecat -l temp -d 'Start with new settings and delete them on closing'
complete -c applecat -l data -x -a '(__fish_complete_directories)' -d 'Use a different data folder'
complete -c applecat -l take-over -d 'Close the running copy and continue here'
complete -c applecat -l quiet -d 'Start minimized or in the background'
complete -c applecat -l background -d 'Start minimized or in the background'
complete -c applecat -l do-not-disturb -d 'Turn Do not disturb on or off'
complete -c applecat -l quit -d 'Close the running copy'
complete -c applecat -l help -s h -d 'Show the options and quit'
complete -c applecat -l version -s v -d 'Show the version and quit'

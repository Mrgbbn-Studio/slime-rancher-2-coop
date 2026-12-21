#!/bin/bash
set -eu
wine=/srv/sr2host/runtime/wine-10.0-amd64/bin/wine
steam='/var/lib/sr2host/wine/drive_c/Program Files (x86)/Steam/steam.exe'
if [ "${1:-run}" = stop ]; then
    exec "$wine" "$steam" -shutdown
fi
"$wine" "$steam"
exec /srv/sr2host/runtime/wine-10.0-amd64/bin/wineserver -w

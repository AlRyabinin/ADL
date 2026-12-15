#!/usr/bin/env bash
# Обёртка для отдельного окна терминала: оставляет окно открытым после выхода ADL.
set -u

/opt/adl/run-adl-server.sh "$@"
status=$?
printf '\nADL Server завершил работу (код %s).\n' "$status"
if [[ -t 0 ]]; then
    read -r -p "Нажми Enter, чтобы закрыть это окно... " _ || true
fi
exit "$status"

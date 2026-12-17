#!/usr/bin/env bash
# Открывает отдельное окно терминала с интерактивным ADL Server.
set -Eeuo pipefail

readonly APP_DIR="/opt/adl"
readonly SERVER_SCRIPT="${APP_DIR}/run-adl-server.sh"

[[ "$EUID" -ne 0 ]] || { echo "Не запускай терминал ADL от root." >&2; exit 1; }
[[ -x "$SERVER_SCRIPT" ]] || { echo "Не найден ${SERVER_SCRIPT}. Сначала установи ADL Server." >&2; exit 1; }

# После завершения сервера оставляем окно открытым, чтобы показать результат и ошибки.
SESSION_COMMAND='"$1" "$@"; status=$?; printf "\nADL Server завершил работу (код %s).\n" "$status"; read -r -p "Нажми Enter, чтобы закрыть это окно... " _; exit "$status"'

if command -v ptyxis >/dev/null 2>&1; then
    exec ptyxis --new-window --title="ADL Server" --working-directory="$APP_DIR" -- bash -c "$SESSION_COMMAND" _ "$SERVER_SCRIPT"
elif command -v gnome-terminal >/dev/null 2>&1; then
    exec gnome-terminal --title="ADL Server" --working-directory="$APP_DIR" -- bash -c "$SESSION_COMMAND" _ "$SERVER_SCRIPT"
elif command -v kgx >/dev/null 2>&1; then
    exec kgx --command bash -c "$SESSION_COMMAND" _ "$SERVER_SCRIPT"
elif command -v x-terminal-emulator >/dev/null 2>&1; then
    exec x-terminal-emulator -e bash -c "$SESSION_COMMAND" _ "$SERVER_SCRIPT"
else
    echo "Не найден совместимый терминал. Установи Ptyxis или GNOME Terminal." >&2
    exit 1
fi

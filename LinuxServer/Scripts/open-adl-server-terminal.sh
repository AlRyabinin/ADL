#!/usr/bin/env bash
# Открывает отдельное окно терминала с интерактивным ADL Server.
set -Eeuo pipefail

readonly APP_DIR="/opt/adl"
readonly SESSION_SCRIPT="${APP_DIR}/run-adl-server-session.sh"

[[ "$EUID" -ne 0 ]] || { echo "Не запускай терминал ADL от root." >&2; exit 1; }
[[ -x "$SESSION_SCRIPT" ]] || { echo "Не найден ${SESSION_SCRIPT}. Сначала установи ADL Server." >&2; exit 1; }

if command -v ptyxis >/dev/null 2>&1; then
    exec ptyxis --new-window --title="ADL Server" --working-directory="$APP_DIR" -- "$SESSION_SCRIPT"
elif command -v gnome-terminal >/dev/null 2>&1; then
    exec gnome-terminal --title="ADL Server" --working-directory="$APP_DIR" -- "$SESSION_SCRIPT"
elif command -v kgx >/dev/null 2>&1; then
    exec kgx --command "$SESSION_SCRIPT"
elif command -v x-terminal-emulator >/dev/null 2>&1; then
    exec x-terminal-emulator -e "$SESSION_SCRIPT"
else
    echo "Не найден совместимый терминал. Установи Ptyxis или GNOME Terminal." >&2
    exit 1
fi

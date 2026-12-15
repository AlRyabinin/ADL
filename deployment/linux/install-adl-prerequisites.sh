#!/usr/bin/env bash
# Первоначальная подготовка Ubuntu Desktop 26.04 LTS для ADL Server.
# Устанавливает MySQL 8.4, ограничивает его сетевое прослушивание localhost,
# создаёт новую БД и отдельного пользователя ADL, подготавливает каталоги данных.
# Не устанавливает Ubuntu, ADL Server, .NET или не настраивает firewall.

set -Eeuo pipefail

readonly SCRIPT_NAME="$(basename "$0")"
readonly MYSQL_CONFIG_DIR="/etc/mysql/mysql.conf.d"
readonly MYSQL_ADL_CONFIG="${MYSQL_CONFIG_DIR}/99-adl-local-only.cnf"
readonly ADL_APP_DIR="/opt/adl"
readonly ADL_DATA_DIR="/var/lib/adl"
readonly ADL_SERVICE_USER="adl"

TEMP_CLIENT_CNF=""

log() {
    printf '\n[%s] %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*"
}

fail() {
    printf '\nОШИБКА: %s\n' "$*" >&2
    exit 1
}

cleanup() {
    if [[ -n "$TEMP_CLIENT_CNF" && -f "$TEMP_CLIENT_CNF" ]]; then
        shred -u "$TEMP_CLIENT_CNF" 2>/dev/null || rm -f "$TEMP_CLIENT_CNF"
    fi
}
trap cleanup EXIT

on_error() {
    local exit_code=$?
    printf '\nСкрипт прерван (код %s, строка %s).\n' "$exit_code" "${BASH_LINENO[0]:-unknown}" >&2
    exit "$exit_code"
}
trap on_error ERR

require_root() {
    [[ "$EUID" -eq 0 ]] || fail "Запусти скрипт командой: sudo bash ${SCRIPT_NAME}"
}

check_platform() {
    [[ -r /etc/os-release ]] || fail "Не найден /etc/os-release. Поддерживается Ubuntu 26.04 LTS."
    # shellcheck disable=SC1091
    source /etc/os-release

    [[ "${ID:-}" == "ubuntu" ]] || fail "Обнаружена ОС '${PRETTY_NAME:-unknown}'. Скрипт предназначен для Ubuntu 26.04 LTS."
    [[ "${VERSION_ID:-}" == "26.04" ]] || fail "Обнаружена Ubuntu ${VERSION_ID:-unknown}. Этот вариант скрипта рассчитан на Ubuntu 26.04 LTS."

    local architecture
    architecture="$(dpkg --print-architecture)"
    [[ "$architecture" == "amd64" ]] || fail "Обнаружена архитектура ${architecture}; этот установочный сценарий рассчитан на amd64 (x86_64)."
}

validate_identifier() {
    local value="$1"
    local label="$2"
    local max_length="$3"
    [[ "$value" =~ ^[A-Za-z][A-Za-z0-9_]*$ ]] || fail "$label может содержать латинские буквы, цифры и _, начинаться должен с буквы."
    (( ${#value} <= max_length )) || fail "$label: максимальная длина ${max_length} символов."
}

prompt_database_settings() {
    local default_db="adl_server_db"
    local default_user="adl_server_user"
    local first_password=""
    local second_password=""

    printf '\nПараметры новой базы данных MySQL.\n'
    printf 'База и пользователь будут созданы с указанными именами.\n'

    read -r -p "Имя базы данных [${default_db}]: " DB_NAME
    DB_NAME="${DB_NAME:-$default_db}"
    validate_identifier "$DB_NAME" "Имя базы данных" 64

    read -r -p "Имя пользователя MySQL [${default_user}]: " DB_USER
    DB_USER="${DB_USER:-$default_user}"
    validate_identifier "$DB_USER" "Имя пользователя" 32

    while true; do
        read -r -s -p "Пароль пользователя MySQL (20–128 символов): " first_password
        printf '\n'
        read -r -s -p "Повтори пароль: " second_password
        printf '\n'

        [[ "$first_password" == "$second_password" ]] || {
            printf 'Пароли не совпадают. Повтори ввод.\n'
            continue
        }

        # Ограниченный набор символов позволяет безопасно использовать пароль
        # в SQL-литерале и временном option-файле клиента без экранирования.
        [[ "$first_password" =~ ^[A-Za-z0-9._!@%+=:,?-]{20,128}$ ]] || {
            printf 'Допустимы 20–128 символов: латинские буквы, цифры и . _ ! @ %% + = : , ? -\n'
            continue
        }
        [[ "$first_password" =~ [A-Z] && "$first_password" =~ [a-z] && "$first_password" =~ [0-9] ]] || {
            printf 'Пароль должен содержать заглавную и строчную буквы, а также цифру.\n'
            continue
        }
        break
    done

    DB_PASSWORD="$first_password"
    unset first_password second_password
}

confirm_plan() {
    printf '\nБудут выполнены следующие действия:\n'
    printf '  • обновление пакетов Ubuntu;\n'
    printf '  • установка MySQL Server из репозитория Ubuntu;\n'
    printf '  • настройка MySQL только на 127.0.0.1:3306;\n'
    printf '  • отключение MySQL X Plugin;\n'
    printf '  • создание базы %s;\n' "$DB_NAME"
    printf '  • создание пользователя %s@127.0.0.1;\n' "$DB_USER"
    printf '  • подготовка каталогов %s и %s.\n' "$ADL_APP_DIR" "$ADL_DATA_DIR"
    printf '\nСкрипт не удаляет существующие базы и пользователей.\n'

    local answer
    read -r -p "Продолжить? [y/N]: " answer
    [[ "$answer" =~ ^[YyДд]$ ]] || fail "Отменено пользователем."
}

install_packages() {
    log "Обновление списка пакетов"
    apt-get update

    log "Установка обновлений Ubuntu"
    DEBIAN_FRONTEND=noninteractive apt-get full-upgrade -y

    log "Установка MySQL Server и клиента"
    DEBIAN_FRONTEND=noninteractive apt-get install -y mysql-server mysql-client python3

    local mysql_version
    mysql_version="$(mysql --version 2>&1)"
    printf '%s\n' "$mysql_version"
    grep -Eq '8\.4\.' <<<"$mysql_version" || fail "Установленная версия MySQL не относится к ветке 8.4: ${mysql_version}"
}

configure_mysql_network() {
    log "Настройка MySQL на локальное TCP-подключение"
    install -d -m 0755 "$MYSQL_CONFIG_DIR"

    if [[ -e "$MYSQL_ADL_CONFIG" ]]; then
        cp -a "$MYSQL_ADL_CONFIG" "${MYSQL_ADL_CONFIG}.bak.$(date +%Y%m%d%H%M%S)"
    fi

    cat > "$MYSQL_ADL_CONFIG" <<'MYSQLCONF'
# ADL Server: MySQL доступен только локальным приложениям этого компьютера.
[mysqld]
bind-address = 127.0.0.1
mysqlx = OFF
MYSQLCONF
    chmod 0644 "$MYSQL_ADL_CONFIG"

    systemctl enable mysql
    systemctl restart mysql
    systemctl is-active --quiet mysql || fail "Служба MySQL не запустилась. Проверь: sudo journalctl -u mysql -n 100 --no-pager"

    local server_version
    server_version="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT VERSION();")"
    [[ "$server_version" == 8.4.* ]] || fail "Сервер MySQL запущен с неожиданной версией: ${server_version}; требуется ветка 8.4.x."

    local bind_address
    bind_address="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT @@bind_address;")"
    [[ "$bind_address" == "127.0.0.1" ]] || fail "MySQL слушает не только localhost (bind_address=${bind_address})."

    local mysqlx_state
    mysqlx_state="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT PLUGIN_STATUS FROM INFORMATION_SCHEMA.PLUGINS WHERE PLUGIN_NAME='mysqlx';" || true)"
    if [[ "$mysqlx_state" == "ACTIVE" ]]; then
        fail "MySQL X Plugin остался активен. Проверь конфигурацию ${MYSQL_ADL_CONFIG}."
    fi
}

create_adl_linux_user_and_directories() {
    log "Подготовка системного пользователя и каталогов ADL"

    if ! id "$ADL_SERVICE_USER" >/dev/null 2>&1; then
        useradd --system \
            --user-group \
            --home-dir "$ADL_DATA_DIR" \
            --no-create-home \
            --shell /usr/sbin/nologin \
            "$ADL_SERVICE_USER"
    fi

    install -d -o root -g root -m 0755 "$ADL_APP_DIR"
    # Каталог данных и все его подкаталоги должны быть доступны службе adl:
    # AdlDataPaths создаёт Database при запуске приложения.
    install -d -o "$ADL_SERVICE_USER" -g "$ADL_SERVICE_USER" -m 0750 "$ADL_DATA_DIR"

    for directory in Configuration Database Network Logs Backups; do
        install -d -o "$ADL_SERVICE_USER" -g "$ADL_SERVICE_USER" -m 0750 "${ADL_DATA_DIR}/${directory}"
    done
}

write_adl_database_settings() {
    log "Сохранение настроек подключения для ADL Server"

    local settings_file="${ADL_DATA_DIR}/Configuration/database-settings.json"
    [[ ! -e "$settings_file" ]] || fail "Файл настроек уже существует: ${settings_file}. Скрипт не будет перезаписывать его."

    # Пароль передаётся Python через stdin, а не аргументом командной строки.
    printf '%s' "$DB_PASSWORD" | python3 -c '
import grp
import json
import os
import pwd
import sys

path, database, user = sys.argv[1:4]
password = sys.stdin.read()
connection = (
    "Server=127.0.0.1;Port=3306;"
    f"Database={database};User ID={user};Password={password};GuidFormat=None;"
)
settings = {
    "Database": {
        "Provider": "MySQL",
        "ApplyMigrationsOnStartup": True
    },
    "ConnectionStrings": {
        "Adl": connection
    }
}
with open(path, "x", encoding="utf-8") as stream:
    json.dump(settings, stream, ensure_ascii=False, indent=2)
    stream.write("\n")
service_user = pwd.getpwnam("adl")
service_group = grp.getgrnam("adl")
os.chown(path, service_user.pw_uid, service_group.gr_gid)
os.chmod(path, 0o640)
' "$settings_file" "$DB_NAME" "$DB_USER"
}

create_database_and_user() {
    log "Проверка отсутствия одноимённых БД и пользователя"

    local db_exists user_exists
    db_exists="$(mysql --protocol=socket --user=root --batch --skip-column-names -e \
        "SELECT COUNT(*) FROM INFORMATION_SCHEMA.SCHEMATA WHERE SCHEMA_NAME='${DB_NAME}';")"
    user_exists="$(mysql --protocol=socket --user=root --batch --skip-column-names -e \
        "SELECT COUNT(*) FROM mysql.user WHERE User='${DB_USER}' AND Host='127.0.0.1';")"

    [[ "$db_exists" == "0" ]] || fail "База '${DB_NAME}' уже существует. Скрипт не изменяет существующие базы."
    [[ "$user_exists" == "0" ]] || fail "Пользователь '${DB_USER}'@'127.0.0.1' уже существует. Скрипт не изменяет существующих пользователей."

    log "Создание новой базы и отдельного пользователя ADL"
    mysql --protocol=socket --user=root <<SQL
CREATE DATABASE \`${DB_NAME}\`
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_unicode_ci;

CREATE USER '${DB_USER}'@'127.0.0.1'
    IDENTIFIED BY '${DB_PASSWORD}';

GRANT ALL PRIVILEGES
    ON \`${DB_NAME}\`.*
    TO '${DB_USER}'@'127.0.0.1';
SQL
}

verify_application_connection() {
    log "Проверка TCP-подключения от имени пользователя ADL"

    TEMP_CLIENT_CNF="$(mktemp /tmp/adl-mysql-client.XXXXXX.cnf)"
    chmod 0600 "$TEMP_CLIENT_CNF"
    cat > "$TEMP_CLIENT_CNF" <<CNF
[client]
user=${DB_USER}
password=${DB_PASSWORD}
host=127.0.0.1
port=3306
protocol=tcp
CNF

    local result
    result="$(mysql --defaults-extra-file="$TEMP_CLIENT_CNF" --batch --skip-column-names \
        --execute="SELECT CONCAT(VERSION(), '|', DATABASE(), '|', CURRENT_USER());" "$DB_NAME")"

    [[ "$result" == *"|${DB_NAME}|${DB_USER}@127.0.0.1" ]] || fail "Проверка подключения MySQL вернула неожиданный результат: ${result}"

    printf 'Подключение успешно: %s\n' "$result"

    shred -u "$TEMP_CLIENT_CNF" 2>/dev/null || rm -f "$TEMP_CLIENT_CNF"
    TEMP_CLIENT_CNF=""
    unset DB_PASSWORD
}

print_summary() {
    log "Подготовка завершена"
    printf '\nMySQL:\n'
    printf '  Версия:       %s\n' "$(mysql --version)"
    printf '  Адрес:        127.0.0.1\n'
    printf '  Порт:         3306\n'
    printf '  База данных:  %s\n' "$DB_NAME"
    printf '  Пользователь: %s@127.0.0.1\n' "$DB_USER"
    printf '\nКаталоги ADL:\n'
    printf '  Приложение:   %s\n' "$ADL_APP_DIR"
    printf '  Данные:       %s\n' "$ADL_DATA_DIR"
    printf '  Конфигурация: %s/Configuration\n' "$ADL_DATA_DIR"
    printf '  Сеть:         %s/Network\n' "$ADL_DATA_DIR"
    printf '  Логи:         %s/Logs\n' "$ADL_DATA_DIR"
    printf '  Резервные:    %s/Backups\n' "$ADL_DATA_DIR"

    printf '\nПароль сохранён в файле настроек ADL с правами 0640 (владелец adl). Дополнительно сохрани его в менеджере паролей.\n'
    printf 'Настройки подключения сохранены: %s/Configuration/database-settings.json\n' "$ADL_DATA_DIR"
    printf 'Файл доступен только системному пользователю adl и администраторам.\n'
    printf '\nПроверь прослушивание портов командой:\n'
    printf '  sudo ss -lntp | grep -E ":3306|:33060"\n'

    if [[ -f /var/run/reboot-required ]]; then
        printf '\nВНИМАНИЕ: Ubuntu сообщает о необходимости перезагрузки. Выполни: sudo reboot\n'
    fi
}

main() {
    require_root
    check_platform
    prompt_database_settings
    confirm_plan
    install_packages
    configure_mysql_network
    create_adl_linux_user_and_directories
    create_database_and_user
    write_adl_database_settings
    verify_application_connection
    print_summary
}

main "$@"

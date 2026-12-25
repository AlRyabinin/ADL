#!/usr/bin/env bash
# Первоначальная подготовка Ubuntu Desktop 26.04 LTS для интерактивного ADL Server.
# Устанавливает MySQL 8.4, ограничивает MySQL адресом 127.0.0.1,
# создаёт БД и пользователя MySQL, подготавливает данные для текущего пользователя Ubuntu.
# Сам ADL Server системной службой не устанавливается и не запускается.

set -Eeuo pipefail

readonly SCRIPT_NAME="$(basename "$0")"
readonly MYSQL_CONFIG_DIR="/etc/mysql/mysql.conf.d"
readonly MYSQL_ADL_CONFIG="${MYSQL_CONFIG_DIR}/99-adl-local-only.cnf"
readonly ADL_APP_DIR="/opt/adl"
readonly ADL_DATA_DIR="/var/lib/adl"

INSTALL_USER=""
INSTALL_GROUP=""
INSTALL_USER_ARG=""
CONFIG_FILE=""
NON_INTERACTIVE="false"
REPAIR_MYSQL="false"
DB_NAME=""
DB_USER=""
DB_PASSWORD=""
TEMP_CLIENT_CNF=""
DATABASE_ALREADY_EXISTS="false"

while [[ $# -gt 0 ]]; do
    case "$1" in
        --install-user)
            [[ $# -ge 2 ]] || { echo "Не задан пользователь после --install-user." >&2; exit 2; }
            INSTALL_USER_ARG="$2"
            shift 2
            ;;
        --config-file)
            [[ $# -ge 2 ]] || { echo "Не задан файл конфигурации после --config-file." >&2; exit 2; }
            CONFIG_FILE="$2"
            shift 2
            ;;
        --non-interactive|--yes)
            NON_INTERACTIVE="true"
            shift
            ;;
        --repair-mysql)
            REPAIR_MYSQL="true"
            NON_INTERACTIVE="true"
            shift
            ;;
        -h|--help)
            cat <<'HELP'
Использование:
  sudo bash install-adl-prerequisites.sh
  (интерактивный режим)

  root-helper:
    install-adl-prerequisites.sh --install-user USER --config-file FILE --non-interactive
    install-adl-prerequisites.sh --install-user USER --repair-mysql

Параметры --config-file и --install-user предназначены для графического установщика.
Параметр --repair-mysql исправляет настройку создания функций/триггеров без выдачи SUPER.
HELP
            exit 0
            ;;
        *)
            echo "Неизвестный параметр: $1" >&2
            exit 2
            ;;
    esac
done

log() { printf '\n[%s] %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*"; }
fail() { printf '\nОШИБКА: %s\n' "$*" >&2; exit 1; }

cleanup() {
    if [[ -n "$TEMP_CLIENT_CNF" && -f "$TEMP_CLIENT_CNF" ]]; then
        shred -u "$TEMP_CLIENT_CNF" 2>/dev/null || rm -f "$TEMP_CLIENT_CNF"
    fi
    unset DB_PASSWORD 2>/dev/null || true
}
trap cleanup EXIT

on_error() {
    local exit_code=$?
    printf '\nСкрипт прерван (код %s, строка %s).\n' "$exit_code" "${BASH_LINENO[0]:-unknown}" >&2
    exit "$exit_code"
}
trap on_error ERR

require_root_and_user() {
    [[ "$EUID" -eq 0 ]] || fail "Скрипт должен выполняться с правами администратора."

    if [[ -n "$INSTALL_USER_ARG" ]]; then
        INSTALL_USER="$INSTALL_USER_ARG"
    elif [[ -n "${SUDO_USER:-}" && "$SUDO_USER" != "root" ]]; then
        INSTALL_USER="$SUDO_USER"
    else
        fail "Не удалось определить обычного пользователя Ubuntu. Запусти установщик из пользовательской сессии."
    fi

    id "$INSTALL_USER" >/dev/null 2>&1 || fail "Пользователь Ubuntu '${INSTALL_USER}' не найден."
    INSTALL_GROUP="$(id -gn "$INSTALL_USER")"
    getent group "$INSTALL_GROUP" >/dev/null || fail "Основная группа пользователя '${INSTALL_USER}' не найдена."

    if [[ "$NON_INTERACTIVE" != "true" ]]; then
        [[ -t 0 ]] || fail "Для ручного запуска нужен интерактивный терминал. Используй графический установщик или sudo из терминала."
    fi

    if [[ -n "$CONFIG_FILE" ]]; then
        [[ -f "$CONFIG_FILE" && ! -L "$CONFIG_FILE" ]] || fail "Файл параметров графического установщика не найден."
        [[ "$(stat -c '%u' "$CONFIG_FILE")" == "$(id -u "$INSTALL_USER")" ]] || fail "Файл параметров принадлежит другому пользователю."
        [[ "$(stat -c '%a' "$CONFIG_FILE")" == "600" ]] || fail "Небезопасные права на временный файл параметров."
    elif [[ "$NON_INTERACTIVE" == "true" && "$REPAIR_MYSQL" != "true" ]]; then
        fail "Для неинтерактивного режима требуется --config-file."
    fi
}

check_platform() {
    [[ -r /etc/os-release ]] || fail "Не найден /etc/os-release. Поддерживается Ubuntu 26.04 LTS."
    # shellcheck disable=SC1091
    source /etc/os-release
    [[ "${ID:-}" == "ubuntu" ]] || fail "Обнаружена ОС '${PRETTY_NAME:-unknown}'. Нужна Ubuntu 26.04 LTS."
    [[ "${VERSION_ID:-}" == "26.04" ]] || fail "Обнаружена Ubuntu ${VERSION_ID:-unknown}. Этот скрипт рассчитан на Ubuntu 26.04 LTS."

    local architecture
    architecture="$(dpkg --print-architecture)"
    [[ "$architecture" == "amd64" ]] || fail "Обнаружена архитектура '${architecture}'. Нужна amd64 (x86_64)."
}

check_existing_adl_configuration() {
    local settings_file="${ADL_DATA_DIR}/Configuration/database-settings.json"
    if [[ -e "$settings_file" ]]; then
        fail "Настройки ADL уже существуют: ${settings_file}. Первоначальная установка не будет перезаписывать их."
    fi
}

validate_identifier() {
    local value="$1" label="$2" max_length="$3"
    [[ "$value" =~ ^[A-Za-z][A-Za-z0-9_]*$ ]] || fail "$label может содержать латинские буквы, цифры и _, начинаться должен с буквы."
    (( ${#value} <= max_length )) || fail "$label: максимальная длина ${max_length} символов."
}

is_valid_password() {
    local value="$1"
    [[ "$value" =~ ^[A-Za-z0-9._!@%+=:,?-]{5,128}$ ]] &&
        [[ "$value" =~ [A-Z] && "$value" =~ [a-z] && "$value" =~ [0-9] ]]
}

load_database_settings_from_file() {
    [[ -n "$CONFIG_FILE" ]] || return 1
    python3 -m json.tool "$CONFIG_FILE" >/dev/null || fail "Файл параметров графического установщика содержит некорректный JSON."

    DB_NAME="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1], encoding="utf-8"))["db_name"], end="")' "$CONFIG_FILE")"
    DB_USER="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1], encoding="utf-8"))["db_user"], end="")' "$CONFIG_FILE")"
    DB_PASSWORD="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1], encoding="utf-8"))["db_password"], end="")' "$CONFIG_FILE")"

    validate_identifier "$DB_NAME" "Имя базы данных" 64
    validate_identifier "$DB_USER" "Имя пользователя MySQL" 32
    is_valid_password "$DB_PASSWORD" ||
        fail "Пароль должен содержать 5–128 разрешённых символов, заглавную и строчную буквы и цифру."
}

prompt_database_settings() {
    local default_db="adl_server_db" default_user="adl_server_user"
    local first_password="" second_password="" answer=""

    if [[ -n "$CONFIG_FILE" ]]; then
        load_database_settings_from_file
        printf '\nПараметры получены из графического установщика.\n'
        printf 'Системный пользователь Ubuntu: %s\n' "$INSTALL_USER"
        printf 'База данных: %s\n' "$DB_NAME"
        printf 'Пользователь MySQL: %s\n' "$DB_USER"
        return
    fi

    printf '\nПараметры новой базы данных MySQL.\n'
    printf 'Системный пользователь приложения Ubuntu: %s\n' "$INSTALL_USER"

    read -r -p "Имя базы данных [${default_db}]: " DB_NAME
    DB_NAME="${DB_NAME:-$default_db}"
    validate_identifier "$DB_NAME" "Имя базы данных" 64

    read -r -p "Имя пользователя MySQL [${default_user}]: " DB_USER
    DB_USER="${DB_USER:-$default_user}"
    validate_identifier "$DB_USER" "Имя пользователя MySQL" 32

    while true; do
        read -r -s -p "Пароль MySQL (5–128 символов): " first_password
        printf '\n'
        read -r -s -p "Повтори пароль: " second_password
        printf '\n'

        [[ "$first_password" == "$second_password" ]] || {
            printf 'Пароли не совпадают. Повтори ввод.\n'
            continue
        }

        if ! is_valid_password "$first_password"; then
            printf 'Пароль не соответствует требованиям. Допустимы 5–128 символов, заглавная и строчная буквы, цифра.\n'
            continue
        fi
        break
    done

    DB_PASSWORD="$first_password"
    unset first_password second_password
}

confirm_plan() {
    local answer=""
    printf '\nБудут выполнены следующие действия:\n'
    printf '  • обновление пакетов Ubuntu;\n'
    printf '  • установка MySQL Server, MySQL Client и Python 3;\n'
    printf '  • настройка MySQL только на 127.0.0.1:3306;\n'
    printf '  • отключение MySQL X Plugin;\n'
    printf '  • создание базы %s;\n' "$DB_NAME"
    printf '  • создание пользователя MySQL %s@127.0.0.1;\n' "$DB_USER"
    printf '  • подготовка /opt/adl и /var/lib/adl для пользователя %s.\n' "$INSTALL_USER"
    printf '\nADL Server будет запускаться вручную в терминале пользователя %s, не как systemd-служба.\n' "$INSTALL_USER"
    printf 'MySQL останется системной службой. Существующие базы и пользователи не удаляются.\n'
    if [[ "$NON_INTERACTIVE" == "true" ]]; then
        printf 'Подтверждение получено в графическом установщике.\n'
        return
    fi
    read -r -p "Продолжить? [y/N]: " answer
    [[ "$answer" =~ ^[YyДд]$ ]] || fail "Отменено пользователем."
}

install_packages() {
    log "Обновление списка пакетов"
    apt-get update

    log "Установка обновлений Ubuntu"
    DEBIAN_FRONTEND=noninteractive apt-get full-upgrade -y

    log "Установка MySQL Server, клиента, Python 3 и утилит сетевых возможностей (libcap2-bin)"
    DEBIAN_FRONTEND=noninteractive apt-get install -y mysql-server mysql-client python3 libcap2-bin

    local mysql_version
    mysql_version="$(mysql --version 2>&1)"
    printf '%s\n' "$mysql_version"
    grep -Eq '8\.4\.' <<<"$mysql_version" || fail "Установленная версия клиента MySQL не относится к ветке 8.4: ${mysql_version}"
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
# Разрешает пользователю ADL создавать хранимые функции и триггеры
# без выдачи ему глобальной привилегии SUPER.
log_bin_trust_function_creators = 1
MYSQLCONF
    chmod 0644 "$MYSQL_ADL_CONFIG"

    systemctl enable mysql
    systemctl restart mysql
    systemctl is-active --quiet mysql || fail "MySQL не запустился. Проверь: sudo journalctl -u mysql -n 100 --no-pager"

    local server_version bind_address mysqlx_state
    server_version="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT VERSION();")"
    [[ "$server_version" == 8.4.* ]] || fail "Сервер MySQL имеет версию '${server_version}', требуется 8.4.x."

    bind_address="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT @@bind_address;")"
    [[ "$bind_address" == "127.0.0.1" ]] || fail "MySQL слушает не только localhost: bind_address=${bind_address}."

    mysqlx_state="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT PLUGIN_STATUS FROM INFORMATION_SCHEMA.PLUGINS WHERE PLUGIN_NAME='mysqlx';" || true)"
    [[ "$mysqlx_state" != "ACTIVE" ]] || fail "MySQL X Plugin остался активен. Проверь ${MYSQL_ADL_CONFIG}."

    local trust_state
    trust_state="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT @@GLOBAL.log_bin_trust_function_creators;")"
    [[ "$trust_state" == "1" ]] || fail "MySQL не применил log_bin_trust_function_creators=1. Проверь ${MYSQL_ADL_CONFIG}."
}

repair_mysql_function_creator_setting() {
    log "Исправление настройки MySQL для создания функций и триггеров"

    command -v mysql >/dev/null 2>&1 || fail "Клиент MySQL не найден. Невозможно исправить настройку."
    systemctl is-active --quiet mysql || fail "Служба MySQL не запущена."

    install -d -m 0755 "$MYSQL_CONFIG_DIR"
    if [[ ! -f "$MYSQL_ADL_CONFIG" ]]; then
        cat > "$MYSQL_ADL_CONFIG" <<'MYSQLCONF'
[mysqld]
MYSQLCONF
    fi

    if grep -Eq '^[[:space:]]*log_bin_trust_function_creators[[:space:]]*=' "$MYSQL_ADL_CONFIG"; then
        sed -i -E 's/^[[:space:]]*log_bin_trust_function_creators[[:space:]]*=.*/log_bin_trust_function_creators = 1/' "$MYSQL_ADL_CONFIG"
    else
        printf '\n# ADL: allow schema-scoped routine/trigger creation without SUPER.\nlog_bin_trust_function_creators = 1\n' >> "$MYSQL_ADL_CONFIG"
    fi
    chown root:root "$MYSQL_ADL_CONFIG"
    chmod 0644 "$MYSQL_ADL_CONFIG"

    systemctl restart mysql
    systemctl is-active --quiet mysql || fail "MySQL не запустился после изменения настройки."

    local trust_state
    trust_state="$(mysql --protocol=socket --user=root --batch --skip-column-names -e "SELECT @@GLOBAL.log_bin_trust_function_creators;")"
    [[ "$trust_state" == "1" ]] || fail "MySQL не применил log_bin_trust_function_creators=1. Проверь $MYSQL_ADL_CONFIG."

    printf 'Настройка применена: log_bin_trust_function_creators=1.\n'
}

prepare_adl_directories() {
    log "Подготовка каталогов ADL для пользователя ${INSTALL_USER}"

    install -d -o root -g root -m 0755 "$ADL_APP_DIR"
    install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0750 "$ADL_DATA_DIR"

    local directory
    for directory in Configuration Database Network Logs Backups; do
        install -d -o "$INSTALL_USER" -g "$INSTALL_GROUP" -m 0750 "${ADL_DATA_DIR}/${directory}"
    done
}

create_database_and_user() {
    log "Проверка отсутствия одноимённых БД и пользователя MySQL"

    local db_exists user_exists
    db_exists="$(mysql --protocol=socket --user=root --batch --skip-column-names -e \
        "SELECT COUNT(*) FROM INFORMATION_SCHEMA.SCHEMATA WHERE SCHEMA_NAME='${DB_NAME}';")"
    user_exists="$(mysql --protocol=socket --user=root --batch --skip-column-names -e \
        "SELECT COUNT(*) FROM mysql.user WHERE User='${DB_USER}' AND Host='127.0.0.1';")"

    if [[ "$db_exists" == "1" && "$user_exists" == "1" ]]; then
        # Повтор после частичной установки: ничего не пересоздаём,
        # а ниже проверяем введённый пароль реальным TCP-подключением.
        log "База и пользователь уже существуют. Проверю подключение без изменения существующих объектов."
        DATABASE_ALREADY_EXISTS="true"
        return
    fi

    [[ "$db_exists" == "0" ]] || fail "База '${DB_NAME}' уже существует, но пользователь '${DB_USER}'@'127.0.0.1' отсутствует. Автоматическое изменение существующей БД запрещено."
    [[ "$user_exists" == "0" ]] || fail "Пользователь '${DB_USER}'@'127.0.0.1' уже существует, но база '${DB_NAME}' отсутствует. Автоматическое изменение существующего пользователя запрещено."

    log "Создание новой базы и пользователя MySQL"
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
    log "Проверка TCP-подключения к MySQL от имени ADL"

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

    [[ "$result" == *"|${DB_NAME}|${DB_USER}@127.0.0.1" ]] || fail "Проверка подключения вернула неожиданный результат: ${result}"
    printf 'Подключение успешно: %s\n' "$result"

    shred -u "$TEMP_CLIENT_CNF" 2>/dev/null || rm -f "$TEMP_CLIENT_CNF"
    TEMP_CLIENT_CNF=""
}

write_adl_database_settings() {
    log "Сохранение настроек подключения для ADL Server"

    local settings_file="${ADL_DATA_DIR}/Configuration/database-settings.json"
    [[ ! -e "$settings_file" ]] || fail "Файл настроек уже существует: ${settings_file}. Он не будет перезаписан."

    # Пароль передаётся Python через stdin, не попадает в аргументы процесса.
    # Файл создаётся с правами 0600 сразу, без временного окна с правами 0644.
    printf '%s' "$DB_PASSWORD" | python3 -c '
import grp
import json
import os
import pwd
import sys

path, database, user, owner_name, group_name = sys.argv[1:6]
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
owner = pwd.getpwnam(owner_name)
group = grp.getgrnam(group_name)
fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
try:
    with os.fdopen(fd, "w", encoding="utf-8") as stream:
        json.dump(settings, stream, ensure_ascii=False, indent=2)
        stream.write("\n")
    os.chown(path, owner.pw_uid, group.gr_gid)
    os.chmod(path, 0o600)
except Exception:
    try:
        os.unlink(path)
    except FileNotFoundError:
        pass
    raise
' "$settings_file" "$DB_NAME" "$DB_USER" "$INSTALL_USER" "$INSTALL_GROUP"
}

print_summary() {
    log "Подготовка завершена"
    printf '\nMySQL:\n'
    printf '  Версия:       %s\n' "$(mysql --version)"
    printf '  Адрес:        127.0.0.1\n'
    printf '  Порт:         3306\n'
    printf '  База данных:  %s\n' "$DB_NAME"
    printf '  Пользователь: %s@127.0.0.1\n' "$DB_USER"
    printf '\nПользователь Ubuntu для запуска ADL: %s\n' "$INSTALL_USER"
    printf 'Каталог приложения: %s\n' "$ADL_APP_DIR"
    printf 'Каталог данных:     %s\n' "$ADL_DATA_DIR"
    printf 'Настройки БД:       %s/Configuration/database-settings.json\n' "$ADL_DATA_DIR"
    printf 'Права файла настроек: владелец %s, режим 0600.\n' "$INSTALL_USER"
    printf '\nMySQL работает как системная служба. ADL Server будет запускаться отдельно в терминале.\n'
    printf 'Проверь прослушивание портов: sudo ss -lntp | grep -E ":3306|:33060"\n'

    if [[ -f /var/run/reboot-required ]]; then
        printf '\nВНИМАНИЕ: Ubuntu сообщает о необходимости перезагрузки. Выполни: sudo reboot\n'
    fi
}

main() {
    require_root_and_user
    check_platform

    if [[ "$REPAIR_MYSQL" == "true" ]]; then
        repair_mysql_function_creator_setting
        return
    fi

    check_existing_adl_configuration
    prompt_database_settings
    confirm_plan
    install_packages
    configure_mysql_network
    prepare_adl_directories
    create_database_and_user
    verify_application_connection
    write_adl_database_settings
    unset DB_PASSWORD
    print_summary
}

main "$@"

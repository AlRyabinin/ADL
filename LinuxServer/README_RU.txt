ADL SERVER — КОМПЛЕКТ ДЛЯ UBUNTU

Этот каталог содержит всё необходимое для графической установки и запуска ADL Server на Ubuntu Desktop 26.04 LTS (amd64).

НАЧАЛО РАБОТЫ
1. Соберите публикацию командой publish-linux.ps1 на Windows.
2. Перенесите release/ADL-Linux-x64.zip на флешку.
3. На Ubuntu распакуйте архив через файловый менеджер.
4. Запустите «install-adl» и следуйте подсказкам.

Для установки не требуется вводить команды в терминале. Административное подтверждение выполняется стандартным окном Ubuntu.

СКРИПТЫ
Scripts/install-adl-gui.sh — графический интерфейс установки и обновления.
Scripts/install-adl-gui-root.sh — привилегированный установочный этап через Polkit.
Scripts/install-adl-prerequisites.sh — MySQL и первичная подготовка данных.
Scripts/install-adl-server.sh — установка ADL Server, создание ярлыков.
Scripts/run-adl-server.sh — запуск в текущем терминале.
Scripts/run-adl-server-session.sh — запуск в отдельном окне с удержанием окна после завершения.
Scripts/open-adl-server-terminal.sh — открытие нового окна терминала.

ЗАПУСК
Ярлык рабочего стола: ADL Server.
Команда в терминале: adl-server.
Веб-интерфейс: http://IP-АДРЕС-СЕРВЕРА:5080.

АРХИТЕКТУРА
MySQL — системная служба.
ADL Server — интерактивное приложение в терминале пользователя Ubuntu, не systemd-служба.
Приложение: /opt/adl.
Данные: /var/lib/adl.

ВНИМАНИЕ
Не удаляйте /var/lib/adl и не публикуйте database-settings.json: файл содержит пароль MySQL.

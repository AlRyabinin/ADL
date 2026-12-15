ADL SERVER — LINUX PACKAGE

ОС: Ubuntu Desktop 26.04 LTS, amd64.
Публикация: linux-x64, self-contained.

ПЕРВЫЙ ЗАПУСК
1. Распакуйте ADL-Linux-x64.zip в файловом менеджере Ubuntu.
2. Запустите «install-adl» в корне распакованного каталога.
3. Следуйте графическому мастеру. Команды в терминале вводить не требуется.
4. Для административных действий установщик использует стандартное окно авторизации Ubuntu (Polkit).

ГРАФИЧЕСКИЙ УСТАНОВЩИК
Setup/install-adl-gui.sh — пользовательский интерфейс Zenity.
Setup/install-adl-gui-root.sh — привилегированный этап, запускаемый через pkexec.
Setup/install-adl-prerequisites.sh — подготовка ОС, MySQL и БД.
Setup/install-adl-server.sh — установка файлов приложения и ярлыков запуска.

ЗАПУСК ADL
ADL Server не регистрируется как системная служба.
Запуск из текущего терминала: adl-server
Запуск в отдельном окне: adl-server-window
Остановка: ADL> shutdown или Ctrl+C.

MySQL остаётся системной службой. ADL Server запускается в интерактивной пользовательской сессии GNOME.

ПУТИ
Приложение: /opt/adl
Постоянные данные: /var/lib/adl
Настройки MySQL: /var/lib/adl/Configuration/database-settings.json
Веб-интерфейс: TCP 5080
MySQL: TCP 3306 только на 127.0.0.1

ОБНОВЛЕНИЕ
Повторный запуск графического установщика обнаруживает существующие настройки и предлагает обновить файлы приложения. База MySQL и /var/lib/adl сохраняются.

ПОДРОБНАЯ ИНСТРУКЦИЯ
Setup/INSTALLATION-GUIDE-RU.pdf

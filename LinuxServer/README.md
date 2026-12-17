# ADL — Linux

Каталог содержит установочные и runtime-файлы Linux-версии ADL Server и двух настольных конфигураторов.

## Сборка публикации

Из корня репозитория:

Windows:
```powershell
.\publish-linux.ps1
```

Linux:
```bash
./publish-linux.sh
```

Оба скрипта публикуют ADL Server, конфигуратор устройств и конфигуратор БД для `linux-x64` в режиме self-contained. Эмулятор устройств в Linux-комплект не входит.

## Структура комплекта

```text
ADL-Linux-x64/
├── ADL.Server
├── AdlpdsConfig
├── AdlpDBConfigurator
├── install-adl
├── README.md
├── Projects/
│   ├── ADL.Server/
│   │   └── wwwroot/
│   ├── Configurator/
│   │   ├── Libraries/
│   │   ├── LibFirmwareDevice/
│   │   │   ├── adlfw/
│   │   │   └── hex/
│   │   └── Configurations/
│   └── DBConfigurator/
│       └── Libraries/
└── Setup/
    ├── install-adl-gui.sh
    ├── install-adl-gui-root.sh
    ├── install-adl-prerequisites.sh
    ├── install-adl-server.sh
    ├── run-adl-server.sh
    ├── run-adl-server-session.sh
    ├── open-adl-server-terminal.sh
    └── INSTALLATION-GUIDE-RU.md
```

Структура настольных приложений повторяет принятую в `build.bat`: исполняемые файлы находятся в корне комплекта, сопутствующие библиотеки и данные — в `Projects`.

## Установка на Ubuntu

Запустите `install-adl`. Установщик устанавливает веб-сервер и оба конфигуратора в `/opt/adl`. Настольные конфигураторы не запускаются автоматически. Эмулятор не публикуется и не устанавливается.

## Модель запуска

- MySQL работает как системная служба.
- ADL Server запускается в интерактивной пользовательской сессии Ubuntu, а не как systemd-служба.
- Приложения устанавливаются в `/opt/adl`.
- Постоянные настройки и данные хранятся отдельно в `/var/lib/adl`.

## Безопасность

Не добавляйте в репозиторий `database-settings.json`, пароли, резервные копии и данные конкретного сервера. Настройки подключения создаются установщиком в `/var/lib/adl/Configuration/database-settings.json`.

namespace ADL.Server.Authorization;

/// <summary>
/// Описание разрешения ADL.
/// </summary>
public sealed record AdlPermissionDefinition(
    string Code,
    string Name,
    string Category,
    string Description);

/// <summary>
/// Каталог всех разрешений ADL Server.
/// </summary>
public static class AdlPermissions
{
    // Устройства
    public const string DevicesView = "devices.view";
    public const string DevicesCreate = "devices.create";
    public const string DevicesEdit = "devices.edit";
    public const string DevicesDelete = "devices.delete";

    // Конфигурация
    public const string ConfigView = "config.view";
    public const string ConfigEdit = "config.edit";
    public const string ConfigWriteDevice = "config.write_device";
    public const string ConfigImport = "config.import";
    public const string ConfigExport = "config.export";

    // Сетевые параметры
    public const string NetworkView = "devices.network.view";
    public const string NetworkEdit = "devices.network.edit";
    public const string MacView = "devices.mac.view";
    public const string MacEdit = "devices.mac.edit";

    // Идентификация
    public const string IdentityView = "devices.identity.view";
    public const string IdentityEdit = "devices.identity.edit";
    public const string DeviceNameEdit = "devices.name.edit";

    // Мультикаст
    public const string MulticastView = "multicast.view";
    public const string MulticastEdit = "multicast.edit";
    public const string MulticastWriteDevice = "multicast.write_device";

    // Резервное копирование
    public const string BackupView = "backup.view";
    public const string BackupCreate = "backup.create";
    public const string BackupExport = "backup.export";
    public const string BackupImport = "backup.import";
    public const string BackupRestore = "backup.restore";

    // Прошивка
    public const string FirmwareView = "firmware.view";
    public const string FirmwareUpload = "firmware.upload";
    public const string FirmwareUpdate = "firmware.update";

    // Группы
    public const string GroupsView = "groups.view";
    public const string GroupsCreate = "groups.create";
    public const string GroupsEdit = "groups.edit";
    public const string GroupsDelete = "groups.delete";
    public const string GroupsDevicesManage = "groups.devices.manage";

    // База конфигураций
    public const string DatabaseConfigView = "database.config.view";
    public const string DatabaseConfigManage = "database.config.manage";
    public const string DatabaseSettingsManage = "database.settings.manage";
    public const string DatabaseSchemaReset = "database.schema.reset";

    // Справочники SID и UUID
    public const string SidView = "identity.sid.view";
    public const string SidManage = "identity.sid.manage";
    public const string UuidView = "identity.uuid.view";
    public const string UuidManage = "identity.uuid.manage";

    // Пользователи
    public const string UsersView = "users.view";
    public const string UsersCreate = "users.create";
    public const string UsersEdit = "users.edit";
    public const string UsersDelete = "users.delete";
    public const string UsersPasswordReset = "users.password.reset";
    public const string PermissionsManage = "permissions.manage";

    // Журнал
    public const string AuditView = "audit.view";

    // Сеть сервера
    public const string ServerNetworkManage = "server.network.manage";

    /// <summary>
    /// Полный каталог разрешений.
    /// Используется для отображения в интерфейсе и проверки назначений.
    /// </summary>
    public static readonly IReadOnlyList<AdlPermissionDefinition> All =
    [
        new(DevicesView, "Просмотр устройств", "Устройства", "Просмотр списка устройств"),
        new(DevicesCreate, "Создание устройств", "Устройства", "Создание записей устройств"),
        new(DevicesEdit, "Изменение устройств", "Устройства", "Редактирование данных устройств"),
        new(DevicesDelete, "Удаление устройств", "Устройства", "Удаление устройств"),

        new(ConfigView, "Просмотр конфигурации", "Конфигурация", "Просмотр конфигурации"),
        new(ConfigEdit, "Редактирование конфигурации", "Конфигурация", "Изменение параметров конфигурации"),
        new(ConfigWriteDevice, "Запись на устройство", "Конфигурация", "Отправка конфигурации на устройство"),
        new(ConfigImport, "Импорт конфигурации", "Конфигурация", "Импорт конфигурации из файла"),
        new(ConfigExport, "Экспорт конфигурации", "Конфигурация", "Экспорт конфигурации в файл"),

        new(NetworkView, "Просмотр сетевых параметров", "Сеть", "Просмотр IP, маски и шлюза"),
        new(NetworkEdit, "Изменение сетевых параметров", "Сеть", "Изменение IP, маски и шлюза"),
        new(MacView, "Просмотр MAC", "Сеть", "Просмотр MAC-адреса"),
        new(MacEdit, "Изменение MAC", "Сеть", "Изменение MAC-адреса"),

        new(IdentityView, "Просмотр идентификаторов", "Идентификация", "Просмотр SID и UUID"),
        new(IdentityEdit, "Изменение идентификаторов", "Идентификация", "Изменение SID и UUID"),
        new(DeviceNameEdit, "Изменение имени", "Идентификация", "Изменение имени устройства"),

        new(MulticastView, "Просмотр мультикаста", "Мультикаст", "Просмотр настроек мультикаста"),
        new(MulticastEdit, "Изменение мультикаста", "Мультикаст", "Изменение адресов и подписок"),
        new(MulticastWriteDevice, "Запись мультикаста", "Мультикаст", "Запись параметров на устройство"),

        new(BackupView, "Просмотр резервных копий", "Резервное копирование", "Просмотр информации о резервных копиях"),
        new(BackupCreate, "Создание резервной копии", "Резервное копирование", "Создание резервной копии"),
        new(BackupExport, "Экспорт резервной копии", "Резервное копирование", "Сохранение копии в файл"),
        new(BackupImport, "Импорт резервной копии", "Резервное копирование", "Загрузка файла резервной копии"),
        new(BackupRestore, "Восстановление", "Резервное копирование", "Восстановление данных на устройстве"),

        new(FirmwareView, "Просмотр прошивки", "Прошивка", "Просмотр информации о прошивке"),
        new(FirmwareUpload, "Загрузка прошивки", "Прошивка", "Загрузка файла прошивки"),
        new(FirmwareUpdate, "Обновление прошивки", "Прошивка", "Запуск обновления устройства"),

        new(GroupsView, "Просмотр групп", "Группы", "Просмотр групп устройств"),
        new(GroupsCreate, "Создание групп", "Группы", "Создание групп"),
        new(GroupsEdit, "Изменение групп", "Группы", "Переименование групп"),
        new(GroupsDelete, "Удаление групп", "Группы", "Удаление групп"),
        new(GroupsDevicesManage, "Управление устройствами в группах", "Группы", "Добавление и удаление устройств из групп"),

        new(DatabaseConfigView, "Просмотр конфигураций БД", "База данных", "Просмотр сохранённых конфигураций"),
        new(DatabaseConfigManage, "Управление конфигурациями БД", "База данных", "Создание, изменение и удаление конфигураций"),
        new(DatabaseSettingsManage, "Настройки подключения", "База данных", "Изменение параметров подключения"),
        new(DatabaseSchemaReset, "Сброс схемы БД", "База данных", "Удаление и повторное создание схемы"),

        new(SidView, "Просмотр SID", "Справочники", "Просмотр справочника SID"),
        new(SidManage, "Управление SID", "Справочники", "Создание, изменение и удаление SID"),
        new(UuidView, "Просмотр UUID", "Справочники", "Просмотр справочника UUID"),
        new(UuidManage, "Управление UUID", "Справочники", "Создание, изменение и удаление UUID"),

        new(UsersView, "Просмотр пользователей", "Пользователи", "Просмотр учётных записей"),
        new(UsersCreate, "Создание пользователей", "Пользователи", "Создание учётных записей"),
        new(UsersEdit, "Изменение пользователей", "Пользователи", "Изменение данных пользователей"),
        new(UsersDelete, "Удаление пользователей", "Пользователи", "Удаление учётных записей"),
        new(UsersPasswordReset, "Сброс пароля", "Пользователи", "Установка нового пароля"),
        new(PermissionsManage, "Управление правами", "Пользователи", "Назначение и снятие прав"),

        new(AuditView, "Просмотр журнала", "Безопасность", "Просмотр истории действий"),

        new(ServerNetworkManage, "Управление сетью сервера", "Сеть сервера", "Выбор сетевого интерфейса и применение настроек ADL Server"),
    ];

    /// <summary>
    /// Проверка существования разрешения в каталоге.
    /// </summary>
    public static bool Contains(string code)
    {
        return All.Any(x =>
            string.Equals(x.Code, code, StringComparison.Ordinal));
    }
}
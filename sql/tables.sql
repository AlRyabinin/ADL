-- ConfigADLDCon70.DeviceGroups определение

CREATE TABLE `DeviceGroups` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Name` varchar(255) NOT NULL DEFAULT '',
`CreatedAt` datetime DEFAULT NULL,
`CreatedBy` varchar(100) DEFAULT NULL,
`UpdatedAt` datetime DEFAULT NULL,
`UpdatedBy` varchar(100) DEFAULT NULL,
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 2 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ExecChannels определение

CREATE TABLE `ExecChannels` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Local` int(11) NOT NULL,
`GlobalIndex` int(11) NOT NULL DEFAULT '0',
`Name` varchar(255) NOT NULL DEFAULT '',
`Control` varchar(20) NOT NULL DEFAULT 'adlp',
`Wide` tinyint(1) NOT NULL DEFAULT '0',
`Patch` int(11) NOT NULL DEFAULT '0',
`Preheat` int(11) NOT NULL DEFAULT '0',
`LimitValue` int(11) NOT NULL DEFAULT '100',
`Curve` int(11) NOT NULL DEFAULT '0',
`SwitchDelay` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 848 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ExecStreams определение

CREATE TABLE `ExecStreams` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`StreamIndex` int(11) NOT NULL,
`Protocol` varchar(50) NOT NULL DEFAULT 'нет',
`Universe` int(11) NOT NULL DEFAULT '0',
`Address` int(11) NOT NULL DEFAULT '1',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 36 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.`Object` определение

CREATE TABLE `Object` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Name` varchar(255) NOT NULL,
`regWebUser` varchar(50) NOT NULL DEFAULT '' COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создания записи',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создания/изменения записи',
    PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 3 DEFAULT CHARSET = utf8;
-- ConfigADLDCon70.PlaylistBlk_IKB определение

CREATE TABLE `PlaylistBlk_IKB` (
  `PKtaypeBlk` int(11) NOT NULL AUTO_INCREMENT,
`NumberBlk` int(11) NOT NULL COMMENT 'Номер блока. Если значения NULL присваивается : = max(Номер блока) +1 ',
`fkUUID_blk` int(11) DEFAULT NULL COMMENT 'Ссылка на сконфигурированный номер блока',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeBlk`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список блоков ИКБ (Список блоков передачи команд (управления) в системе DCon)';
-- ConfigADLDCon70.PlaylistChannel определение

CREATE TABLE `PlaylistChannel` (
  `PKPlaylistChannel` int(11) NOT NULL AUTO_INCREMENT,
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKPlaylistChannel`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список настроек по канально с принадлежностью по спектаклем';
-- ConfigADLDCon70.PuButtons определение

CREATE TABLE `PuButtons` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Local` int(11) NOT NULL,
`Page` int(11) NOT NULL DEFAULT '1',
`LocalChannel` int(11) NOT NULL DEFAULT '0',
`PosX` int(11) NOT NULL DEFAULT '0',
`PosY` int(11) NOT NULL DEFAULT '0',
`Icon` int(11) NOT NULL DEFAULT '0',
`Color` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 481 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuChannels определение

CREATE TABLE `PuChannels` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Local` int(11) NOT NULL,
`Name` varchar(255) NOT NULL DEFAULT '',
`AdlpIndex` int(11) NOT NULL DEFAULT '0',
`Type` int(11) NOT NULL DEFAULT '1',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 358 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuGroups определение

CREATE TABLE `PuGroups` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Local` int(11) NOT NULL,
`AdlpIndex` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 121 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuPictures определение

CREATE TABLE `PuPictures` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`Local` int(11) NOT NULL,
`Name` varchar(255) NOT NULL DEFAULT '',
PRIMARY KEY (`Id`)
) ENGINE = InnoDB AUTO_INCREMENT = 121 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.Users определение

CREATE TABLE `Users` (
  `Id` int(10) unsigned NOT NULL AUTO_INCREMENT,
`Login` varchar(100) COLLATE utf8mb4_unicode_ci NOT NULL,
`PasswordHash` varchar(500) COLLATE utf8mb4_unicode_ci NOT NULL,
`FIO` varchar(255) COLLATE utf8mb4_unicode_ci NOT NULL,
`CreatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
`UpdatedAt` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP,
    PRIMARY KEY (`Id`),
    UNIQUE KEY `UX_Users_Login` (`Login`)
) ENGINE = InnoDB AUTO_INCREMENT = 3 DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
-- ConfigADLDCon70.__EFMigrationsHistory определение

CREATE TABLE `__EFMigrationsHistory` (
  `MigrationId` varchar(150) NOT NULL,
`ProductVersion` varchar(32) NOT NULL,
PRIMARY KEY (`MigrationId`)
) ENGINE = MyISAM DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70._audit_context определение

CREATE TABLE `_audit_context` (
  `key` varchar(255) NOT NULL,
`value` varchar(255) DEFAULT NULL,
PRIMARY KEY (`key`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.iniTab определение

CREATE TABLE `iniTab` (
  `PK_BD_Parametr` int(11) NOT NULL,
`NameParametr` varchar(32) NOT NULL COMMENT 'название параметра',
`GroupParametr` varchar(48) DEFAULT NULL COMMENT 'Группировка параметров',
`longNameParametr` varchar(128) DEFAULT NULL COMMENT 'Полное название определяемого параметра, если NULL то полное соответствует короткому',
`DestinationName` varchar(64) NOT NULL COMMENT 'имя назначения (*** не менять  возможно повреждение программного кода)',
`ShotNote` varchar(255) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL COMMENT 'короткая справка',
`LongNote` text COMMENT 'описание таблицы длинная справка',
`SetValue` varchar(32) NOT NULL COMMENT 'значение параметра',
`DateRec` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание записи',
    `ListValue` text COMMENT 'Описания списка значений этого параметра',
    PRIMARY KEY (`PK_BD_Parametr`),
    UNIQUE KEY `UK_iniTab_DestinationName` (`DestinationName`),
    UNIQUE KEY `UK_iniTab2` (`DestinationName`),
    KEY `longNameTable` (`longNameParametr`),
    KEY `UK_iniTab_NameTable` (`NameParametr`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 207;
-- ConfigADLDCon70.`iniTab$0011regObjectBD` определение

CREATE TABLE `iniTab$0011regObjectBD` (
  `idobjBD` int(11) NOT NULL AUTO_INCREMENT,
`codeObjBDtype` enum('v', 'p', 'f', 't', 'a', 'l') NOT NULL,
`codeObjBDnumberbd` char(2) NOT NULL,
`codeObjBDgroup` char(4) NOT NULL,
`codeObjBDidObj` char(2) NOT NULL,
`codeObjBDfunction` enum('insert$', 'list$', 'code$', 'trigger$', 'sub$', 'tabl') NOT NULL,
`codeAddFunction` enum('Null', 'insertBefore', 'insertAfter', 'updateBefore', 'updateAfter', 'deleteBefore', 'deleteAfter') NOT NULL,
`NameObj` varchar(255) DEFAULT NULL,
`tegtxt` varchar(255) DEFAULT NULL COMMENT 'Текстовое поля группировки. Не привязана к контролю БД.',
`NamberSectionFormInput` varchar(4) DEFAULT NULL COMMENT 'номер раздела вкладки формы ввода',
`txtNoteObj` text,
`shotName` varchar(255) DEFAULT NULL,
PRIMARY KEY (`idobjBD`),
UNIQUE KEY `UK_iniTab$0011regObjectBD` (`codeObjBDnumberbd`,
`codeObjBDgroup`,
`codeObjBDidObj`)
) ENGINE = MyISAM AUTO_INCREMENT = 104 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 109 COMMENT = 'Тип блока в системе DCon';
-- ConfigADLDCon70.iniTabMemory определение

CREATE TABLE `iniTabMemory` (
  `PK_BD_Parametr` int(11) NOT NULL,
`NameParametr` varchar(32) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'название параметра',
`DestinationName` varchar(48) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL COMMENT 'имя назначения (*** не менять  возможно повреждение программного кода)',
`SetValue` varchar(32) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'значение параметра',
`DateRec` datetime NOT NULL COMMENT 'Дата создание записи',
PRIMARY KEY (`PK_BD_Parametr`)
    USING BTREE,
UNIQUE KEY `UK_iniTab_DestinationName` (`DestinationName`)
    USING BTREE,
KEY `UK_iniTab_NameTable` (`NameParametr`)
    USING BTREE
) ENGINE = MEMORY DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 207;
-- ConfigADLDCon70.iniTabcmdExecutive определение

CREATE TABLE `iniTabcmdExecutive` (
  `PKcmd` int(11) NOT NULL AUTO_INCREMENT,
`ManegmenttCommandName` varchar(64) DEFAULT NULL COMMENT 'название команды управление БД ConfigADLCon70',
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`ExecutionStatus` int(11) NOT NULL DEFAULT '0' COMMENT 'состояние выполнения [0...255]',
`ExecutionCommand` enum('OK', 'RUN', 'WAIT') DEFAULT 'WAIT',
`comment` varchar(255) DEFAULT NULL,
`orderCommand` char(16) DEFAULT NULL COMMENT 'сортировка',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKcmd`)
) ENGINE = InnoDB AUTO_INCREMENT = 2 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список команд – для работы с БД ConfigADLDCon';
-- ConfigADLDCon70.listOfChannelParametrsDefSettings определение

CREATE TABLE `listOfChannelParametrsDefSettings` (
  `PKvarParametr` int(11) NOT NULL AUTO_INCREMENT,
`FKtaypeChannel` int(11) DEFAULT NULL COMMENT 'Тип Канала в системе DCon',
`FKNameParametr` int(11) NOT NULL COMMENT 'параметр в системе DCon',
`indexValues` int(11) DEFAULT NULL COMMENT 'Индекс значения / индекс параметра/ статус',
`SetParametr` varchar(255) DEFAULT NULL COMMENT 'Переменная по умолчанию',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст, если нужно',
`comment` varchar(255) DEFAULT NULL,
`NameParametr` varchar(255) DEFAULT NULL COMMENT 'Название параметра в приборе',
`structureSorting` varchar(16) DEFAULT NULL COMMENT 'структура сортировки',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKvarParametr`),
    KEY `FK_LODPDS_typeDevice` (`FKtaypeChannel`),
    KEY `FK_LOCPDS_taypeParametr` (`FKNameParametr`),
    KEY `FK_LOCPDS_indexParametr` (`indexValues`)
) ENGINE = InnoDB AUTO_INCREMENT = 13 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список параметров прибора по умолчанию в системе DCon';
-- ConfigADLDCon70.listRulesRestrictions определение

CREATE TABLE `listRulesRestrictions` (
  `PKlisRulesRestrictions` int(11) NOT NULL AUTO_INCREMENT,
`Block` enum('Table', 'DCon', 'ADLP', 'etc', 'abbrev') DEFAULT NULL,
`Object` varchar(32) NOT NULL,
`comment` varchar(255),
`txtRulesRestrictions` text COMMENT 'Описания правил и ограничений',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlisRulesRestrictions`)
) ENGINE = InnoDB AUTO_INCREMENT = 12 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'список правил и ограничений';
-- ConfigADLDCon70.listUUID определение

CREATE TABLE `listUUID` (
  `PKlistUUID` char(36) NOT NULL,
`SN` varchar(32) DEFAULT NULL COMMENT 'Название рабочего места оператора',
`FKlistSID` char(8) NOT NULL,
`FKtaypeDevices` int(11) NOT NULL COMMENT 'Код тип устройства смотрим таблицу taypeDevices: typeCodeUnit',
`NumBlock` int(11) DEFAULT NULL COMMENT 'Номер блока в системе',
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`MAC` char(24) DEFAULT NULL,
`IP` char(20) DEFAULT NULL,
`port` int(11) DEFAULT NULL,
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlistUUID`),
    UNIQUE KEY `UK_listUUID` (`FKlistSID`,
    `FKtaypeDevices`,
    `NumBlock`),
    KEY `FK_listUUID_typeCodeUnit` (`FKtaypeDevices`),
    KEY `IDX_listUUID_idtxtDCon` (`idtxtDCon`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список настроек по канально с принадлежностью по спектаклем';
-- ConfigADLDCon70.listtxtDCon определение

CREATE TABLE `listtxtDCon` (
  `PKtxtDCon` int(11) NOT NULL AUTO_INCREMENT,
`indextxt` int(11) NOT NULL COMMENT 'Индекс текста, используемого в софте DCon ',
`idlanguage` enum('EN', 'RU') DEFAULT 'RU',
`NameObject` varchar(255) DEFAULT NULL COMMENT 'Название объекта в софте DCon',
`txtLent008` varchar(16) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL COMMENT 'Текст - короткое название. Длина 8 символов',
`txtLent031` varchar(31) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL,
`txtLent128` varchar(127) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL,
`txtLent256` varchar(256) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL,
`regWebUser` varchar(50) NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtxtDCon`),
    UNIQUE KEY `UK_listtxtDCon` (`indextxt`,
    `idlanguage`)
) ENGINE = InnoDB AUTO_INCREMENT = 1051 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список текста используемого в софте DCon';
-- ConfigADLDCon70.listtxtError определение

CREATE TABLE `listtxtError` (
  `PKtxtError` int(11) NOT NULL AUTO_INCREMENT,
`indextxt` int(11) NOT NULL COMMENT 'Индекс текста, используемого в софте DCon ',
`idlanguage` enum('EN', 'RU') DEFAULT 'RU',
`NameObject` varchar(255) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL COMMENT 'Название объекта в софте DCon',
`txtLent008` varchar(8) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL COMMENT 'Текст - короткое название. Длина 8 символов',
`txtLent031` varchar(31) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL,
`txtLent128` varchar(128) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL,
`txtLent256` varchar(256) CHARACTER SET utf8 COLLATE utf8_unicode_ci DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtxtError`),
    UNIQUE KEY `UK_listtxtError` (`indextxt`,
    `idlanguage`),
    KEY `IDX_listtxtError` (`NameObject`,
    `idlanguage`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список текста используемого в софте DCon';
-- ConfigADLDCon70.logBDConfigADL определение

CREATE TABLE `logBDConfigADL` (
  `PKlog` bigint(20) NOT NULL AUTO_INCREMENT,
`sNameProc` char(9) NOT NULL COMMENT 'номер объекта',
`sNameProcTXT` varchar(255) DEFAULT NULL COMMENT 'Название объекта ядра ConfigADLDCon70 начавшего транзакцию',
`indextxt` int(11) DEFAULT NULL,
`comment` varchar(255) DEFAULT NULL,
`log` text,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlog`)
) ENGINE = MyISAM AUTO_INCREMENT = 505 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип Object в системе DCon';
-- ConfigADLDCon70.syslistChannel определение

CREATE TABLE `syslistChannel` (
  `PKsyslistChannel` int(11) NOT NULL AUTO_INCREMENT,
`FKlistExecutiveBlock` int(11) DEFAULT NULL COMMENT 'Номер блока выполнения',
`ChannelExecutiveBlock` int(11) DEFAULT NULL COMMENT 'Номер канала в блоке ',
`UName` char(20) DEFAULT NULL COMMENT 'Уникальное имя 000000-000000-00-000 /Генерируется из мак адр ExecutiveBlock = 000000-000000, тип  канала = 00, номер канала в блоке = 00',
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKsyslistChannel`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'список каналов в системе DCon';
-- ConfigADLDCon70.syslistOfPerformances определение

CREATE TABLE `syslistOfPerformances` (
  `PKlistOfPerformances` int(11) NOT NULL AUTO_INCREMENT,
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlistOfPerformances`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'список спектаклей';
-- ConfigADLDCon70.syslistUNameChannel определение

CREATE TABLE `syslistUNameChannel` (
  `PKUName` char(20) NOT NULL COMMENT 'Уникальное имя 000000-000000-00-000 /Генерируется из мак адр ExecutiveBlock = 000000-000000, тип  канала = 00, номер канала в блоке = 00',
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKUName`),
    UNIQUE KEY `UK_syslistUNameChannel_UName` (`PKUName`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'список каналов в системе DCon';
-- ConfigADLDCon70.taypeChannel определение

CREATE TABLE `taypeChannel` (
  `PKtaypeChannel` int(11) NOT NULL AUTO_INCREMENT,
`Name` varchar(63) DEFAULT NULL COMMENT 'Название',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeChannel`)
) ENGINE = InnoDB AUTO_INCREMENT = 3 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип каналов в системе DCon';
-- ConfigADLDCon70.taypeCodeUnit определение

CREATE TABLE `taypeCodeUnit` (
  `typeCodeUnit` char(2) NOT NULL COMMENT 'Код определяющий тип устроиства',
`Name` varchar(32) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'Название',
`comment` varchar(255) DEFAULT NULL,
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`typeCodeUnit`),
    KEY `IDX_taypeCodeUnit_idtxtDCon` (`idtxtDCon`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип устройства в системе DCon';
-- ConfigADLDCon70.taypeData определение

CREATE TABLE `taypeData` (
  `PKtaypeData` int(11) NOT NULL AUTO_INCREMENT,
`txt-PARAM_DATE_TYPE` char(10) DEFAULT NULL,
`code-PARAM_DATE_TYPE` char(4) NOT NULL DEFAULT '1' COMMENT 'код ',
`length-PARAM_DATE_TYPE` int(11) DEFAULT NULL COMMENT 'длина в занчения в байтах',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`NameParametr` varchar(50) DEFAULT NULL COMMENT 'Название параметра',
`soft_adlparam` varchar(50) DEFAULT NULL,
`join_adlparam` char(10) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeData`)
) ENGINE = InnoDB AUTO_INCREMENT = 14 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип параметра в системе DCon';
-- ConfigADLDCon70.taypeObject определение

CREATE TABLE `taypeObject` (
  `PKtaypeObject` int(11) NOT NULL AUTO_INCREMENT,
`DCon_adldev_object` varchar(255) DEFAULT NULL COMMENT 'Название объекта ядра DCon',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeObject`)
) ENGINE = InnoDB AUTO_INCREMENT = 497 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип Object в системе DCon';
-- ConfigADLDCon70.PuGroupChannels определение

CREATE TABLE `PuGroupChannels` (
  `GroupId` int(11) NOT NULL,
`ChannelAdlpIndex` int(11) NOT NULL,
`Slot` int(11) NOT NULL,
PRIMARY KEY (`GroupId`, `Slot`),
CONSTRAINT `fk_pgc_group` FOREIGN KEY (`GroupId`) REFERENCES `PuGroups` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.UserPermissions определение

CREATE TABLE `UserPermissions` (
  `Id` int(10) unsigned NOT NULL AUTO_INCREMENT,
`UserId` int(10) unsigned NOT NULL,
`PermissionCode` varchar(150) COLLATE utf8mb4_unicode_ci NOT NULL,
PRIMARY KEY (`Id`),
UNIQUE KEY `UX_UserPermissions_UserId_PermissionCode` (`UserId`,
`PermissionCode`),
CONSTRAINT `FK_UserPermissions_Users` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON
DELETE
    CASCADE ON
    UPDATE
        CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 110 DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
-- ConfigADLDCon70.listSID определение

CREATE TABLE `listSID` (
  `PKlistSID` char(8) NOT NULL,
`NameObjSID` varchar(64) DEFAULT NULL,
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    `ObjectId` int(11) DEFAULT NULL,
    PRIMARY KEY (`PKlistSID`),
    KEY `IX_listSID_ObjectId` (`ObjectId`),
    CONSTRAINT `FK_listSID_Object_ObjectId` FOREIGN KEY (`ObjectId`) REFERENCES `Object` (`Id`)
) ENGINE = InnoDB DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список настроек по канально с принадлежностью по объектам';
-- ConfigADLDCon70.taypeDevices определение

CREATE TABLE `taypeDevices` (
  `PKtaypeDevices` int(11) NOT NULL AUTO_INCREMENT,
`Name` varchar(255) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'Название',
`idtxtDCon_txt_name` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`Brend` enum('etc', 'ADL') DEFAULT 'ADL',
`typeCodeUnit` char(2) NOT NULL COMMENT 'Код определяющий тип устроиства',
`idtxtDCon_txt_note` int(11) DEFAULT NULL COMMENT 'ссылка на текст примечание',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeDevices`),
    KEY `FK_taypeDevices_typeCodeUnit` (`typeCodeUnit`),
    KEY `IDX_taypeDevices_idtxtDCon` (`idtxtDCon_txt_name`),
    CONSTRAINT `FK_taypeDevices_typeCodeUnit` FOREIGN KEY (`typeCodeUnit`) REFERENCES `taypeCodeUnit` (`typeCodeUnit`) ON
    DELETE
        NO ACTION
) ENGINE = InnoDB AUTO_INCREMENT = 9 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип устройства в системе DCon';
-- ConfigADLDCon70.taypeParametr определение

CREATE TABLE `taypeParametr` (
  `PKtaypeParametr` int(11) NOT NULL AUTO_INCREMENT,
`FKtaypeObject` int(11) DEFAULT NULL,
`itemParametr` int(11) NOT NULL,
`typeValues` int(11) DEFAULT NULL,
`lengthToValueInBytes` int(11) NOT NULL DEFAULT '1' COMMENT 'длина в занчения в байтах',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`NameParametr` varchar(255) NOT NULL COMMENT 'Название параметра',
`soft_adlparam` varchar(255) DEFAULT NULL,
`join_adlparam` varchar(255) DEFAULT NULL,
`VarDefParametr` bigint(20) DEFAULT NULL COMMENT 'Переменная по умолчанию ( для параметров котрые не имеет фиксированых значений). если значении NULL тогда смотрим таблицу listDiscreteValuesParametr',
`VarDefParametridtxtDCon` int(11) DEFAULT NULL COMMENT 'Ссылка на текст в таблице listtxtDCon',
`structureSorting` varchar(16) DEFAULT NULL COMMENT 'структура сортировки',
`comment` varchar(255) DEFAULT NULL,
`cText` longtext,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKtaypeParametr`),
    UNIQUE KEY `UK_taypeParametr_itemParametr` (`itemParametr`),
    UNIQUE KEY `UK_taypeParametr_soft_adlparam` (`soft_adlparam`),
    KEY `FK_taypeParametr_FKtaypeObject` (`FKtaypeObject`),
    KEY `FK_taypeParametr_typeValues` (`typeValues`),
    CONSTRAINT `FK_taypeParametr_FKtaypeObject` FOREIGN KEY (`FKtaypeObject`) REFERENCES `taypeObject` (`PKtaypeObject`) ON
    UPDATE
        CASCADE,
        CONSTRAINT `FK_taypeParametr_typeValues` FOREIGN KEY (`typeValues`) REFERENCES `taypeData` (`PKtaypeData`) ON
        DELETE
            NO ACTION
) ENGINE = InnoDB AUTO_INCREMENT = 92 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип параметра в системе DCon';
-- ConfigADLDCon70.Devices определение

CREATE TABLE `Devices` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`ConfigType` varchar(10) NOT NULL,
`Mac` varchar(32) NOT NULL DEFAULT '',
`Ip` varchar(64) NOT NULL DEFAULT '',
`Mask` varchar(64) NOT NULL DEFAULT '',
`Gateway` varchar(64) NOT NULL DEFAULT '',
`Block` int(11) NOT NULL DEFAULT '0',
`CreatedAt` datetime DEFAULT NULL,
`CreatedBy` varchar(100) DEFAULT NULL,
`UpdatedAt` datetime DEFAULT NULL,
`UpdatedBy` varchar(100) DEFAULT NULL,
`Name` varchar(255) NOT NULL DEFAULT '',
`DeviceType` varchar(100) NOT NULL DEFAULT '',
`PKlistSID` char(8) CHARACTER SET utf8 NOT NULL,
`PKlistUUID` char(36) CHARACTER SET utf8 NOT NULL,
PRIMARY KEY (`Id`),
UNIQUE KEY `IX_Devices_PKlistUUID_Block` (`PKlistUUID`,
`Block`),
KEY `IX_Devices_PKlistSID` (`PKlistSID`),
CONSTRAINT `FK_Devices_PKlistUUID` FOREIGN KEY (`PKlistUUID`) REFERENCES `listUUID` (`PKlistUUID`),
CONSTRAINT `FK_Devices_listSID_PKlistSID` FOREIGN KEY (`PKlistSID`) REFERENCES `listSID` (`PKlistSID`)
) ENGINE = InnoDB AUTO_INCREMENT = 68 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ExecDeviceChannels определение

CREATE TABLE `ExecDeviceChannels` (
  `DeviceId` int(11) NOT NULL,
`ChannelId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `ChannelId`),
KEY `IX_ExecDeviceChannels_ChannelId` (`ChannelId`),
CONSTRAINT `fk_edc_channel` FOREIGN KEY (`ChannelId`) REFERENCES `ExecChannels` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_edc_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ExecDeviceStreams определение

CREATE TABLE `ExecDeviceStreams` (
  `DeviceId` int(11) NOT NULL,
`StreamId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `StreamId`),
KEY `IX_ExecDeviceStreams_StreamId` (`StreamId`),
CONSTRAINT `fk_eds_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_eds_stream` FOREIGN KEY (`StreamId`) REFERENCES `ExecStreams` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ExecDevices определение

CREATE TABLE `ExecDevices` (
  `DeviceId` int(11) NOT NULL,
`BaseChannel` varchar(255) NOT NULL DEFAULT '',
PRIMARY KEY (`DeviceId`),
CONSTRAINT `fk_exec_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.NetGateChannels определение

CREATE TABLE `NetGateChannels` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`DeviceId` int(11) NOT NULL,
`Local` int(11) NOT NULL,
`Name` varchar(255) NOT NULL DEFAULT '',
`AdlpIndex` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`Id`),
KEY `IX_NetGateChannels_DeviceId` (`DeviceId`),
CONSTRAINT `fk_ngch_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 481 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.NetGateConveyors определение

CREATE TABLE `NetGateConveyors` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`DeviceId` int(11) NOT NULL,
`Local` int(11) NOT NULL,
`SourceAProtocol` varchar(50) NOT NULL DEFAULT 'нет',
`SourceAUniverse` int(11) NOT NULL DEFAULT '0',
`SourceBProtocol` varchar(50) NOT NULL DEFAULT 'нет',
`SourceBUniverse` int(11) NOT NULL DEFAULT '0',
`SourceCProtocol` varchar(50) NOT NULL DEFAULT 'нет',
`SourceCUniverse` int(11) NOT NULL DEFAULT '0',
`DestinationProtocol` varchar(50) NOT NULL DEFAULT 'нет',
`DestinationUniverse` int(11) NOT NULL DEFAULT '0',
`SourceSelect` int(11) NOT NULL DEFAULT '0',
`SumType` int(11) NOT NULL DEFAULT '0',
`Frequency` int(11) NOT NULL DEFAULT '0',
`Recordable` tinyint(1) NOT NULL DEFAULT '0',
`Timeouted` tinyint(1) NOT NULL DEFAULT '0',
`RdmEnabled` tinyint(1) NOT NULL DEFAULT '0',
`SumBFrom` int(11) NOT NULL DEFAULT '0',
`SumBTo` int(11) NOT NULL DEFAULT '255',
`SumCFrom` int(11) NOT NULL DEFAULT '256',
`SumCTo` int(11) NOT NULL DEFAULT '511',
PRIMARY KEY (`Id`),
KEY `IX_NetGateConveyors_DeviceId` (`DeviceId`),
CONSTRAINT `fk_ngc_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 85 DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.NetGateDevices определение

CREATE TABLE `NetGateDevices` (
  `DeviceId` int(11) NOT NULL,
`ConveyorCount` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`),
CONSTRAINT `fk_ng_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.NetGatePictures определение

CREATE TABLE `NetGatePictures` (
  `Id` int(11) NOT NULL AUTO_INCREMENT,
`DeviceId` int(11) NOT NULL,
`Local` int(11) NOT NULL,
`Picture` int(11) NOT NULL DEFAULT '0',
`FadeIn` int(11) NOT NULL DEFAULT '0',
`FadeOut` int(11) NOT NULL DEFAULT '0',
`Mux1` int(11) NOT NULL DEFAULT '0',
`Mux2` int(11) NOT NULL DEFAULT '0',
`Mux3` int(11) NOT NULL DEFAULT '0',
`Mux4` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`Id`),
KEY `IX_NetGatePictures_DeviceId` (`DeviceId`),
CONSTRAINT `fk_ngp_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.ObjectMulticastAddresses определение

CREATE TABLE `ObjectMulticastAddresses` (
  `ObjectID` int(11) NOT NULL,
`MulticastAddress` varchar(15) NOT NULL,
`DeviceID` int(11) DEFAULT NULL,
PRIMARY KEY (`ObjectID`, `MulticastAddress`),
KEY `IX_ObjectMulticastAddresses_DeviceID` (`DeviceID`),
CONSTRAINT `FK_ObjectMulticastAddresses_Device` FOREIGN KEY (`DeviceID`) REFERENCES `Devices` (`Id`) ON
DELETE
    SET
    NULL,
    CONSTRAINT `FK_ObjectMulticastAddresses_Object` FOREIGN KEY (`ObjectID`) REFERENCES `Object` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8;
-- ConfigADLDCon70.PuDeviceButtons определение

CREATE TABLE `PuDeviceButtons` (
  `DeviceId` int(11) NOT NULL,
`ButtonId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `ButtonId`),
KEY `IX_PuDeviceButtons_ButtonId` (`ButtonId`),
CONSTRAINT `fk_pdb_button` FOREIGN KEY (`ButtonId`) REFERENCES `PuButtons` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_pdb_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuDeviceChannels определение

CREATE TABLE `PuDeviceChannels` (
  `DeviceId` int(11) NOT NULL,
`ChannelId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `ChannelId`),
KEY `IX_PuDeviceChannels_ChannelId` (`ChannelId`),
CONSTRAINT `fk_pdc_channel` FOREIGN KEY (`ChannelId`) REFERENCES `PuChannels` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_pdc_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuDeviceGroups определение

CREATE TABLE `PuDeviceGroups` (
  `DeviceId` int(11) NOT NULL,
`GroupId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `GroupId`),
KEY `IX_PuDeviceGroups_GroupId` (`GroupId`),
CONSTRAINT `fk_pdg_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_pdg_group` FOREIGN KEY (`GroupId`) REFERENCES `PuGroups` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuDevicePictures определение

CREATE TABLE `PuDevicePictures` (
  `DeviceId` int(11) NOT NULL,
`PictureId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`, `PictureId`),
KEY `IX_PuDevicePictures_PictureId` (`PictureId`),
CONSTRAINT `fk_pdp_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_pdp_picture` FOREIGN KEY (`PictureId`) REFERENCES `PuPictures` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuDevices определение

CREATE TABLE `PuDevices` (
  `DeviceId` int(11) NOT NULL,
`Priority` int(11) NOT NULL DEFAULT '5',
`PictureSwitchTime` int(11) NOT NULL DEFAULT '0',
`PageCount` int(11) NOT NULL DEFAULT '1',
`SwapX` int(11) NOT NULL DEFAULT '0',
`SwapY` int(11) NOT NULL DEFAULT '0',
`Brightness` int(11) NOT NULL DEFAULT '100',
`BrightnessSleep` int(11) NOT NULL DEFAULT '100',
`SleepTimeout` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`DeviceId`),
CONSTRAINT `fk_pu_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.listDiscreteValuesParametr определение

CREATE TABLE `listDiscreteValuesParametr` (
  `PKNameParametr` int(11) NOT NULL AUTO_INCREMENT,
`FKtaypeParametr` int(11) DEFAULT NULL,
`indexParameterValues` int(11) NOT NULL DEFAULT '0' COMMENT 'Индекс параметра',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст',
`NameParametr` varchar(255) NOT NULL COMMENT 'Название параметра',
`soft_adlparam` varchar(255) DEFAULT NULL,
`SetVarForDiskret` varchar(64) DEFAULT NULL COMMENT 'Установленное  значения для дискретно выбираемых значений',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKNameParametr`),
    UNIQUE KEY `UK_IDX_LDVP_Soft` (`soft_adlparam`),
    KEY `IDX_LDVP_ValuesParametr` (`indexParameterValues`),
    KEY `IDX_LDVP_indexParametr` (`idtxtDCon`),
    KEY `FK_listDiscreteValuesParametr2` (`FKtaypeParametr`),
    CONSTRAINT `FK_listDiscreteValuesParametr2` FOREIGN KEY (`FKtaypeParametr`) REFERENCES `taypeParametr` (`itemParametr`) ON
    DELETE
        CASCADE ON
        UPDATE
            CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 116 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Тип параметра в системе DCon';
-- ConfigADLDCon70.listOfDeviceParametrsDefSettings определение

CREATE TABLE `listOfDeviceParametrsDefSettings` (
  `PKvarParametr` int(11) NOT NULL AUTO_INCREMENT,
`FKtaypeDevices` int(11) DEFAULT NULL COMMENT 'Тип устройства в системе DCon',
`FKNameParametr` int(11) NOT NULL COMMENT 'параметр в системе DCon',
`indexValues` int(11) DEFAULT NULL COMMENT 'Индекс значения / индекс параметра/ статус',
`SetParametr` varchar(255) DEFAULT NULL COMMENT 'Переменная по умолчанию',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст, если нужно',
`comment` varchar(255) DEFAULT NULL,
`structureSorting` varchar(16) DEFAULT NULL COMMENT 'структура сортировки',
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKvarParametr`),
    KEY `FK_LODPDS_indexParametr` (`indexValues`),
    KEY `FK_LODPDS_typeDevice` (`FKtaypeDevices`),
    KEY `FK_LODPDS_typeParametr` (`FKNameParametr`),
    CONSTRAINT `FK_LODPDS_indexParametr` FOREIGN KEY (`indexValues`) REFERENCES `listDiscreteValuesParametr` (`PKNameParametr`) ON
    DELETE
        NO ACTION,
        CONSTRAINT `FK_LODPDS_typeDevice` FOREIGN KEY (`FKtaypeDevices`) REFERENCES `taypeDevices` (`PKtaypeDevices`) ON
        UPDATE
            CASCADE,
            CONSTRAINT `FK_LODPDS_typeParametr` FOREIGN KEY (`FKNameParametr`) REFERENCES `taypeParametr` (`itemParametr`) ON
            DELETE
                CASCADE ON
                UPDATE
                    CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 11 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список параметров прибора по умолчанию в системе DCon';
-- ConfigADLDCon70.syslistCommandBlock определение

CREATE TABLE `syslistCommandBlock` (
  `PKlistCommandBlock` int(11) NOT NULL AUTO_INCREMENT,
`Numberblock` varchar(255) DEFAULT NULL COMMENT 'номер блока',
`idtypeDevice` int(11) NOT NULL COMMENT 'ссылка на тип блока передачи команд (управления)',
`UUID` char(32) DEFAULT NULL COMMENT 'уникальный идентификатор устрйоства',
`idtxtDCon` int(11) NOT NULL COMMENT 'ссылка на текст',
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlistCommandBlock`),
    KEY `FKsyslistCommandBlocktypeDevice` (`idtypeDevice`),
    CONSTRAINT `FKsyslistCommandBlocktypeDevice` FOREIGN KEY (`idtypeDevice`) REFERENCES `taypeDevices` (`PKtaypeDevices`) ON
    UPDATE
        CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 2 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список блоков передачи команд (управления) в системе DCon';
-- ConfigADLDCon70.syslistExecutiveBlock определение

CREATE TABLE `syslistExecutiveBlock` (
  `PKlistExecutiveBlock` int(11) NOT NULL AUTO_INCREMENT,
`NumberDevice` int(11) NOT NULL,
`idtypeDevice` int(11) NOT NULL COMMENT 'ссылка на тип блока исполнения команд',
`idtxtDCon` int(11) DEFAULT NULL COMMENT 'ссылка на текст - подпись',
`UniversType01` enum('', 'DMX', 'ArtNet', 'cASN') DEFAULT NULL COMMENT 'вид потока 1',
`UniversType02` enum('', 'DMX', 'ArtNet', 'cASN') DEFAULT NULL COMMENT 'вид потока 2',
`UniversType03` enum('', 'DMX', 'ArtNet', 'cASN') DEFAULT NULL COMMENT 'вид потока 3',
`streamAdrUnivers` int(11) DEFAULT NULL COMMENT 'стартовый адрес',
`LenAdrUnivers` int(11) DEFAULT NULL COMMENT 'длина адресации',
`streamAdrADLP` int(11) NOT NULL COMMENT 'стартовый адрес в системе ADLP ',
`LenAdrADLP` int(11) NOT NULL COMMENT 'длина адресации по количеству физических каналов (на пример: если канал реверсивный, то адресов два) ',
`calcChanel` varchar(255) DEFAULT NULL,
`comment` varchar(255) DEFAULT NULL,
`regWebUser` varchar(50) CHARACTER SET utf8 COLLATE utf8_unicode_ci NOT NULL COMMENT 'CURRENT_USER',
`DateRec` datetime DEFAULT NULL COMMENT 'Дата первого создании  записи и последней регистрации ее в таб.',
`DateRecOn` timestamp NOT NULL DEFAULT CURRENT_TIMESTAMP ON
UPDATE
    CURRENT_TIMESTAMP COMMENT 'Дата создание/изменения записи',
    PRIMARY KEY (`PKlistExecutiveBlock`),
    KEY `FKExecutiveBlock_typeDevice` (`idtypeDevice`),
    KEY `FKlistExecutiveBlocktxt` (`idtxtDCon`),
    CONSTRAINT `FKExecutiveBlock_typeDevice` FOREIGN KEY (`idtypeDevice`) REFERENCES `taypeDevices` (`PKtaypeDevices`) ON
    DELETE
        CASCADE,
        CONSTRAINT `FKlistExecutiveBlocktxt` FOREIGN KEY (`idtxtDCon`) REFERENCES `listtxtDCon` (`indextxt`) ON
        DELETE
            SET
            NULL ON
            UPDATE
                CASCADE
) ENGINE = InnoDB AUTO_INCREMENT = 3 DEFAULT CHARSET = utf8 AVG_ROW_LENGTH = 150 COMMENT = 'Список Исполнительный командный блок в системе DCon';
-- ConfigADLDCon70.DeviceGroupDevices определение

CREATE TABLE `DeviceGroupDevices` (
  `GroupId` int(11) NOT NULL,
`DeviceId` int(11) NOT NULL,
`Position` int(11) NOT NULL DEFAULT '0',
PRIMARY KEY (`GroupId`, `DeviceId`),
KEY `IX_DeviceGroupDevices_DeviceId` (`DeviceId`),
CONSTRAINT `fk_dgd_device` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE,
    CONSTRAINT `fk_dgd_group` FOREIGN KEY (`GroupId`) REFERENCES `DeviceGroups` (`Id`) ON
    DELETE
        CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.DeviceMulticastAddresses определение

CREATE TABLE `DeviceMulticastAddresses` (
  `DeviceId` int(11) NOT NULL,
`MultiCastAddress` varchar(15) COLLATE utf8_unicode_ci NOT NULL,
PRIMARY KEY (`DeviceId`),
UNIQUE KEY `IX_DeviceMulticastAddresses_MultiCastAdress` (`MultiCastAddress`),
CONSTRAINT `FK_DeviceMulticastAddresses_Devices_DeviceId` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8 COLLATE = utf8_unicode_ci;
-- ConfigADLDCon70.DeviceMulticastSubscriptions определение

CREATE TABLE `DeviceMulticastSubscriptions` (
  `DeviceId` int(11) NOT NULL,
`MulticastAddress` varchar(15) COLLATE utf8_unicode_ci NOT NULL,
PRIMARY KEY (`DeviceId`, `MulticastAddress`),
CONSTRAINT `FK_DeviceMulticastSubscriptions_Devices_DeviceId` FOREIGN KEY (`DeviceId`) REFERENCES `Devices` (`Id`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8 COLLATE = utf8_unicode_ci;
-- ConfigADLDCon70.ExecChannelStreams определение

CREATE TABLE `ExecChannelStreams` (
  `DeviceId` int(11) NOT NULL,
`ChannelId` int(11) NOT NULL,
`StreamIndex` int(11) NOT NULL,
PRIMARY KEY (`DeviceId`, `ChannelId`),
CONSTRAINT `fk_ecs_dc` FOREIGN KEY (`DeviceId`, `ChannelId`) REFERENCES `ExecDeviceChannels` (`DeviceId`, `ChannelId`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;
-- ConfigADLDCon70.PuButtonChannels определение

CREATE TABLE `PuButtonChannels` (
  `DeviceId` int(11) NOT NULL,
`ButtonId` int(11) NOT NULL,
`ChannelLocal` int(11) NOT NULL,
PRIMARY KEY (`DeviceId`, `ButtonId`),
CONSTRAINT `fk_pbc_button` FOREIGN KEY (`DeviceId`, `ButtonId`) REFERENCES `PuDeviceButtons` (`DeviceId`, `ButtonId`) ON
DELETE
    CASCADE
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;

CREATE DATABASE `ConfigADLDCon70` /*!40100 DEFAULT CHARACTER SET utf8 COLLATE utf8_unicode_ci */;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListExecChannels` AS
select
    `ExecDeviceChannels`.`ChannelId` AS `IdExecChannel`,
    `ExecDeviceChannels`.`DeviceId` AS `DeviceId`,
    `ExecDeviceChannels`.`Position` AS `Position`,
    `ExecChannels`.`Id` AS `Id`,
    `ExecChannels`.`Local` AS `Local`,
    `ExecChannels`.`GlobalIndex` AS `GlobalIndex`,
    `ExecChannels`.`Name` AS `Name`,
    `ExecChannels`.`Control` AS `Control`,
    `ExecChannels`.`Wide` AS `Wide`,
    `ExecChannels`.`Patch` AS `Patch`,
    `ExecChannels`.`Preheat` AS `Preheat`,
    `ExecChannels`.`LimitValue` AS `LimitValue`,
    `ExecChannels`.`Curve` AS `Curve`,
    `ExecChannels`.`SwitchDelay` AS `SwitchDelay`,
    `Devices`.`PKlistSID` AS `PKlistSID`,
    `Devices`.`PKlistUUID` AS `PKlistUUID`
from
    (`Devices`
left join (`ExecDeviceChannels`
left join `ExecChannels` on
    ((`ExecDeviceChannels`.`ChannelId` = `ExecChannels`.`Id`))) on
    ((`ExecDeviceChannels`.`DeviceId` = `Devices`.`Id`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListExecChannelsMulticastLong` AS
select
    `ExecChannels`.`Id` AS `IdExecChannels`,
    `ExecChannels`.`GlobalIndex` AS `IndexADLP_ExecChannel`,
    `DeviceMulticastAddresses`.`MultiCastAddress` AS `multicastExecChannel`,
    `ExecChannels`.`Name` AS `NameExecChannel`,
    `ExecChannels`.`Control` AS `controlExecChannel`,
    `ExecChannels`.`Curve` AS `curveExecChannel`,
    `Devices`.`Id` AS `idDevice`,
    `Devices`.`Mac` AS `macDevice`,
    `Devices`.`Ip` AS `ipDevice`,
    `Devices`.`Name` AS `NameDevice`,
    `Devices`.`Block` AS `Bloc#Device`,
    `listSID`.`PKlistSID` AS `sidDevice`,
    `listUUID`.`PKlistUUID` AS `uuidDevice`,
    `listUUID`.`port` AS `portDevice`,
    `Object`.`Name` AS `NameObject`
from
    ((((((`ExecDeviceChannels`
join `ExecChannels` on
    ((`ExecDeviceChannels`.`ChannelId` = `ExecChannels`.`Id`)))
join `Devices` on
    ((`ExecDeviceChannels`.`DeviceId` = `Devices`.`Id`)))
join `listSID` on
    ((`Devices`.`PKlistSID` = `listSID`.`PKlistSID`)))
join `listUUID` on
    ((`Devices`.`PKlistUUID` = `listUUID`.`PKlistUUID`)))
join `Object` on
    ((`listSID`.`ObjectId` = `Object`.`Id`)))
join `DeviceMulticastAddresses` on
    ((`DeviceMulticastAddresses`.`DeviceId` = `Devices`.`Id`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListExecChannelsMulticastShot` AS
select
    `ExecChannels`.`Id` AS `IdExecChannels`,
    `ExecChannels`.`GlobalIndex` AS `IndexADLP_ExecChannel`,
    `DeviceMulticastAddresses`.`MultiCastAddress` AS `multicastExecChannel`,
    `Object`.`Name` AS `NameObject`
from
    ((((((`ExecDeviceChannels`
join `ExecChannels` on
    ((`ExecDeviceChannels`.`ChannelId` = `ExecChannels`.`Id`)))
join `Devices` on
    ((`ExecDeviceChannels`.`DeviceId` = `Devices`.`Id`)))
join `listSID` on
    ((`Devices`.`PKlistSID` = `listSID`.`PKlistSID`)))
join `listUUID` on
    ((`Devices`.`PKlistUUID` = `listUUID`.`PKlistUUID`)))
join `Object` on
    ((`listSID`.`ObjectId` = `Object`.`Id`)))
join `DeviceMulticastAddresses` on
    ((`DeviceMulticastAddresses`.`DeviceId` = `Devices`.`Id`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListExecDevices` AS
select
    `Devices`.`Id` AS `IdExecDevices`,
    `Devices`.`ConfigType` AS `ConfigType`,
    `Devices`.`Mac` AS `Mac`,
    `Devices`.`Ip` AS `Ip`,
    `Devices`.`Mask` AS `Mask`,
    `Devices`.`Gateway` AS `Gateway`,
    `Devices`.`Block` AS `Block`,
    `Devices`.`CreatedAt` AS `CreatedAt`,
    `Devices`.`CreatedBy` AS `CreatedBy`,
    `Devices`.`UpdatedAt` AS `UpdatedAt`,
    `Devices`.`UpdatedBy` AS `UpdatedBy`,
    `Devices`.`Name` AS `Name`,
    `Devices`.`DeviceType` AS `DeviceType`,
    `Devices`.`PKlistSID` AS `PKlistSID`,
    `Devices`.`PKlistUUID` AS `PKlistUUID`,
    `ExecDevices`.`BaseChannel` AS `BaseChannel`
from
    (`ExecDevices`
join `Devices` on
    ((`ExecDevices`.`DeviceId` = `Devices`.`Id`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListPuChannelsMulticastShot` AS
select
    distinct `Devices`.`Id` AS `IdDevice`,
    `PuGroupChannels`.`ChannelAdlpIndex` AS `IndexADLP_PuChannel`,
    `DeviceMulticastAddresses`.`MultiCastAddress` AS `multicastPuChannel`,
    `Object`.`Name` AS `NameObject`
from
    (((((`PuDeviceGroups`
join `PuGroupChannels` on
    ((`PuGroupChannels`.`GroupId` = `PuDeviceGroups`.`GroupId`)))
join `Devices` on
    ((`Devices`.`Id` = `PuDeviceGroups`.`DeviceId`)))
join `DeviceMulticastAddresses` on
    ((`DeviceMulticastAddresses`.`DeviceId` = `Devices`.`Id`)))
left join `listSID` on
    ((`listSID`.`PKlistSID` = `Devices`.`PKlistSID`)))
left join `Object` on
    ((`Object`.`Id` = `listSID`.`ObjectId`)))
where
    (`PuGroupChannels`.`ChannelAdlpIndex` > 0);

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `ListPuDevices` AS
select
    `Devices`.`Id` AS `IdPuDevices`,
    `Devices`.`ConfigType` AS `ConfigType`,
    `Devices`.`Mac` AS `Mac`,
    `Devices`.`Ip` AS `Ip`,
    `Devices`.`Mask` AS `Mask`,
    `Devices`.`Gateway` AS `Gateway`,
    `Devices`.`Block` AS `Block`,
    `Devices`.`CreatedAt` AS `CreatedAt`,
    `Devices`.`CreatedBy` AS `CreatedBy`,
    `Devices`.`UpdatedAt` AS `UpdatedAt`,
    `Devices`.`UpdatedBy` AS `UpdatedBy`,
    `Devices`.`Name` AS `Name`,
    `Devices`.`DeviceType` AS `DeviceType`,
    `Devices`.`PKlistSID` AS `PKlistSID`,
    `Devices`.`PKlistUUID` AS `PKlistUUID`,
    `PuDevices`.`Priority` AS `Priority`,
    `PuDevices`.`PictureSwitchTime` AS `PictureSwitchTime`,
    `PuDevices`.`PageCount` AS `PageCount`,
    `PuDevices`.`SwapX` AS `SwapX`,
    `PuDevices`.`SwapY` AS `SwapY`,
    `PuDevices`.`Brightness` AS `Brightness`,
    `PuDevices`.`BrightnessSleep` AS `BrightnessSleep`,
    `PuDevices`.`SleepTimeout` AS `SleepTimeout`
from
    (`PuDevices`
join `Devices` on
    ((`PuDevices`.`DeviceId` = `Devices`.`Id`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `PuChannelMap` AS
select
    `pd`.`DeviceId` AS `PuDeviceId`,
    `pu_mc`.`MultiCastAddress` AS `PuMulticastAddress`,
    `g`.`Id` AS `GroupId`,
    `g`.`Local` AS `GroupLocal`,
    `dg`.`Position` AS `GroupPosition`,
    `gc`.`Slot` AS `GroupSlot`,
    `gc`.`ChannelAdlpIndex` AS `GlobalIndex`,
    `ec`.`Id` AS `ExecChannelId`,
    `ec`.`Local` AS `ExecChannelLocal`,
    `ec`.`GlobalIndex` AS `ExecGlobalIndex`,
    `ec`.`Name` AS `ExecChannelName`,
    `edc`.`DeviceId` AS `ExecDeviceId`,
    `exec_mc`.`MultiCastAddress` AS `ExecMulticastAddress`
from
    (((((((`PuDevices` `pd`
join `PuDeviceGroups` `dg` on
    ((`dg`.`DeviceId` = `pd`.`DeviceId`)))
join `PuGroups` `g` on
    ((`g`.`Id` = `dg`.`GroupId`)))
join `PuGroupChannels` `gc` on
    (((`gc`.`GroupId` = `g`.`Id`)
        and (`gc`.`ChannelAdlpIndex` <> 0))))
join `ExecChannels` `ec` on
    ((`ec`.`GlobalIndex` = `gc`.`ChannelAdlpIndex`)))
join `ExecDeviceChannels` `edc` on
    ((`edc`.`ChannelId` = `ec`.`Id`)))
left join `DeviceMulticastAddresses` `pu_mc` on
    ((`pu_mc`.`DeviceId` = `pd`.`DeviceId`)))
left join `DeviceMulticastAddresses` `exec_mc` on
    ((`exec_mc`.`DeviceId` = `edc`.`DeviceId`)))
group by
    `exec_mc`.`DeviceId`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010002list$RUDevaice_ADL_DCon` AS
select
    `taypeDevices`.`PKtaypeDevices` AS `PKtaypeDevices`,
    `taypeDevices`.`Name` AS `Name`,
    `listtxtDCon`.`txtLent256` AS `txtLent256`
from
    (`taypeDevices`
join `listtxtDCon` on
    (((`taypeDevices`.`idtxtDCon_txt_name` = `listtxtDCon`.`indextxt`)
        and (`listtxtDCon`.`idlanguage` = 'RU'))))
where
    (`taypeDevices`.`Brend` = 'ADL');

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010003list$taypeParametr` AS
select
    `v03`.`itemParametr` AS `itemParametr`,
    `v03`.`NameParametr` AS `NameParametr`,
    `v03`.`typeValues` AS `typeValues`,
    `v03`.`soft_adlparam` AS `soft_adlparam`
from
    `taypeParametr` `v03`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010004list$Parametr` AS
select
    `taypeParametr`.`NameParametr` AS `NameParametr`,
    `listDiscreteValuesParametr`.`NameParametr` AS `Parametr`,
    `listDiscreteValuesParametr`.`soft_adlparam` AS `name_soft_adlparam`,
    `taypeParametr`.`itemParametr` AS `itemParametr`,
    `listDiscreteValuesParametr`.`indexParameterValues` AS `parameterValues`,
    `taypeParametr`.`typeValues` AS `typeValues`,
    `taypeParametr`.`lengthToValueInBytes` AS `lengthToValueInBytes`,
    `taypeParametr`.`VarDefParametr` AS `VarDefParametr`,
    `taypeParametr`.`VarDefParametridtxtDCon` AS `VarDefParametridtxtDCon`,
    `taypeParametr`.`structureSorting` AS `structureSorting`,
    `taypeParametr`.`FKtaypeObject` AS `FKtaypeObject`
from
    (`listDiscreteValuesParametr`
join `taypeParametr` on
    ((`listDiscreteValuesParametr`.`FKtaypeParametr` = `taypeParametr`.`itemParametr`)));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010011list$RUtxt` AS
select
    `listtxtDCon`.`indextxt` AS `indextxt`,
    `listtxtDCon`.`NameObject` AS `NameObject`,
    `listtxtDCon`.`txtLent008` AS `txtLent008`,
    `listtxtDCon`.`txtLent031` AS `txtLent031`,
    `listtxtDCon`.`txtLent128` AS `txtLent128`,
    `listtxtDCon`.`txtLent256` AS `txtLent256`
from
    `listtxtDCon`
where
    ((`listtxtDCon`.`idlanguage` = 2)
        and (`listtxtDCon`.`indextxt` >= 3000));

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010012insert$listtxtDCon` AS
select
    `l12`.`PKtxtDCon` AS `PKtxtDCon`,
    `l12`.`indextxt` AS `indextxt`,
    `l12`.`idlanguage` AS `idlanguage`,
    `l12`.`NameObject` AS `NameObject`,
    `l12`.`txtLent008` AS `txtLent008`,
    `l12`.`txtLent031` AS `txtLent031`,
    `l12`.`txtLent128` AS `txtLent128`,
    `l12`.`txtLent256` AS `txtLent256`
from
    `listtxtDCon` `l12`
order by
    `l12`.`indextxt`,
    `l12`.`idlanguage`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010021insert$taypeParametr` AS
select
    `tp`.`PKtaypeParametr` AS `PKtaypeParametr`,
    `tp`.`FKtaypeObject` AS `FKtaypeObject`,
    `tp`.`itemParametr` AS `itemParametr`,
    `tp`.`typeValues` AS `typeValues`,
    `tp`.`idtxtDCon` AS `idtxtDCon`,
    `tp`.`NameParametr` AS `NameParametr`,
    `tp`.`soft_adlparam` AS `soft_adlparam`,
    `tp`.`join_adlparam` AS `join_adlparam`,
    `tp`.`VarDefParametr` AS `VarDefParametr`,
    `tp`.`VarDefParametridtxtDCon` AS `VarDefParametridtxtDCon`,
    `tp`.`comment` AS `comment`,
    `tp`.`cText` AS `cText`,
    `tp`.`structureSorting` AS `structureSorting`
from
    `taypeParametr` `tp`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010221insert$DiscreteValuesParametr` AS
select
    `listDiscreteValuesParametr`.`PKNameParametr` AS `PKNameParametr`,
    `listDiscreteValuesParametr`.`FKtaypeParametr` AS `FKtaypeParametr`,
    `listDiscreteValuesParametr`.`indexParameterValues` AS `indexParameterValues`,
    `listDiscreteValuesParametr`.`idtxtDCon` AS `idtxtDCon`,
    `listDiscreteValuesParametr`.`NameParametr` AS `NameParametr`,
    `listDiscreteValuesParametr`.`soft_adlparam` AS `soft_adlparam`,
    `listDiscreteValuesParametr`.`SetVarForDiskret` AS `SetVarForDiskret`,
    `listDiscreteValuesParametr`.`comment` AS `comment`
from
    `listDiscreteValuesParametr`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010311insert$listOfDeviceParametrsDefSettings` AS
select
    `ldps`.`PKvarParametr` AS `PKvarParametr`,
    `ldps`.`FKtaypeDevices` AS `FKtaypeDevices`,
    `ldps`.`FKNameParametr` AS `FKNameParametr`,
    `ldps`.`indexValues` AS `indexValues`,
    `ldps`.`SetParametr` AS `SetParametr`,
    `ldps`.`idtxtDCon` AS `idtxtDCon`,
    `ldps`.`comment` AS `comment`,
    `ldps`.`structureSorting` AS `structureSorting`,
    `ldps`.`DateRec` AS `DateRec`
from
    `listOfDeviceParametrsDefSettings` `ldps`
order by
    `ldps`.`FKtaypeDevices`,
    `ldps`.`structureSorting`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010412insert$listUUID` AS
select
    `listUUID`.`PKlistUUID` AS `PKlistUUID`,
    `listUUID`.`SN` AS `SN`,
    `listUUID`.`FKlistSID` AS `FKlistSID`,
    `listUUID`.`NumBlock` AS `NumBlock`,
    `listUUID`.`FKtaypeDevices` AS `FKtaypeDevices`,
    `listUUID`.`idtxtDCon` AS `idtxtDCon`,
    `listUUID`.`MAC` AS `MAC`,
    `listUUID`.`IP` AS `IP`,
    `listUUID`.`port` AS `port`,
    `listUUID`.`comment` AS `comment`
from
    `listUUID`
order by
    `listUUID`.`FKlistSID`,
    `listUUID`.`FKtaypeDevices`,
    `listUUID`.`NumBlock`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00010511insert$listSID` AS
select
    `ls`.`PKlistSID` AS `PKlistSID`,
    `ls`.`NameObjSID` AS `NameObjSID`,
    `ls`.`idtxtDCon` AS `idtxtDCon`,
    `ls`.`comment` AS `comment`,
    `ls`.`DateRec` AS `DateRec`
from
    `listSID` `ls`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011211insert$taypeDevices` AS
select
    `v112`.`PKtaypeDevices` AS `PKtaypeDevices`,
    `v112`.`Name` AS `Name`,
    `v112`.`idtxtDCon_txt_name` AS `idtxtDCon_txt_name`,
    `v112`.`Brend` AS `Brend`,
    `v112`.`typeCodeUnit` AS `typeCodeUnit`,
    `v112`.`idtxtDCon_txt_note` AS `idtxtDCon_txt_note`,
    `v112`.`DateRec` AS `DateRec`
from
    `taypeDevices` `v112`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011311insert$taypeCodeUnit` AS
select
    `v113`.`typeCodeUnit` AS `typeCodeUnit`,
    `v113`.`Name` AS `Name`,
    `v113`.`comment` AS `comment`,
    `v113`.`idtxtDCon` AS `idtxtDCon`,
    `v113`.`DateRec` AS `DateRec`
from
    `taypeCodeUnit` `v113`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011411insert$taypeChannel` AS
select
    `v114`.`PKtaypeChannel` AS `PKtaypeChannel`,
    `v114`.`Name` AS `Name`,
    `v114`.`idtxtDCon` AS `idtxtDCon`,
    `v114`.`DateRec` AS `DateRec`
from
    `taypeChannel` `v114`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011711insert$listRulesRestrictions` AS
select
    `v117`.`PKlisRulesRestrictions` AS `PKlisRulesRestrictions`,
    `v117`.`Block` AS `Block`,
    `v117`.`Object` AS `Object`,
    `v117`.`comment` AS `comment`,
    `v117`.`txtRulesRestrictions` AS `txtRulesRestrictions`,
    `v117`.`DateRec` AS `DateRec`
from
    `listRulesRestrictions` `v117`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011811insert$taypeData` AS
select
    `i118`.`PKtaypeData` AS `PKtaypeData`,
    `i118`.`txt-PARAM_DATE_TYPE` AS `txt-PARAM_DATE_TYPE`,
    `i118`.`code-PARAM_DATE_TYPE` AS `code-PARAM_DATE_TYPE`,
    `i118`.`length-PARAM_DATE_TYPE` AS `length-PARAM_DATE_TYPE`,
    `i118`.`idtxtDCon` AS `idtxtDCon`,
    `i118`.`NameParametr` AS `NameParametr`,
    `i118`.`soft_adlparam` AS `soft_adlparam`,
    `i118`.`join_adlparam` AS `join_adlparam`,
    `i118`.`DateRec` AS `DateRec`
from
    `taypeData` `i118`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00011821list$taypeData` AS
select
    `i118`.`PKtaypeData` AS `PKtaypeData`,
    `i118`.`txt-PARAM_DATE_TYPE` AS `txt-PARAM_DATE_TYPE`,
    (
    select
        `d`.`txtLent031`
    from
        `listtxtDCon` `d`
    where
        ((`d`.`indextxt` = `i118`.`idtxtDCon`)
            and (`d`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))) AS `Context`
from
    `taypeData` `i118`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050011list$taypeDevices` AS
select
    `td`.`PKtaypeDevices` AS `PKtaypeDevices`,
    `td`.`Name` AS `Name`,
    `td`.`typeCodeUnit` AS `typeCodeUnit`,
    (
    select
        `d`.`txtLent031`
    from
        `listtxtDCon` `d`
    where
        ((`d`.`indextxt` = `td`.`idtxtDCon_txt_name`)
            and (`d`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))) AS `Context`
from
    `taypeDevices` `td`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050012list$SID` AS
select
    `ls`.`PKlistSID` AS `PKlistSID`,
    `ls`.`NameObjSID` AS `NameObjSID`,
    `ls`.`comment` AS `comment`,
    (
    select
        `d`.`txtLent031`
    from
        `listtxtDCon` `d`
    where
        ((`d`.`indextxt` = `ls`.`idtxtDCon`)
            and (`d`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))) AS `Context`
from
    `listSID` `ls`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050013list$taypeObject` AS
select
    `tOb`.`PKtaypeObject` AS `PKtaypeObject`,
    `tOb`.`DCon_adldev_object` AS `DCon_adldev_object`,
    `tOb`.`comment` AS `comment`,
    `tOb`.`DateRec` AS `DateRec`
from
    `taypeObject` `tOb`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050014list$taypeCodeUnit` AS
select
    `v113`.`typeCodeUnit` AS `typeCodeUnit`,
    `v113`.`Name` AS `Name`,
    `v113`.`comment` AS `comment`,
    (
    select
        `d`.`txtLent031`
    from
        `listtxtDCon` `d`
    where
        ((`d`.`indextxt` = `v113`.`idtxtDCon`)
            and (`d`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))) AS `Context`,
    `v113`.`DateRec` AS `DateRec`
from
    `taypeCodeUnit` `v113`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050110list$listtxtDCon` AS
select
    `ldc`.`indextxt` AS `indextxt`,
    `ldc`.`txtLent031` AS `txtLent031`
from
    `listtxtDCon` `ldc`
where
    (`ldc`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage'))
order by
    `ldc`.`indextxt`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050111list$listtxtDCon_object` AS
select
    `ldc`.`indextxt` AS `indextxt`,
    `ldc`.`txtLent031` AS `txtLent031`
from
    `listtxtDCon` `ldc`
where
    (((`ldc`.`indextxt` > 31000)
        or (`ldc`.`indextxt` between 10101 and 10200)
            or (`ldc`.`indextxt` = 10000))
        and (`ldc`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))
order by
    `ldc`.`txtLent031`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050112list$listtxtDCon_SID_object` AS
select
    `ldc`.`indextxt` AS `indextxt`,
    `ldc`.`txtLent031` AS `txtLent031`
from
    `listtxtDCon` `ldc`
where
    (((`ldc`.`indextxt` > 31000)
        or (`ldc`.`indextxt` between 10001 and 10100)
            or (`ldc`.`indextxt` = 10000))
        and (`ldc`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage')))
order by
    `ldc`.`txtLent031`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `v00050113list$listtxtDCon` AS
select
    `ldc`.`indextxt` AS `indextxt`,
    `ldc`.`txtLent031` AS `txtLent031`,
    `ldc`.`txtLent128` AS `txtLent128`,
    `ldc`.`txtLent256` AS `txtLent256`
from
    `listtxtDCon` `ldc`
where
    (`ldc`.`idlanguage` = `f00000002code$iniTabParametr`('bdMsgLanguage'))
order by
    `ldc`.`indextxt`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `view1` AS
select
    `ldc`.`PKtxtDCon` AS `PKtxtDCon`,
    `ldc`.`indextxt` AS `indextxt`,
    `ldc`.`idlanguage` AS `idlanguage`,
    `ldc`.`NameObject` AS `NameObject`,
    `ldc`.`txtLent008` AS `txtLent008`,
    `ldc`.`txtLent031` AS `txtLent031`,
    `ldc`.`txtLent128` AS `txtLent128`,
    `ldc`.`txtLent256` AS `txtLent256`
from
    `listtxtDCon` `ldc`;

CREATE OR REPLACE
ALGORITHM = UNDEFINED VIEW `view2` AS
select
    `ltdc`.`PKtxtDCon` AS `PKtxtDCon`,
    `ltdc`.`indextxt` AS `indextxt`,
    `ltdc`.`idlanguage` AS `idlanguage`,
    `ltdc`.`NameObject` AS `NameObject`,
    `ltdc`.`txtLent008` AS `txtLent008`,
    `ltdc`.`txtLent031` AS `txtLent031`,
    `ltdc`.`txtLent128` AS `txtLent128`,
    `ltdc`.`txtLent256` AS `txtLent256`,
    `ltdc`.`DateRec` AS `DateRec`
from
    `listtxtDCon` `ltdc`;

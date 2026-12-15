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

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00001101trigger$insertBeforeregObjectBD
	BEFORE
INSERT
    ON
    ConfigADLDCon70.iniTab$0011regObjectBD
	FOR EACH ROW
OBD:BEGIN
DECLARE tmpNameObj,
    tmpcodeAddFunction VARCHAR(255);

SET
tmpNameObj = NEW.NameObj,
          tmpcodeAddFunction = IF(NEW.codeAddFunction = 'Null', Null, NEW.codeAddFunction);

SET
NEW.NameObj = CONCAT(IFNULL(NEW.codeObjBDtype, 'I'),
                                IFNULL(NEW.codeObjBDnumberbd, '__'),
                                  IFNULL(NEW.codeObjBDgroup, '____'),
                                    IFNULL(NEW.codeObjBDidObj, '__'),
                                      IFNULL(NEW.codeObjBDfunction, '$'),
                                      IFNULL(tmpcodeAddFunction, ''),
                                        IFNULL(tmpNameObj, ''));
END OBD;

CREATE DEFINER = `robert` @`%` TRIGGER t00010101trigger$insertBeforetaypeParametr
	BEFORE
INSERT
    ON
    taypeParametr
	FOR EACH ROW
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010101';

DECLARE NameLong varchar(128) DEFAULT 't00010101trigger$insertBeforetaypeParametr';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER t00010102trigger$insertAftertaypeParametr
	AFTER
INSERT
    ON
    taypeParametr
	FOR EACH ROW
tp:
  BEGIN
    DECLARE NameShot varchar(50) DEFAULT 't00010102';

DECLARE NameLong varchar(128) DEFAULT 't00010102trigger$insertAftertaypeParametr';
# Вставка первой записи в таблицу listDiscreteValuesParametr (Список параметров и их значения в системе DCon) для совместимости
    INSERT
    listDiscreteValuesParametr
      SET
    FKtaypeParametr = NEW.itemParametr,
          indexParameterValues = 0,
          soft_adlparam = NEW.soft_adlparam;

CALL t00000004code$formalEndTransaction();
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00010103trigger$updateBeforetaypeParametr
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.taypeParametr
	FOR EACH ROW
 
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010103';

DECLARE NameLong varchar(128) DEFAULT 't00010103trigger$updateBeforetaypeParametr';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER t00010104trigger$updateAftertaypeParametr
	AFTER
UPDATE
    ON
    taypeParametr
	FOR EACH ROW
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010104';

DECLARE NameLong varchar(128) DEFAULT 't00010104trigger$updateAftertaypeParametr';
# Обновление записи в таблицу listDiscreteValuesParametr (Список параметров и их значения в системе DCon) для совместимости
    UPDATE
    listDiscreteValuesParametr
SET 
        NameParametr = NEW.NameParametr,
        soft_adlparam = NEW.soft_adlparam
WHERE
    FKtaypeParametr = NEW.itemParametr
    AND indexParameterValues = 0;

SET
@BDConfigADLDCon_MCG_C2 = CONCAT_WS (' ',
'OLD.FKtaypeObject =',
OLD.FKtaypeObject,
'NEW.itemParametr =',
NEW.itemParametr,
'NEW.NameParametr =',
NEW.NameParametr,
'NEW.soft_adlparam =',
NEW.soft_adlparam );

Call t00000001code$messages(5,
NameShot,
true,
false);

CALL t00000004code$formalEndTransaction();
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER t00010202trigger$insertAfterlistDiscreteValuesParametr
	AFTER
INSERT
    ON
    listDiscreteValuesParametr
	FOR EACH ROW
LDVP: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010202';

DECLARE NameLong varchar(128) DEFAULT 't00010202trigger$insertAfterlistDiscreteValuesParametr';
END LDVP;

CREATE DEFINER = `robert` @`%` TRIGGER t00010301trigger$insertBeforelistOfDeviceParametrsDefSettings
	BEFORE
INSERT
    ON
    listOfDeviceParametrsDefSettings
	FOR EACH ROW
LODPDS: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010301';

DECLARE NameLong varchar(128) DEFAULT 't00010301trigger$insertBeforelistOfDeviceParametrsDefSettings';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);
# Установка значения по умолчанию если не задано при вставке
 SET
NEW.SetParametr = IFNULL(NEW.SetParametr,
                          (SELECT dvp.SetVarForDiskret 
                            FROM listDiscreteValuesParametr dvp
                            WHERE NEW.indexValues = dvp.PKNameParametr
                                 AND NEW.FKNameParametr = dvp.FKtaypeParametr
                              ));
END LODPDS;

CREATE DEFINER = `robert` @`%` TRIGGER t00010302trigger$insertAfterlistOfDeviceParametrsDefSettings
	AFTER
INSERT
    ON
    listOfDeviceParametrsDefSettings
	FOR EACH ROW
LODPDS: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010302';

DECLARE NameLong varchar(128) DEFAULT 't00010302trigger$insertAfterlistOfDeviceParametrsDefSettings';

CALL t00000004code$formalEndTransaction();
END LODPDS;

CREATE DEFINER = `robert` @`%` TRIGGER t00010303trigger$updateBeforelistOfDeviceParametrsDefSettings
	BEFORE
UPDATE
    ON
    listOfDeviceParametrsDefSettings
	FOR EACH ROW
LODPDS: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010303';

DECLARE NameLong varchar(128) DEFAULT 't00010303trigger$updateBeforelistOfDeviceParametrsDefSettings';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
# Проверяем надо ли корректировать значения SetParametr
IF ((NEW.FKNameParametr <> OLD.FKNameParametr)
    OR
   (NEW.indexValues <> OLD.indexValues))
AND
   (IFNULL(NEW.SetParametr, 0) = IFNULL(OLD.SetParametr, 0)) THEN
# Установка значения по умолчанию если не задано
 SET
NEW.SetParametr = (
SELECT
    dvp.SetVarForDiskret
FROM
    listDiscreteValuesParametr dvp
WHERE
    NEW.indexValues = dvp.PKNameParametr
    AND NEW.FKNameParametr = dvp.FKtaypeParametr
                              );
END IF;
END LODPDS;

CREATE DEFINER = `robert` @`%` TRIGGER t00010304trigger$updateAfterlistOfDeviceParametrsDefSettings
	AFTER
UPDATE
    ON
    listOfDeviceParametrsDefSettings
	FOR EACH ROW
LODPDS: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010304';

DECLARE NameLong varchar(128) DEFAULT 't00010304trigger$updateAfterlistOfDeviceParametrsDefSettings';

CALL t00000004code$formalEndTransaction();
END LODPDS;

CREATE DEFINER = `robert` @`%` TRIGGER t00010401trigger$insertBeforelistUUID
	BEFORE
INSERT
    ON
    listUUID
	FOR EACH ROW
uuid: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010401';

DECLARE NameLong varchar(128) DEFAULT 't00010401trigger$insertBeforelistUUID';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

IF ISNULL(NEW.FKlistSID) THEN SET
@BDConfigADLDCon_MCG_C2 = 'FKlistSID' COLLATE utf8_general_ci;

Call t00000001code$messages(1,
NameShot,
true,
true);
END IF;

IF ISNULL(NEW.SN) THEN SET
@BDConfigADLDCon_MCG_C2 = 'SN' COLLATE utf8_general_ci;

Call t00000001code$messages(1,
NameShot,
true,
true);
END IF;

IF ISNULL(NEW.FKtaypeDevices) THEN SET
@BDConfigADLDCon_MCG_C2 = 'FKtaypeDevices' COLLATE utf8_general_ci;

Call t00000001code$messages(1,
NameShot,
true,
true);
END IF;
# по умолчанию для всех устройств ADLP порт = 20000; Если оно одно, то да, если на одном физическом устройстве их больше одного, то порты занимаются в порядке уменьшения
  SET
NEW.port = IFNULL(NEW.port, f00010413code$DevicesPort(NEW.SN)),
      NEW.NumBlock = IFNULL(NEW.NumBlock,(SELECT IFNULL(MAX(u.NumBlock), 0) FROM listUUID u WHERE u.FKlistSID = NEW.FKlistSID AND u.FKtaypeDevices = NEW.FKtaypeDevices)+ 1),
      NEW.idtxtDCon = IFNULL(NEW.idtxtDCon, 10000),
      NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = IFNULL(NEW.DateRec, NOW());

IF ISNULL(NEW.PKlistUUID) THEN 
       SET
NEW.PKlistUUID = ConfigADLDCon70.f00010411code$uuidGet (NEW.FKlistSID ,
NEW.SN ,
NEW.FKtaypeDevices );
END IF;
END uuid;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00010402trigger$insertAfterBeforelistUUID
	AFTER
INSERT
    ON
    ConfigADLDCon70.listUUID
	FOR EACH ROW
BEGIN
    DECLARE NameShot varchar(50) DEFAULT 't00010402';

DECLARE NameLong varchar(128) DEFAULT 't00010402trigger$insertAfterBeforelistUUID';

CALL t00000004code$formalEndTransaction();
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER t00010501trigger$insertBeforelistSID
	BEFORE
INSERT
    ON
    listSID
	FOR EACH ROW
lsid: BEGIN
 
DECLARE NameShot varchar(50) DEFAULT 't0001050';

DECLARE NameLong varchar(128) DEFAULT 't00010501trigger$insertBeforelistSID';

DECLARE RANDOMSID char(8);

DECLARE MD5SID char(2);

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);
# Получения идентификатора системы
 
IF ISNULL(NEW.PKlistSID) THEN 
  SET
RANDOMSID = HEX(RANDOM_BYTES(3));

SET
MD5SID = LPAD(HEX(MD5(RANDOMSID)), 2, '0');

SET
NEW.PKlistSID = CONCAT(RANDOMSID, MD5SID);
END IF;

SET
NEW.idtxtDCon = IFNULL(NEW.idtxtDCon, 10000),
    NEW.regWebUser = @BDConfigADLDCon_regWebUser,
    NEW.DateRec = IFNULL(NEW.DateRec, NOW());
END lsid;

CREATE DEFINER = `robert` @`%` TRIGGER t00010502trigger$insertAfterlistSID
	AFTER
INSERT
    ON
    listSID
	FOR EACH ROW
lsid: BEGIN
    DECLARE NameShot varchar(50) DEFAULT 't00010502';

DECLARE NameLong varchar(128) DEFAULT 't00010502trigger$insertAfterlistSID';

CALL t00000004code$formalEndTransaction();
END lsid;

CREATE DEFINER = `robert` @`%` TRIGGER t00010602trigger$insertAfteriniTab
	AFTER
INSERT
    ON
    iniTab
	FOR EACH ROW
it: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010602';

DECLARE NameLong varchar(128) DEFAULT 't00010602trigger$insertAfteriniTab';

CALL t00010611code$iniTabCopyiniTabMemory();
END it;

CREATE DEFINER = `robert` @`%` TRIGGER t00010604trigger$updateAfteriniTab
	AFTER
UPDATE
    ON
    iniTab
	FOR EACH ROW
it: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010604';

DECLARE NameLong varchar(128) DEFAULT 't00010604trigger$updateAfteriniTab';

CALL t00010611code$iniTabCopyiniTabMemory();
END it;

CREATE DEFINER = `robert` @`%` TRIGGER t00010606trigger$deleteAfteriniTab
	AFTER
DELETE
    ON
    iniTab
	FOR EACH ROW
it: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00010606';

DECLARE NameLong varchar(128) DEFAULT 't00010606trigger$deleteAfteriniTab';

CALL t00010611code$iniTabCopyiniTabMemory();
END it;

CREATE DEFINER = `robert` @`%` TRIGGER t00011101trigger$insertBeforelistConfigDirect
	BEFORE
INSERT
    ON
    iniTabcmdExecutive
	FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011101';

DECLARE NameLong varchar(128) DEFAULT 't00011101trigger$insertBeforelistConfigDirect';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.ExecutionCommand = 'WAIT';
# При создании записи команда может иметь значения только - ждат комманды на выплонения
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011102trigger$insertAfterlistConfigDirect
	AFTER
INSERT
    ON
    iniTabcmdExecutive
	FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011102';

DECLARE NameLong varchar(128) DEFAULT 't00011102trigger$insertAfterlistConfigDirect';

INSERT
    logBDConfigADL SET
     sNameProc = NameShot,
     sNameProcTXT = NameLong, 
     indextxt = NULL,
     `comment` = 'archive - history of actions with records',
     `log` = '';

CALL t00000004code$formalEndTransaction();
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011103trigger$updateBeforelistConfigDirect
	BEFORE
UPDATE
    ON
    iniTabcmdExecutive
	FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011103';

DECLARE NameLong varchar(128) DEFAULT 't00011103trigger$updateBeforelistConfigDirect';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
EC: BEGIN 
    CASE
    # Если команда уже выполнялось – то переводиться в состояния ждать
      WHEN OLD.ExecutionCommand = 'OK' THEN SET
    NEW.ExecutionCommand = 'WAIT';
# Если команда выполнит – то переводиться в состояния ждать и начинается обработка
WHEN OLD.ExecutionCommand = 'OK'
AND NEW.ExecutionCommand = 'RUN' THEN SET
NEW.ExecutionCommand = 'WAIT';

LEAVE EC;
# Если команда стадии выполнения – обработка не проводиться
WHEN NEW.ExecutionCommand = 'WAIT' THEN LEAVE lcd;
ELSE LEAVE lcd;
END CASE;
END EC;
# DESING - При обработке любая процедура указывает состояние прохождение команды
# Если выполнено не сто процентов проходит отмена команды 
  IF ExecutionStatus < 255 THEN LEAVE lcd;
END IF;
# В конце обработки всегда указывается состояние 'OK'
  SET
NEW.ExecutionCommand = 'OK';
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011104trigger$updateAfterlistConfigDirect
	AFTER
UPDATE
    ON
    `iniTabcmdExecutive` FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011104';

DECLARE NameLong varchar(128) DEFAULT 't00011104trigger$updateAfterlistConfigDirect';

CALL t00000004code$formalEndTransaction();
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011105trigger$deleteBeforelistConfigDirect
	BEFORE
DELETE
    ON
    iniTabcmdExecutive
	FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011105';

DECLARE NameLong varchar(128) DEFAULT 't00011105trigger$deleteBeforelistConfigDirect';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011106trigger$deleteAfterlistConfigDirect
	AFTER
DELETE
    ON
    `iniTabcmdExecutive` FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011106';

DECLARE NameLong varchar(128) DEFAULT 't00011106trigger$deleteAfterlistConfigDirect';

CALL t00000004code$formalEndTransaction();
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011201trigger$insertBeforetaypeDevices
	BEFORE
INSERT
    ON
    taypeDevices
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011201';

DECLARE NameLong varchar(128) DEFAULT 't00011201trigger$insertBeforetaypeDevices';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END td;

CREATE DEFINER = `robert` @`%` TRIGGER t00011202trigger$insertAftertaypeDevices
	AFTER
INSERT
    ON
    taypeDevices
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011202';

DECLARE NameLong varchar(128) DEFAULT 't00011202trigger$insertAftertaypeDevices';

CALL t00000004code$formalEndTransaction();
END td;

CREATE DEFINER = `robert` @`%` TRIGGER t00011203trigger$updateBeforetaypeDevices
	BEFORE
UPDATE
    ON
    taypeDevices
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011203';

DECLARE NameLong varchar(128) DEFAULT 't00011203trigger$updateBeforetaypeDevices';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END td;

CREATE DEFINER = `robert` @`%` TRIGGER t00011204trigger$updateAftertaypeDevices
	AFTER
UPDATE
    ON
    taypeDevices
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011204';

DECLARE NameLong varchar(128) DEFAULT 't00011204trigger$updateAftertaypeDevices';

CALL t00000004code$formalEndTransaction();
END td;

CREATE DEFINER = `robert` @`%` TRIGGER t00011205trigger$deleteBeforetaypeDevices
	BEFORE
DELETE
    ON
    taypeDevices
	FOR EACH ROW
lcd: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011205';

DECLARE NameLong varchar(128) DEFAULT 't00011205trigger$deleteBeforetaypeDevices';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END lcd;

CREATE DEFINER = `robert` @`%` TRIGGER t00011206trigger$deleteAftertaypeDevices
	AFTER
DELETE
    ON
    taypeDevices
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011206';

DECLARE NameLong varchar(128) DEFAULT 't00011206trigger$deleteAftertaypeDevices';

CALL t00000004code$formalEndTransaction();
END td;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011301trigger$insertBeforetaypeCodeUnit
	BEFORE
INSERT
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011301';

DECLARE NameLong varchar(128) DEFAULT 't00011301trigger$insertBeforetaypeCodeUnit';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011302trigger$insertAftertaypeCodeUnit
	AFTER
INSERT
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011302';

DECLARE NameLong varchar(128) DEFAULT 't00011302trigger$insertAftertaypeCodeUnit';

CALL t00000004code$formalEndTransaction();
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011303trigger$updateBeforetaypeCodeUnit
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011303';

DECLARE NameLong varchar(128) DEFAULT 't00011303trigger$updateBeforetaypeCodeUnit';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011304trigger$updateAftertaypeCodeUnit
	AFTER
UPDATE
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011304';

DECLARE NameLong varchar(128) DEFAULT 't00011304trigger$updateAftertaypeCodeUnit';

CALL t00000004code$formalEndTransaction();
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011305trigger$deleteBeforetaypeCodeUnit
	BEFORE
DELETE
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011305';

DECLARE NameLong varchar(128) DEFAULT 't00011305trigger$deleteBeforetaypeCodeUnit';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011306trigger$deleteAftertaypeCodeUnit
	AFTER
DELETE
    ON
    ConfigADLDCon70.taypeCodeUnit
	FOR EACH ROW
tcu: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011306';

DECLARE NameLong varchar(128) DEFAULT 't00011306trigger$deleteAftertaypeCodeUnit';

CALL t00000004code$formalEndTransaction();
END tcu;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011401trigger$insertBeforetaypeChannel
	BEFORE
INSERT
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011401';

DECLARE NameLong varchar(128) DEFAULT 't00011401trigger$insertBeforetaypeChannel';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011402trigger$insertAftertaypeChannel
	AFTER
INSERT
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011402';

DECLARE NameLong varchar(128) DEFAULT 't00011402trigger$insertAftertaypeChannel';

CALL t00000004code$formalEndTransaction();
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011403trigger$updateBeforetaypeChannel
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011403';

DECLARE NameLong varchar(128) DEFAULT 't00011403trigger$updateBeforetaypeChannel';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011404trigger$updateAftertaypeChannel
	AFTER
UPDATE
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011404';

DECLARE NameLong varchar(128) DEFAULT 't00011404trigger$updateAftertaypeChannel';

CALL t00000004code$formalEndTransaction();
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011405trigger$deleteBeforetaypeChannel
	BEFORE
DELETE
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011405';

DECLARE NameLong varchar(128) DEFAULT 't00011405trigger$deleteBeforetaypeChannel';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011406trigger$deleteAftertaypeChannel
	AFTER
DELETE
    ON
    ConfigADLDCon70.taypeChannel
	FOR EACH ROW
tch: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011406';

DECLARE NameLong varchar(128) DEFAULT 't00011406trigger$deleteAftertaypeChannel';

CALL t00000004code$formalEndTransaction();
END tch;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011501trigger$insertBeforetaypeObject
	BEFORE
INSERT
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011501';

DECLARE NameLong varchar(128) DEFAULT 't00011501trigger$insertBeforetaypeObject';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011502trigger$insertAftertaypeObject
	AFTER
INSERT
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011502';

DECLARE NameLong varchar(128) DEFAULT 't00011502trigger$insertAftertaypeObject';

CALL t00000004code$formalEndTransaction();
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011503trigger$updateBeforetaypeObject
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011503';

DECLARE NameLong varchar(128) DEFAULT 't00011503trigger$updateBeforetaypeObject';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011504trigger$updateAftertaypeObject
	AFTER
UPDATE
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011504';

DECLARE NameLong varchar(128) DEFAULT 't00011504trigger$updateAftertaypeObject';

CALL t00000004code$formalEndTransaction();
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011505trigger$deleteBeforetaypeObject
	BEFORE
DELETE
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011505';

DECLARE NameLong varchar(128) DEFAULT 't00011505trigger$deleteBeforetaypeObject';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011505trigger$deleteBeforetaypeParametr
	BEFORE
DELETE
    ON
    ConfigADLDCon70.taypeParametr
	FOR EACH ROW
tpr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011505';

DECLARE NameLong varchar(128) DEFAULT 't00011505trigger$deleteBeforetaypeParametr';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END tpr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011506trigger$deleteAftertaypeObject
	AFTER
DELETE
    ON
    ConfigADLDCon70.taypeObject
	FOR EACH ROW
tob: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011506';

DECLARE NameLong varchar(128) DEFAULT 't00011506trigger$deleteAftertaypeObject';

CALL t00000004code$formalEndTransaction();
END tob;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011506trigger$deleteAftertaypeParametr
	AFTER
DELETE
    ON
    ConfigADLDCon70.taypeParametr
	FOR EACH ROW
tpr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011506';

DECLARE NameLong varchar(128) DEFAULT 't00011506trigger$deleteAftertaypeParametr';

CALL t00000004code$formalEndTransaction();
END tpr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011601trigger$insertBeforelisttxtDCon
	BEFORE
INSERT
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011601';

DECLARE NameLong varchar(128) DEFAULT 't00011601trigger$insertBeforelisttxtDCon';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011602trigger$insertAfterlisttxtDCon
	AFTER
INSERT
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011602';

DECLARE NameLong varchar(128) DEFAULT 't00011602trigger$insertAfterlisttxtDCon';

CALL t00000004code$formalEndTransaction();
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011603trigger$updateBeforelisttxtDCon
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011603';

DECLARE NameLong varchar(128) DEFAULT 't00011603trigger$updateBeforelisttxtDCon';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011604trigger$updateAfterlisttxtDCon
	AFTER
UPDATE
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011604';

DECLARE NameLong varchar(128) DEFAULT 't00011604trigger$updateAfterlisttxtDCon';

CALL t00000004code$formalEndTransaction();
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011605trigger$deleteBeforelisttxtDCon
	BEFORE
DELETE
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011605';

DECLARE NameLong varchar(128) DEFAULT 't00011605trigger$deleteBeforelisttxtDCon';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011606trigger$deleteAfterlisttxtDCon
	AFTER
DELETE
    ON
    ConfigADLDCon70.listtxtDCon
	FOR EACH ROW
txt: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011606';

DECLARE NameLong varchar(128) DEFAULT 't00011606trigger$deleteAfterlisttxtDCon';

CALL t00000004code$formalEndTransaction();
END txt;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011701trigger$insertBeforelistRulesRestrictions
	BEFORE
INSERT
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011701';

DECLARE NameLong varchar(128) DEFAULT 't00011701trigger$insertBeforelistRulesRestrictions';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);

SET
NEW.regWebUser = @BDConfigADLDCon_regWebUser,
      NEW.DateRec = NOW();
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011702trigger$insertAfterlistRulesRestrictions
	AFTER
INSERT
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011702';

DECLARE NameLong varchar(128) DEFAULT 't00011702trigger$insertAfterlistRulesRestrictions';

CALL t00000004code$formalEndTransaction();
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011703trigger$updateBeforelistRulesRestrictions
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011703';

DECLARE NameLong varchar(128) DEFAULT 't00011703trigger$updateBeforelistRulesRestrictions';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
#
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011704trigger$updateAfterlistRulesRestrictions
	AFTER
UPDATE
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011704';

DECLARE NameLong varchar(128) DEFAULT 't00011704trigger$updateAfterlistRulesRestrictions';

CALL t00000004code$formalEndTransaction();
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011705trigger$deleteBeforelistRulesRestrictions
	BEFORE
DELETE
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011705';

DECLARE NameLong varchar(128) DEFAULT 't00011705trigger$deleteBeforelistRulesRestrictions';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011706trigger$deleteAfterlistRulesRestrictions
	AFTER
DELETE
    ON
    ConfigADLDCon70.listRulesRestrictions
	FOR EACH ROW
lrr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011706';

DECLARE NameLong varchar(128) DEFAULT 't00011706trigger$deleteAfterlistRulesRestrictions';

CALL t00000004code$formalEndTransaction();
END lrr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011801trigger$insertBeforetaypeData
	BEFORE
INSERT
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011801';

DECLARE NameLong varchar(128) DEFAULT 't00011801trigger$insertBeforetaypeData';

CALL t00000003code$formalBegTransaction(NameLong ,
2 /*INSERT*/
,
NEW.DateRec);
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011802trigger$insertAftertaypeData
	AFTER
INSERT
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
tp:
  BEGIN
    DECLARE NameShot varchar(50) DEFAULT 't00011802';

DECLARE NameLong varchar(128) DEFAULT 't00011802trigger$insertAftertaypeData';

CALL t00000004code$formalEndTransaction();
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011803trigger$updateBeforetaypeData
	BEFORE
UPDATE
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011803';

DECLARE NameLong varchar(128) DEFAULT 't00011803trigger$updateBeforetaypeData';

CALL t00000003code$formalBegTransaction(NameLong ,
4 /*UPDATE*/
,
OLD.DateRec);
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011804trigger$updateAftertaypeData
	AFTER
UPDATE
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
tp: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011804';

DECLARE NameLong varchar(128) DEFAULT 't00011804trigger$updateAftertaypeData';

CALL t00000004code$formalEndTransaction();
END tp;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011805trigger$deleteBeforetaypeData
	BEFORE
DELETE
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
tpr: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't000118105';

DECLARE NameLong varchar(128) DEFAULT 't00011805trigger$deleteBeforetaypeData';

CALL t00000003code$formalBegTransaction(NameLong ,
8 /*DELETE*/
,
OLD.DateRec);
END tpr;

CREATE DEFINER = `robert` @`%` TRIGGER ConfigADLDCon70.t00011806trigger$deleteAftertaypeData
	AFTER
DELETE
    ON
    ConfigADLDCon70.taypeData
	FOR EACH ROW
td: BEGIN
  DECLARE NameShot varchar(50) DEFAULT 't00011806';

DECLARE NameLong varchar(128) DEFAULT 't00011806trigger$deleteAftertaypeData';

CALL t00000004code$formalEndTransaction();
END td;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER trg_devicegroups_bi
            BEFORE
INSERT
    ON
    DeviceGroups
            FOR EACH ROW
            BEGIN
                SET
    NEW.CreatedAt = UTC_TIMESTAMP();

SET
NEW.UpdatedAt = UTC_TIMESTAMP();

SET
NEW.CreatedBy = COALESCE(@app_user, USER());

SET
NEW.UpdatedBy = COALESCE(@app_user, USER());
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER trg_devicegroups_bu
            BEFORE
UPDATE
    ON
    DeviceGroups
            FOR EACH ROW
            BEGIN
                SET
    NEW.UpdatedAt = UTC_TIMESTAMP();

SET
NEW.UpdatedBy = COALESCE(@app_user, USER());

SET
NEW.CreatedAt = OLD.CreatedAt;

SET
NEW.CreatedBy = OLD.CreatedBy;
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER trg_devices_bi
                    BEFORE
INSERT
    ON
    Devices
                    FOR EACH ROW
                    BEGIN
                        SET
    NEW.CreatedAt = UTC_TIMESTAMP();

SET
NEW.UpdatedAt = UTC_TIMESTAMP();

SET
NEW.CreatedBy = COALESCE(@app_user, USER());

SET
NEW.UpdatedBy = COALESCE(@app_user, USER());
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER trg_devices_bu
                    BEFORE
UPDATE
    ON
    Devices
                    FOR EACH ROW
                    BEGIN
                        SET
    NEW.UpdatedAt = UTC_TIMESTAMP();

SET
NEW.UpdatedBy = COALESCE(@app_user, USER());

SET
NEW.CreatedAt = OLD.CreatedAt;

SET
NEW.CreatedBy = OLD.CreatedBy;
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER `tr_DeviceMulticastAddresses_AfterDelete`
AFTER
DELETE
    ON
    `DeviceMulticastAddresses`
FOR EACH ROW
BEGIN
    CALL `sp_ObjectMulticast_Release`(OLD.`DeviceId`,
    OLD.`MultiCastAddress`);
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER `tr_DeviceMulticastAddresses_AfterInsert`
AFTER
INSERT
    ON
    `DeviceMulticastAddresses`
FOR EACH ROW
BEGIN
    CALL `sp_ObjectMulticast_Assign`(NEW.`DeviceId`,
    NEW.`MultiCastAddress`);
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER `tr_DeviceMulticastAddresses_AfterUpdate`
AFTER
UPDATE
    ON
    `DeviceMulticastAddresses`
FOR EACH ROW
BEGIN
    IF NOT (OLD.`DeviceId` <=> NEW.`DeviceId`)
    OR NOT (OLD.`MultiCastAddress` <=> NEW.`MultiCastAddress`) THEN
        CALL `sp_ObjectMulticast_Release`(OLD.`DeviceId`,
    OLD.`MultiCastAddress`);

CALL `sp_ObjectMulticast_Assign`(NEW.`DeviceId`,
NEW.`MultiCastAddress`);
END IF;
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER `tr_ObjectMulticastAddresses_BeforeInsert`
BEFORE
INSERT
    ON
    `ObjectMulticastAddresses`
FOR EACH ROW
BEGIN
    IF NEW.DeviceID IS NOT NULL THEN
        IF EXISTS (
    SELECT
        1
    FROM
        `ObjectMulticastAddresses`
    WHERE
        `MulticastAddress` = NEW.MulticastAddress
        AND `DeviceID` IS NOT NULL
        ) THEN
            SIGNAL SQLSTATE '45000'
                SET
    MYSQL_ERRNO = 1644,
                    MESSAGE_TEXT = 'MULTICAST_ADDRESS_ALREADY_IN_USE';
END IF;
END IF;
END;

CREATE DEFINER = `serviceEngeneer` @`%` TRIGGER `tr_Object_AfterInsert_Multicast`
AFTER
INSERT
    ON
    `Object`
FOR EACH ROW
BEGIN
    DECLARE vThird INT DEFAULT 1;

DECLARE vFourth INT DEFAULT 0;

WHILE vThird <= 40 DO
        SET
vFourth = 0;

WHILE vFourth <= 255 DO
            INSERT
    INTO
    `ObjectMulticastAddresses`
                (`ObjectID`,
    `MulticastAddress`,
    `DeviceID`)
VALUES (
                NEW.Id,
                CONCAT('239.251.', vThird, '.', vFourth),
                NULL
            );

SET
vFourth = vFourth + 1;
END WHILE;

SET
vThird = vThird + 1;
END WHILE;
END;

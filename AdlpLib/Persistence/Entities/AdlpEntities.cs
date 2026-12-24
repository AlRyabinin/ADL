// EF Core entities for the existing ADL database schema.
// Keep these properties aligned with AdlpSchemaSql.cs.
#nullable enable
using System;
using System.Collections.Generic;

namespace AdlpLib.Persistence.Entities;

public sealed class DeviceEntity
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ConfigType { get; set; } = string.Empty;
    public string DeviceType { get; set; } = string.Empty;
    public string? PkListSid { get; set; }
    public ListSidEntity? SidRecord { get; set; }
    public string? PkListUuid { get; set; }
    public ListUuidEntity? UuidRecord { get; set; }
    public string Mac { get; set; } = string.Empty;
    public string Ip { get; set; } = string.Empty;
    public string Mask { get; set; } = string.Empty;
    public string Gateway { get; set; } = string.Empty;
    public int Block { get; set; }
    public DateTime? CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public sealed class PuDeviceEntity
{
    public long DeviceId { get; set; }
    public int Priority { get; set; }
    public int PictureSwitchTime { get; set; }
    public int PageCount { get; set; }
    public int SwapX { get; set; }
    public int SwapY { get; set; }
    public int Brightness { get; set; }
    public int BrightnessSleep { get; set; }
    public int SleepTimeout { get; set; }
}

public sealed class PuChannelEntity
{
    public long Id { get; set; }
    public int Local { get; set; }
    public string Name { get; set; } = string.Empty;
    public int AdlpIndex { get; set; }
    public int Type { get; set; }
}

public sealed class PuDeviceChannelEntity
{
    public long DeviceId { get; set; }
    public long ChannelId { get; set; }
    public int Position { get; set; }
}

public sealed class PuGroupEntity
{
    public long Id { get; set; }
    public int Local { get; set; }
    public int AdlpIndex { get; set; }
}

public sealed class PuDeviceGroupEntity
{
    public long DeviceId { get; set; }
    public long GroupId { get; set; }
    public int Position { get; set; }
}

public sealed class PuGroupChannelEntity
{
    public long GroupId { get; set; }
    public int ChannelAdlpIndex { get; set; }
    public int Slot { get; set; }
}

public sealed class PuPictureEntity
{
    public long Id { get; set; }
    public int Local { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class PuDevicePictureEntity
{
    public long DeviceId { get; set; }
    public long PictureId { get; set; }
    public int Position { get; set; }
}

public sealed class PuButtonEntity
{
    public long Id { get; set; }
    public int Local { get; set; }
    public int Page { get; set; }
    public int LocalChannel { get; set; }
    public int PosX { get; set; }
    public int PosY { get; set; }
    public int Icon { get; set; }
    public int Color { get; set; }
}

public sealed class PuDeviceButtonEntity
{
    public long DeviceId { get; set; }
    public long ButtonId { get; set; }
    public int Position { get; set; }
}

public sealed class PuButtonChannelEntity
{
    public long DeviceId { get; set; }
    public long ButtonId { get; set; }
    public int ChannelLocal { get; set; }
}

public sealed class ExecDeviceEntity
{
    public long DeviceId { get; set; }
    public string BaseChannel { get; set; } = string.Empty;
}

public sealed class ExecStreamEntity
{
    public long Id { get; set; }
    public int StreamIndex { get; set; }
    public string Protocol { get; set; } = string.Empty;
    public int Universe { get; set; }
    public int Address { get; set; }
}

public sealed class ExecDeviceStreamEntity
{
    public long DeviceId { get; set; }
    public long StreamId { get; set; }
    public int Position { get; set; }
}

public sealed class ExecChannelEntity
{
    public long Id { get; set; }
    public int Local { get; set; }
    public int GlobalIndex { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Control { get; set; } = string.Empty;
    public bool Wide { get; set; }
    public int Patch { get; set; }
    public int Preheat { get; set; }
    public int LimitValue { get; set; }
    public int Curve { get; set; }
    public int SwitchDelay { get; set; }
}

public sealed class ExecDeviceChannelEntity
{
    public long DeviceId { get; set; }
    public long ChannelId { get; set; }
    public int Position { get; set; }
}

public sealed class ExecChannelStreamEntity
{
    public long DeviceId { get; set; }
    public long ChannelId { get; set; }
    public int StreamIndex { get; set; }
}

public sealed class AuditContextEntity
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class NetGateDeviceEntity
{
    public long DeviceId { get; set; }
    public int ConveyorCount { get; set; }
}

public sealed class NetGateConveyorEntity
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public int Local { get; set; }
    public string SourceAProtocol { get; set; } = string.Empty;
    public int SourceAUniverse { get; set; }
    public string SourceBProtocol { get; set; } = string.Empty;
    public int SourceBUniverse { get; set; }
    public string SourceCProtocol { get; set; } = string.Empty;
    public int SourceCUniverse { get; set; }
    public string DestinationProtocol { get; set; } = string.Empty;
    public int DestinationUniverse { get; set; }
    public int SourceSelect { get; set; }
    public int SumType { get; set; }
    public int Frequency { get; set; }
    public bool Recordable { get; set; }
    public bool Timeouted { get; set; }
    public bool RdmEnabled { get; set; }
    public int SumBFrom { get; set; }
    public int SumBTo { get; set; }
    public int SumCFrom { get; set; }
    public int SumCTo { get; set; }
}

public sealed class NetGateChannelEntity
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public int Local { get; set; }
    public string Name { get; set; } = string.Empty;
    public int AdlpIndex { get; set; }
}

public sealed class NetGatePictureEntity
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public int Local { get; set; }
    public int Picture { get; set; }
    public int FadeIn { get; set; }
    public int FadeOut { get; set; }
    public int Mux1 { get; set; }
    public int Mux2 { get; set; }
    public int Mux3 { get; set; }
    public int Mux4 { get; set; }
}

public sealed class DeviceGroupEntity
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime? CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public sealed class DeviceGroupDeviceEntity
{
    public long GroupId { get; set; }
    public long DeviceId { get; set; }
    public int Position { get; set; }
}

public sealed class DeviceMulticastAddressEntity
{
    public long DeviceId { get; set; }

    public string MultiCastAddress { get; set; } = string.Empty;
}

public sealed class DeviceMulticastSubscriptionEntity
{
    public long DeviceId { get; set; }

    public string MulticastAddress { get; set; } = string.Empty;
}

public sealed class ListSidEntity
{
    public string PkListSid { get; set; } = string.Empty;

    public string NameObjSid { get; set; } = string.Empty;

    public int IdTxtDCon { get; set; }

    public int? ObjectId { get; set; }

    public ObjectEntity? ObjectRecord { get; set; }

    public string? Comment { get; set; }

    public string RegWebUser { get; set; } = string.Empty;

    public DateTime? DateRec { get; set; }

    public DateTime DateRecOn { get; set; }
}

public sealed class ObjectEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RegWebUser { get; set; } = string.Empty;
    public DateTime? DateRec { get; set; }
    public DateTime DateRecOn { get; set; }
}

public sealed class ListUuidEntity
{
    public string PkListUuid { get; set; } = string.Empty;

    public string? Sn { get; set; }

    public string FkListSid { get; set; } = string.Empty;

    public int FkTypeDevices { get; set; }

    public int? NumBlock { get; set; }

    public int IdTxtDCon { get; set; }

    public string? Mac { get; set; }

    public string? Ip { get; set; }

    public int? Port { get; set; }

    public string? Comment { get; set; }

    public string RegWebUser { get; set; } = string.Empty;

    public DateTime? DateRec { get; set; }

    public DateTime DateRecOn { get; set; }
}

public sealed class TaypeDeviceEntity
{
    public int PkTaypeDevices { get; set; }

    public string Name { get; set; } = string.Empty;

    public int IdTxtDConTxtName { get; set; }

    public string? Brend { get; set; }

    public string TypeCodeUnit { get; set; } = string.Empty;

    public int? IdTxtDConTxtNote { get; set; }

    public string RegWebUser { get; set; } = string.Empty;

    public DateTime? DateRec { get; set; }

    public DateTime DateRecOn { get; set; }
}

/// <summary>Общая запись параметра протокола для всех поддерживаемых типов устройств.</summary>
public sealed class DeviceParameterEntity
{
    /// <summary>Уникальный идентификатор параметра.</summary>
    public long Id { get; set; }
    /// <summary>Индекс параметра в спецификации протокола.</summary>
    public int Index { get; set; }
    /// <summary>Тип объекта, к которому относится параметр: DEVICE, CHANNEL, GROUP и т. д.</summary>
    public string ObjectType { get; set; } = "DEVICE";
    /// <summary>Тип данных параметра.</summary>
    public string DataType { get; set; } = string.Empty;
    /// <summary>Имя свойства в JSON.</summary>
    public string JsonName { get; set; } = string.Empty;
    /// <summary>Человекочитаемое название параметра.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Допустимый диапазон или перечень значений параметра.</summary>
    public string ValueRange { get; set; } = string.Empty;
    /// <summary>Идентификатор записи с описанием параметра.</summary>
    public int DescriptionId { get; set; }
    /// <summary>Описание параметра.</summary>
    public DeviceParameterDescriptionEntity Description { get; set; } = null!;
    /// <summary>Поддержка чтения параметра через GET.</summary>
    public bool? CanGet { get; set; }
    /// <summary>Поддержка записи параметра через SET.</summary>
    public bool? CanSet { get; set; }
    /// <summary>Наличие параметра в спецификации dc96.</summary>
    public bool IsPresentDc96 { get; set; }
    /// <summary>Наличие параметра в спецификации dim220.</summary>
    public bool IsPresentDim220 { get; set; }
    /// <summary>Наличие параметра в спецификации ikb.</summary>
    public bool IsPresentIkb { get; set; }
    /// <summary>Наличие параметра в спецификации pixelgate.</summary>
    public bool IsPresentPixelgate { get; set; }
    /// <summary>Наличие параметра в спецификации mobigate.</summary>
    public bool IsPresentMobigate { get; set; }
    /// <summary>Наличие параметра в спецификации netgate.</summary>
    public bool IsPresentNetgate { get; set; }
    /// <summary>Наличие параметра в спецификации netgate8.</summary>
    public bool IsPresentNetgate8 { get; set; }
    /// <summary>Наличие параметра в спецификации pictgate.</summary>
    public bool IsPresentPictgate { get; set; }
    /// <summary>Наличие параметра в спецификации pu24.</summary>
    public bool IsPresentPu24 { get; set; }
    /// <summary>Наличие параметра в спецификации pu6.</summary>
    public bool IsPresentPu6 { get; set; }
}

/// <summary>Справочник текстовых описаний параметров.</summary>
public sealed class DeviceParameterDescriptionEntity
{
    /// <summary>Уникальный числовой идентификатор описания.</summary>
    public int Id { get; set; }
    /// <summary>Текст описания параметра.</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>Язык текста описания, например РУ.</summary>
    public string Language { get; set; } = "РУ";
}

/// <summary>Плоская модель каталога параметров для интерфейса редактирования.</summary>
public sealed class DeviceParameterCatalogRow
{
    public int Index { get; set; }
    public string ObjectType { get; set; } = "DEVICE";
    public string DataType { get; set; } = string.Empty;
    public string JsonName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ValueRange { get; set; } = string.Empty;
    public bool? CanGet { get; set; }
    public bool? CanSet { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Language { get; set; } = "РУ";
    public bool IsPresentDc96 { get; set; }
    public bool IsPresentDim220 { get; set; }
    public bool IsPresentIkb { get; set; }
    public bool IsPresentPixelgate { get; set; }
    public bool IsPresentMobigate { get; set; }
    public bool IsPresentNetgate { get; set; }
    public bool IsPresentNetgate8 { get; set; }
    public bool IsPresentPictgate { get; set; }
    public bool IsPresentPu24 { get; set; }
    public bool IsPresentPu6 { get; set; }
}

public sealed class UserEntity
{
    /// <summary>
    /// Идентификатор пользователя.
    /// </summary>
    public uint Id { get; set; }

    /// <summary>
    /// Логин пользователя.
    /// </summary>
    public string Login { get; set; } = string.Empty;

    /// <summary>
    /// Хеш пароля.
    /// </summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Фамилия, имя, отчество.
    /// </summary>
    public string FIO { get; set; } = string.Empty;

    /// <summary>
    /// Дата создания пользователя.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Дата последнего изменения пользователя.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Права пользователя.
    /// </summary>
    public ICollection<UserPermissionEntity> Permissions { get; set; }
        = new List<UserPermissionEntity>();
}

/// <summary>
/// Право, назначенное пользователю.
/// </summary>
public sealed class UserPermissionEntity
{
    /// <summary>
    /// Идентификатор записи.
    /// </summary>
    public uint Id { get; set; }

    /// <summary>
    /// Идентификатор пользователя.
    /// </summary>
    public uint UserId { get; set; }

    /// <summary>
    /// Код разрешения.
    /// </summary>
    public string PermissionCode { get; set; } = string.Empty;

    /// <summary>
    /// Пользователь, которому назначено право.
    /// </summary>
    public UserEntity User { get; set; } = null!;
}

/// <summary>Разрешённый диапазон MAC-адресов, выделенный ADL Electronics Ltd.</summary>
public sealed class MacAddressRangeEntity
{
    /// <summary>Идентификатор диапазона.</summary>
    public int Id { get; set; }

    /// <summary>Название диапазона.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Тип выделения IEEE, например MA-S.</summary>
    public string AssignmentType { get; set; } = string.Empty;

    /// <summary>Префикс выделения в человекочитаемом виде.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Начальный MAC-адрес в виде 48-битного числа.</summary>
    public long StartAddress { get; set; }

    /// <summary>Конечный MAC-адрес в виде 48-битного числа.</summary>
    public long EndAddress { get; set; }

    /// <summary>Признак участия диапазона в фильтрации.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Дополнительное описание диапазона.</summary>
    public string Description { get; set; } = string.Empty;
}

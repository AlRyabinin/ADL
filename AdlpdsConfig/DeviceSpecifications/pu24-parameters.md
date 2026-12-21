# PU24: параметры конфигурации ADLPDS 7

Профиль параметров пульта **PU24** (`adl006`, 24/48 каналов, 24 группы, 24 картины)
для `GET_PARAM` / `SET_PARAM` и сопутствующих статусов. Описание — по исходникам
`devices/dc/adl_stm32f4_adlp7` (ядро 7.0.2.2), с учётом двух аппаратных вариантов:

- **PU24 ч/б** — 24 канала, 24 группы, 24 картины, без экранных настроек и без
  кнопок цветного ПУ;
- **PU24 цветной** — 48 каналов, 24 группы, 24 картины, 96 кнопок, экранные
  настройки, синхронизация времени.

В прошивке оба варианта создают сетевой тип `"PU"`; `PU24` — обозначение модели
в конфигураторе/эмуляции. В статусе ориентируйтесь на тип и наличие кнопок.

## 1. Кратко о блоке

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `PU` (в исходниках; `PU24` — модель/эмуляция) |
| Capability | `BLOCKCAP_CTRL` (`0x0010`) |
| Каналы управления | 24 (ч/б), 48 (цветной), `local = 1..N` |
| Группы | 24, в каждой до 100 каналов |
| Картины | 24, хранятся по 512 байт |
| Кнопки | 96 только у цветного |
| Потоки | отдельного объекта `STREAM` нет; поток локальных картин — `DevicePictureStream` |

Пульт не является исполнительным устройством: `ChannelIndex` здесь — **номер
управляемого канала ADLDC**, а не вычисляемый базовый канал. Поэтому `ChannelIndex`
у PU24 можно и нужно задавать (в отличие от IKB, где он read-only).

## 2. Идентификатор параметра

```text
object_type : u8   // 1=DEVICE, 2=CHANNEL, 4=GROUP, 5=PICTURE, 100=CONTROL_BUTTON
index       : u16  // 1-based: канал 1..24/48, группа 1..24, картина 1..24, кнопка 1..96
param       : u16  // код параметра
```

## 3. DEVICE (объект 1)

`index = 0`.

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 0 | `CoreVersion` | `STR` | ✅ | — | Версия ядра ADLPDS. |
| 1 | `DeviceName` | `STR` | ✅ | ✅ | Имя устройства, до 31 байта; хранится в `device_params.name`. |
| 2 | `DeviceBlock` | `U16` | ✅ | ✅ | Номер блока. |
| 3 | `DeviceNetIP` | `U32` | ✅ | ✅ | IPv4 в сетевом порядке байт. |
| 4 | `DeviceNetMask` | `U32` | ✅ | ✅ | Маска. |
| 5 | `DeviceNetGateway` | `U32` | ✅ | ✅ | Шлюз. |
| 6 | `DeviceNetMAC` | `RAW[6]` | ✅ | ✅ | MAC-адрес. |
| 7 | `DeviceConfiguration` | `U8` | ✅ | ✅ | Служебный: запись `0` — применить/сохранить. См. §8. |
| 8 | `DeviceUUID` | `RAW[16]` | ✅ | ✅ | UUID. |
| 9 | `DeviceFirmware` | `U8` | ✅ | ✅ | Флаг запроса прошивки, не сохранение. См. §8. |
| 30 | `DevicePriority` | `U8` | ✅ | ✅ | Приоритет пульта, допустимо `1..254`; `0` и `255` отклоняются. |
| 32 | `DevicePictureSwitchTime` | `U16` | ✅ | ✅ | Время перехода между картинами, мс; диапазон не проверяется. |
| 33 | `DevicePictureStream` | `U32` | ✅ | ✅ | Упакованный StreamId потока локальных картин. |
| 34 | `DevicePictureFrameTime` | `U16` | ✅ | ✅ | Период кадров, мс; принимается `20..1000`, иначе значение не меняется. |
| 35 | `DeviceSystemId` | `U32` | ✅ | ✅ | Номер системы ADLP. |
| 36 | `DeviceTimeRequest` | `U8` | ✅ | ✅ | Запрос синхронизации времени; **только цветной PU24**. |
| 37 | `DeviceLocation` | `STR` | ❌ | ❌ | Не реализовано. |
| 80 | `DeviceArtnetNet2Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 2.x. |
| 81 | `DeviceArtnetNet10Enabled` | `U8` | ✅ | ✅ | Включение Art-Net 10.x. |
| 82 | `DeviceArtnetNet2Address` | `U32` | ✅ | ✅ | IP Art-Net 2.x. |
| 83 | `DeviceArtnetNet2Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 2.x. |
| 84 | `DeviceArtnetNet10Address` | `U32` | ✅ | ✅ | IP Art-Net 10.x. |
| 85 | `DeviceArtnetNet10Netmask` | `U32` | ✅ | ✅ | Маска Art-Net 10.x. |
| 120 | `DevicePageCount` | `U8` | ✅ | ✅ | Число страниц, `1..4`; **только цветной**. |
| 121 | `DeviceTouchscreenSwapX` | `U8` | ✅ | ✅ | Инверсия X тача, `0/1`; только цветной. |
| 122 | `DeviceTouchscreenSwapY` | `U8` | ✅ | ✅ | Инверсия Y тача, `0/1`; только цветной. |
| 123 | `DeviceBrightness` | `U8` | ✅ | ✅ | Яркость, `20..100` %; только цветной. |
| 124 | `DeviceBrightnessSleep` | `U8` | ✅ | ✅ | Яркость сна, `0..100` %; только цветной. |
| 125 | `DeviceSleepTimeout` | `U16` | ✅ | ✅ | Время до сна, `0..120` с; только цветной. |
| 128 | `DeviceStatusTransport` | `U8` | ✅ | ✅ | `0` — broadcast, `1` — multicast. |
| 129 | `DeviceStatusMulticastAddress` | `U32` | ✅ | ✅ | Своя группа рассылки статусов; `0` — нет. |
| 200 | `IgmpAddress` | `U32` | ✅ | ✅ | IGMP-подписка; объект `IGMP`, `index = 1..32`. |

`DeviceStartChannel` (31) у PU24 **не реализован**: базовый канал не используется,
номера каналов — это целевые глобальные каналы ADLDC.

Все IPv4-адреса (`3/4/5`, `82/84`, `129`, `200`) — `U32` в сетевом порядке байт.

## 4. CHANNEL (объект 2)

`index = 1..24` для ч/б, `1..48` для цветного PU24.

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 10 | `ChannelName` | `STR` | ✅ | ✅ | Имя кнопки/канала, до 31 байта windows-1251. |
| 11 | `ChannelIndex` | `U16` | ✅ | ✅ | Целевой глобальный номер канала ADLDC; `0` — не задан. |
| 16 | `ChannelType` | `U8` | ✅ | ✅ | `0` — нет, `1` — канал, `2` — группа, `3` — локальная картина. При загрузке значения `>3` сбрасываются в «нет». |

Остальные коды канала (`ChannelControl`, `ChannelStreamId`, `ChannelPatch`,
`ChannelWide`, `ChannelCurve`, `ChannelPreheat`, `ChannelLimit`,
`ChannelSwitchDelay`) для PU24 не реализованы: это параметры исполнительных
устройств, а не пульта.

## 5. GROUP (объект 4)

`index = 1..24`.

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|:---:|---|
| 50 | `GroupIndex` | `U16` | ✅ | ✅ | Глобальный номер группы; `0` — локальная группа. |
| 51..150 | слоты 1..100 | `U16` | ✅ | ✅ | Номера каналов ADLDC в группе; `0` — пустой слот. |

Внутри группы ровно **100** слотов. Коды 51..150 — рабочий диапазон; коды
151..1100 общий обработчик формально принимает, но `get_channel`/`set_index`
выходят за массив и не дают результата. Используйте только 51..150.

## 6. PICTURE (объект 5)

`index = 1..24`.

| Код | Имя | Тип | GET | SET | Назначение |
|---:|---|---|:---:|---|
| 90 | `PictureName` | `STR` | ✅ | ✅ | Имя локальной картины, до 31 байта. |

В текущей прошивке исправлено чтение `PictureName` (раньше GET ошибочно брал
имя канала с тем же индексом). Остальные коды 91..98 (`PictureTriggerPresetWrite`,
`PictureFadeIn/Out`, `PicturePreset`, `PictureMux1..4`) в PU24 не реализованы.
Сами изображения (512 байт) в параметрах не передаются; см. backup.

## 7. CONTROL_BUTTON (объект 100), только цветной PU24

`index = 1..96`.

| Код | Имя | Тип | GET | SET | Назначение / ограничения |
|---:|---|---|:---:|:---:|---|
| 100 | `ControlButtonPage` | `U8` | ✅ | ✅ | Страница, обычно `1..4` (`DevicePageCount`). |
| 101 | `ControlButtonLocal` | `U16` | ✅ | ✅ | Локальный канал PU24 (`1..48`). |
| 102 | `ControlButtonPosX` | `U16` | ✅ | ✅ | Координата X. |
| 103 | `ControlButtonPosY` | `U16` | ✅ | ✅ | Координата Y. |
| 104 | `ControlButtonIcon` | `U8` | ✅ | ✅ | Номер иконки/картинки кнопки. |
| 105 | `ControlButtonColor` | `U8` | ✅ | ✅ | Номер цвета из набора. |

Значения кнопок прошивка не валидирует по диапазонам; сеттер теперь корректно
возвращает успех (раньше запись применялась, но `on_param_set` возвращал `false`).
Для ч/б PU24 объекта `CONTROL_BUTTON` нет.

## 8. Финализация записи

1. Записать параметры.
2. Последним полем записать `DeviceConfiguration = 0` (`U8`, `DEVICE`).

`DeviceConfiguration=0` применяет конфигурацию и запускает отложенное сохранение.
`DeviceFirmware=0` — **не** команда сохранения, а флаг запроса прошивки; MCP
`finalize=true` теперь добавляет только `DeviceConfiguration=0`.

`DevicePriority` и изменения групп/кнопок без финализации могут не попасть во
flash; записывайте `DeviceConfiguration=0` после набора.

## 9. Что PU24 отправляет в статусах

| Поле | Код | Содержимое |
|---|---:|---|
| Базовый статус | — | `type = "PU"`, `uuid`, `block`, `system_id`, `capability = CTRL`, флаги запросов. |
| `STATUS_FIELD_OWNER` | 6 | Приоритет владения и маски каналов по блокам. |
| `STATUS_FIELD_GLOBAL_GROUPS` | 8 | Состояния глобальных групп (индекс, статус). |
| `STATUS_FIELD_DIAG` | 15 | `status_multicast_address`, `status_transport`, `igmp_count`, `devices_count`. |

`STATUS_FIELD_CONTROL` в текущей прошивке не формируется (вызов
`append_control_status_field` закомментирован); `EXEC`, `DIM_*`, `TIMESYNC`
пульт не отправляет.

## 10. Backup

Для PU24 используются отдельные наборы секций для ч/б и цветного варианта.
Старые секции сохранены на своих индексах, новые (`GROUPS`, `IGMP`) добавлены
в конец.

**Цветной PU24**

| № | Тип | Блоков | Размер блока | Что внутри |
|---:|---|---:|---:|---|
| 1 | `DEVICE` | 1 | 116 | IP/MAC/UUID/block/Art-Net и флаги |
| 2 | `CONTROL` | 1 | 72 | приоритет, поток/время картин, страницы, яркость, сон |
| 3 | `CONTROL_CH` | 48 | 52 | имя, тип, целевой канал |
| 4 | `PICTURES` | 24 | 712 | 512 байт изображения + имя + запас |
| 5 | `CONTROL_BT` | 96 | 48 | страница, локальный канал, позиция, иконка, цвет |
| 6 | `GROUPS` | 24 | 218 | глобальный индекс + 100 каналов |
| 7 | `IGMP` | 1 | 140 | transport, own address, 32 подписки |

Итого 29 752 байта данных.

**Ч/б PU24**

| № | Тип | Блоков | Размер блока |
|---:|---|---:|---:|
| 1 | `DEVICE` | 1 | 116 |
| 2 | `CONTROL` | 1 | 72 |
| 3 | `CONTROL_CH` | 24 | 52 |
| 4 | `PICTURES` | 24 | 712 |
| 5 | `GROUPS` | 24 | 218 |
| 6 | `IGMP` | 1 | 140 |

Итого 23 896 байт данных.

Старые бэкапы:

- старый ч/б (4 секции) совместим: секции 1–4 читаются как раньше, групп/IGMP
  в нём не было;
- старый цветной (5 секций) совместим: кнопки остаются в секции 5, но в старом
  файле `CONTROL_CH` было только 24 канала — каналы 25–48 при восстановлении
  не изменятся.

Секции `DEVICE`/`CONTROL`/`CONTROL_CH`/`PICTURES`/`GROUPS` пишут значения в
постоянную память; для применения к работающему пульту обычно нужна
перезагрузка. `IGMP` применяется сразу через `adlp_ApplyIgmpParams`.

## 11. Примеры

```text
adlp_read_device_params device="PU:1"
adlp_read_params device="PU:1" requests=[
  {"object":"device","code":"DevicePriority"},
  {"object":"device","code":"DevicePictureSwitchTime"},
  {"object":"device","code":"DevicePageCount"},
  {"object":"device","code":"DeviceBrightness"}
]
```

Чтение каналов/групп/картин:

```text
adlp_read_params device="PU:1" requests=[
  {"object":"channel","index":1,"code":"ChannelName"},
  {"object":"channel","index":1,"code":"ChannelIndex"},
  {"object":"channel","index":1,"code":"ChannelType"},
  {"object":"group","index":1,"code":"GroupIndex"},
  {"object":"group","index":1,"code":"GroupChannelStart"},
  {"object":"picture","index":1,"code":"PictureName"}
]
```

Запись канала, группы и картины:

```text
adlp_write_params device="PU:1" finalize=false verify=true fields=[
  {"object":"channel","index":1,"code":"ChannelName","value":"Ложа 1"},
  {"object":"channel","index":1,"code":"ChannelIndex","value":"25"},
  {"object":"channel","index":1,"code":"ChannelType","value":"1"},
  {"object":"group","index":1,"code":"GroupIndex","value":"0"},
  {"object":"group","index":1,"code":"GroupChannelStart","value":"25"},
  {"object":"picture","index":1,"code":"PictureName","value":"Антракт"},
  {"object":"device","code":"DeviceConfiguration","value":"0"}
]
```

Сырые идентификаторы:

```text
DEVICE  30 = U8 5                 // приоритет
DEVICE  32 = U16 5000             // переход картин, мс
DEVICE  34 = U16 100              // период кадра, 20..1000
CHANNEL 1 10 = STR "Ложа 1"
CHANNEL 1 11 = U16 25             // целевой канал ADLDC
CHANNEL 1 16 = U8 1               // тип: канал
GROUP   1 50 = U16 0              // локальная группа
GROUP   1 51 = U16 25             // первый канал группы
PICTURE 1 90 = STR "Антракт"
DEVICE  7  = U8 0                 // применить/сохранить
```

## 12. Ограничения и известные особенности

- **`DeviceStartChannel` не поддерживается.** `DeviceName` поддерживается и хранится в
  `device_params.name`.
- **`ChannelIndex` у PU24 — записываемый целевой канал**, а не вычисляемый
  `base + local - 1`. У IKB всё наоборот: там `ChannelIndex` read-only.
- **`ChannelType` не валидируется при SET**; значения вне `0..3` при загрузке
  превращаются в «нет».
- **Группы**: только 100 слотов (`51..150`); код `1100` и промежуточные
  «лишние» коды не дают данных.
- **`PictureName` GET** в старых прошивках мог возвращать имя канала; в текущих
  исходниках исправлено.
- **Кнопки** есть только у цветного PU24; сеттер исправлен, но значения
  (страница/иконка/цвет) не проверяются.
- **`DevicePictureFrameTime`** вне `20..1000` игнорируется, SET при этом может
  вернуть успех.
- **`DevicePriority`**: `0` и `255` не принимаются.
- **`STATUS_FIELD_CONTROL` не отправляется**; не ждите его в статусе PU24.
- **Backup**: старый цветной бэкап содержит только 24 control-канала; новые —
  48. Группы и IGMP появились в новых файлах.

## 13. Источники

- `devices/dc/adl_stm32f4_adlp7/source/adlp/pu24_clr.cpp` — цветной PU24, экранные
  параметры и кнопки.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/pu24_bw.cpp` — ч/б PU24.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_control.cpp/.h` — приоритет,
  страницы, яркость, сон, сохранение каналов/групп.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_device_settings.cpp` — общие
  DEVICE-параметры, Art-Net, backup-секции.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/devices/pu.cpp` — каналы,
  группы, картины.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/modules/control_mini.cpp` —
  параметры каналов/групп, время картин.
- `devices/dc/adl_stm32f4_adlp7/libraries/adlpds7/core/extensions/local_picture.h` —
  `DevicePictureStream`/`DevicePictureFrameTime`.
- `devices/dc/adl_stm32f4_adlp7/source/adlp/adl006_config.h` — структуры и размеры
  секций.
- `core/adlpds7_cs/AdlpLib/LiveConfig/LiveConfigCodec.cs` — эталонный набор
  чтения/записи ПУ в .NET-конфигураторе.

## 14. Статус проверки

**Живой PU24 цветной (2026-12-07):** `ADL006CLR`, UUID
`34325550-0000-…-0001`, block 1, MAC `00:12:9B:96:12:09`, 48 каналов
(owner: блоки 1–2 по 24), 24 группы, 96 кнопок. Изначально был на `.198`
(конфликт с DIM220), переведён на `.197`.

- Версия до обновления — `1.0.1`; удалённо через MCP залита свежая сборка
  `ADL006CLR-1.0.2.2` от 2026-12-07 (228 112 байт, CRC `2321126600`),
  обновление завершено без несовпадения типа. После перезагрузки DETECT:
  `ADL006CLR` `1.0.2.2`.
- `DeviceName` — SET/GET `PU24` (OK).
- `PictureName` (объект 5): `GET` возвращает `STR`; при именах каналов
  `Канал 1`/`Канал 2` имена картин пустые — подтверждение исправления
  (раньше GET отдавал имя канала).
- `CONTROL_BUTTON` (объект 100, кнопка 1): прочитаны page=1, local=37,
  posX=15, posY=0, icon=0, color=0; SET `ControlButtonIcon=0` вернул успех
  и подтвердился чтением.
- Backup: поддержан, 7 секций (цветной вариант):
  `DEVICE` 116, `CONTROL` 72, `CONTROL_CH` 48×52, `PICTURES` 24×712,
  `CONTROL_BT` 96×48, `GROUPS` 24×218, `IGMP` 140; `completedOk=true`.
- Транспорт статусов на `.197` — broadcast (`DeviceStatusTransport=0`,
  multicast-адрес `0`), приоритет 5, страниц 1, яркость 100.

- Матрица составлена по исходникам 1.0.2.2; свежая сборка ADL006CLR —
  0 ошибок (Keil, 21 с).
- Осталось проверить: restore из backup с новыми секциями `GROUPS`/`IGMP`,
  полный перебор групп 51..150, запись `PictureName`.

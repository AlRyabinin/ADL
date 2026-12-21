# MOBIGATE: параметры конфигурации ADLPDS 7

Профиль гейта **MOBIGATE** (`stm32_mobilegate`, плата
`net_gate_mobile_v3.PDF`: 4 DMX + 2 RS-485 Modbus) для `GET_PARAM` /
`SET_PARAM`, 4 gate-конвейеров и backup. Live-проверка: **2026-12-09**,
`MOBIGATE 1.0.1.13`, block 1, `192.168.1.202`.

## 1. Кратко

| Свойство | Значение |
|---|---|
| Сетевой тип (`status.type`) | `MOBIGATE` |
| Прошивка live | `MOBIGATE 1.0.1.13` |
| Gate-конвейеры | 4 (`CONFIG_COUNT_CHANNEL`), live `GateConveyorCount = 4` |
| Порты | 4 DMX + 2 RS-485 Modbus (схема `net_gate_mobile_v3`) |
| Backup | 5 секций: DEVICE/HARDWARE/ADLP/GATE_CH/IGMP |
| EEPROM | I2C **24C04** (512 Б), 1-байтная адресация, страница 16 Б |

## 2. Важно: `hardware_params.type` и старый EEPROM

Устройство пришло с прошивкой **без ADLP**; после заливки базовой
`MOBIGATE 1.0.1.3` в EEPROM остался старый `hardware_params.type =
TYPE_GATE_MCHS` (1 канал). Из-за этого:

- `GateConveyorCount = 1`;
- в веб-заголовке было `ADL DMX Net Gate МЧС`;
- `DeviceBlock = 0`, `DeviceName` пустое, шлюз `192.168.0.1`.

Исправлено восстановлением одной секции `HARDWARE` (32 байта):
`mode = GATE_SOFTWARE_MODE_FULL (1)`, `type = TYPE_GATE4 (0)`.
Enum типов: `0=GATE4, 1=MCHS, 2=DALI, 3=MCHS2, 4=DownLynx, 5=GATE2,
6=Mobile2`. Для платы с 4 DMX используется `GATE4`; после перезагрузки
`GateConveyorCount` стал 4, веб-заголовок — `ADL DMX Net Gate`.

## 2.1. EEPROM: 24C04, 512 байт (1.0.1.7 … 1.0.1.13)

Плата несёт **24C04** (512 Б), а не 24C64, как предполагал драйвер:
- адресация **1 байт**, старшие биты адреса — в адресе устройства
  (`0xA0 | (offset >> 8) << 1`);
- страница записи **16 байт** (у 24C32/64 — 32).

Симптомы до исправления: `MemSize` урезался до 255, всё выше 255 байт
молча не читалось и не писалось, IP/имя/шлюз/каналы/IGMP сбрасывались в
default `192.168.0.200`, переживал только HARDWARE-блок.

Что сделано:
- **1.0.1.7** — `ee_PrepareWrite`/`ee_WritePrepared`/`ee_Write` возвращают
  `bool`; `cfg_write_block()` при отказе не обновляет CRC и запись
  повторяется; пауза 40 мс после страницы, опрос 100 Гц.
- **1.0.1.10** — автоопределение чипа: проба 2-байтной адресации, при
  NACK переход на 1-байтную и определение размера по страницам
  (24C02/04/08/16); на экране при загрузке выводилась диагностика
  (`EE <MemSize> <2-байт> <маска страниц>` / `D <биты DEVICE> ...`).
  Подтвердилось: `EE 0200 0 02` — 24C04, 512 байт.
- **1.0.1.11** — раскладка ужата под 512 Б (см. §4): убраны `spare` из
  DEVICE/ADLP, `pictures` из ADLP, IGMP 32→8 подписок, `spare[10]` из
  канала, HW_CACHE в EEPROM не пишется. Запись режется по границе
  страницы 16 Б. В коде `static_assert(CONFIG_SIZE <= 512)`.
- **1.0.1.12** — при записи параметров конвейера через ADLP
  `onConfigChanged()` сначала забирает изменения из ядра
  (`sync_config_channels()`), потом выталкивает прошивку в ядро; иначе
  свежезаписанные значения затирались старыми из `channel_params`.
- **1.0.1.13** — убран диагностический экран при загрузке.

Кнопки. Плата этой ревизии — PE11–PE14; 1.0.1.4 с PB0/PB1 неверна.
Итоговая карта, сверху вниз:

| Пин | Кнопка | В меню |
|---|---|---|
| PE14 | LEFT | вверх/prev |
| PE13 | ENTER | вход |
| PE12 | EXIT | выход |
| PE11 | RIGHT | вниз/next |

Проверено: IP, имя, шлюз, номер блока, каналы и IGMP-подписка переживают
и передёргивание питания, и обновление прошивки по ADLP.

## 3. Live-параметры

- `DeviceName = "MOBIGATE"`, `DeviceBlock = 1`.
- `DeviceNetIP = 192.168.1.202`, маска `255.255.255.0`,
  шлюз `192.168.1.1`.
- `DeviceStatusTransport = 0` (broadcast), multicast address 0.
- `GateConveyorCount = 4`; конвейеры 1–4:

| Канал | SourceA | Destination | SourceSelect | SumType |
|---:|---|---|---|---|
| 1 | `acn:1` | `dmx:0` | A | MAX |
| 2 | `acn:2` | `dmx:1` | A | MAX |
| 3 | `acn:3` | `dmx:2` | A | MAX |
| 4 | `acn:4` | `dmx:3` | A | MAX |

`GateConveyorFrequency = 44` на всех каналах — это **пассивная частота
DMX-выхода**, а не настройка; запись 0 не применяется (read-only).

## 4. Backup

| № | Тип | Блоков | Размер | Итого |
|---:|---|---:|---:|---:|
| 1 | `DEVICE` | 1 | 130 | 130 |
| 2 | `HARDWARE` | 1 | 32 | 32 |
| 3 | `ADLP` | 1 | 44 | 44 |
| 4 | `GATE_CH` | 4 | 28 | 112 |
| 5 | `IGMP` | 1 | 44 | 44 |

Итого 362 байта данных; `.adlb` — 768 байт. Раскладка в EEPROM (490 Б):

| Блок | Смещение | Данные | +заголовок |
|---|---:|---:|---:|
| HARDWARE | 0 | 32 | 48 |
| ADLP | 48 | 44 | 60 |
| DEVICE | 108 | 130 | 146 |
| GATE_CH ×4 | 254 | 28 | 176 |
| IGMP | 430 | 44 | 60 |

Полный `adlp_backup_info(download_data=true)` / `adlp_backup_save` /
`adlp_backup_inspect` / `adlp_backup_restore(confirm=true, verify=true)`
прошли: `verified=true`, `mismatches=[]`. Эталон:
`firmware/mobigate-1.0.1.13-final.adlb`.

## 5. IGMP/multicast live

Проверено записью:

- `DeviceStatusTransport = 1` (multicast);
- `DeviceStatusMulticastAddress = 239.251.1.4` (`0xEFFB0104`);
- `IgmpAddress` slot 1 = `239.251.1.1` (`0xEFFB0101`).

Статус показал `status_transport=multicast`, `igmp_count=1`. После теста
настройка очищена (`transport=0`, multicast 0, slot 1 = 0), устройство
оставлено в broadcast.

## 6. Образ

`firmware/MOBIGATE-1.0.1.13-20261209.adlfw` (и `.hex`/`.bin`/`.alf`).
Базовая прошивка 1.0.1.11 заливалась программатором (устройство было
недоступно), 1.0.1.12/1.0.1.13 — уже по ADLP. Настройки при обновлении
по ADLP сохраняются.

Диагностика EEPROM доступна и без экрана, через read-only параметры
DEVICE: `130` — состояние (MemSize, адресация, маска страниц, последний
статус I2C), `131` — валидность блока DEVICE, `132` — счётчики записи.

Связанное: [gates-igmp.md](gates-igmp.md), [netgate-parameters.md](netgate-parameters.md).

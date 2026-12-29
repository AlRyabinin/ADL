using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AdlpLib.Core.Packet.Backup
{
    public enum BackupSectionType
    {
        BACKUP_DATA_SECTION_UNKNOWN    = 0x00,
        BACKUP_DATA_SECTION_DEVICE     = 0x01,
        BACKUP_DATA_SECTION_CHANNELS   = 0x02,
        BACKUP_DATA_SECTION_GROUPS     = 0x03,
        BACKUP_DATA_SECTION_STREAMS    = 0x04,
        BACKUP_DATA_SECTION_CONTROL    = 0x05,
        BACKUP_DATA_SECTION_EXEC       = 0x06,
        BACKUP_DATA_SECTION_ADLP       = 0x07, // Íàñòð. èñï. óñòðîéñòâà
        BACKUP_DATA_SECTION_CONTROL_CH = 0x08, // Óïðàâëåíèå
        BACKUP_DATA_SECTION_EXEC_CH    = 0x09, // Èñï. óñòðîéñòâà
        BACKUP_DATA_SECTION_RACKS      = 0x0A, // Ïîëêè
        BACKUP_DATA_SECTION_PICTURES   = 0x0B, // Êàðòèíû
        BACKUP_DATA_SECTION_CONTROL_BT = 0x0C, // Êíîïêè
        BACKUP_DATA_SECTION_GATE_CH    = 0x0D, // Êàíàë ãåéòà
        BACKUP_DATA_SECTION_HARDWARE   = 0x0E, // Àïïàðàòíûå íàñòðîéêè
        BACKUP_DATA_SECTION_INDIGO_CH  = 0x0F, // Êàíàë ãåéòà èíäèãî
        BACKUP_DATA_SECTION_IGMP       = 0x10, // DIM220 multicast subscriptions
        BACKUP_DATA_SECTION_RAW        = 0xFF
    }
}
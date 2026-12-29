using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>
/// Populates the ADLPDS device specification type catalog after the database schema is ready.
/// Existing rows are kept because PKtaypeDevices participates in UUID generation.
/// </summary>
public static class TaypeDeviceCatalogSeeder
{
    private const int DefaultTextNameId = 10000;
    private const string DefaultBrand = "ADL";
    private const string RegistrationUser = "ADL.Server";

    private sealed record DeviceTypeSeed(int Id, string Name, string TypeCodeUnit);

    // Stable IDs preserve existing UUIDs. IDs 1-6 were previously inserted by InitialCreate;
    // all eleven rows are now populated here, after every migration has completed.
    private static readonly IReadOnlyList<DeviceTypeSeed> DeviceTypes =
    [
        new(1, "IKB24", "00"),
        new(2, "PU24", "02"),
        new(3, "PU24C", "02"),
        new(4, "PU6", "00"),
        new(5, "DC96", "00"),
        new(6, "NET GATE", "00"),
        new(7, "DIM220", "00"),
        new(8, "INDIGATE", "00"),
        new(9, "MOBIGATE", "00"),
        new(10, "NETGATE8", "00"),
        new(11, "PICTGATE", "00")
    ];

    /// <summary>
    /// Inserts missing specification types without changing existing catalog rows.
    /// </summary>
    public static async Task SeedAsync(
        AdlpDbContext db,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        var pending = new List<TaypeDeviceEntity>();

        foreach(var seed in DeviceTypes)
        {
            var matchingRows = await db.TaypeDevices
                .AsNoTracking()
                .Where(x => x.Name == seed.Name)
                .Take(2)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            if(matchingRows.Count > 1)
            {
                throw new InvalidOperationException(
                    $"В taypeDevices несколько записей с Name '{seed.Name}'.");
            }

            // Preserve the PK of an existing installation. It is used when UUIDs
            // are generated from the device serial number and device type ID.
            if(matchingRows.Count == 1)
                continue;

            var idCollision = await db.TaypeDevices
                .AsNoTracking()
                .AnyAsync(
                    x => x.PkTaypeDevices == seed.Id,
                    cancellationToken)
                .ConfigureAwait(false);

            if(idCollision)
            {
                throw new InvalidOperationException(
                    $"Нельзя добавить тип '{seed.Name}' с PKtaypeDevices={seed.Id}: " +
                    "этот идентификатор уже занят другой записью. " +
                    "Проверьте справочник taypeDevices перед повторным запуском.");
            }

            pending.Add(new TaypeDeviceEntity
            {
                PkTaypeDevices = seed.Id,
                Name = seed.Name,
                IdTxtDConTxtName = DefaultTextNameId,
                Brend = DefaultBrand,
                TypeCodeUnit = seed.TypeCodeUnit,
                IdTxtDConTxtNote = null,
                RegWebUser = RegistrationUser
            });
        }

        if(pending.Count == 0)
            return;

        db.TaypeDevices.AddRange(pending);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>
/// Adds ADLPDS specification types required by the listUUID identity catalog.
/// Existing rows are kept because PKtaypeDevices participates in UUID generation.
/// </summary>
public static class TaypeDeviceCatalogSeeder
{
    private const int DefaultTextNameId = 10000;
    private const string DefaultBrand = "ADL";
    private const string DefaultTypeCodeUnit = "00";
    private const string RegistrationUser = "ADL.Server";

    private sealed record DeviceTypeSeed(int Id, string Name);

    // IDs 1-6 are reserved by InitialCreate. These IDs extend that stable sequence.
    private static readonly IReadOnlyList<DeviceTypeSeed> DeviceTypes =
    [
        new(7, "DIM220"),
        new(8, "INDIGATE"),
        new(9, "MOBIGATE"),
        new(10, "NETGATE8"),
        new(11, "PICTGATE")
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
                TypeCodeUnit = DefaultTypeCodeUnit,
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

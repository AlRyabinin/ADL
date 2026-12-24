using AdlpLib.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdlpLib.Persistence;

/// <summary>Добавляет стандартные диапазоны MAC ADL, не изменяя уже существующие записи.</summary>
public static class MacAddressRangeSeeder
{
    private static readonly MacAddressRangeEntity[] DefaultRanges =
    [
        new()
        {
            Id = 1,
            Name = "ADL MA-S",
            AssignmentType = "MA-S",
            Prefix = "8C:1F:64:ED:B",
            StartAddress = Convert.ToInt64("8C1F64EDB000", 16),
            EndAddress = Convert.ToInt64("8C1F64EDBFFF", 16),
            IsEnabled = true,
            Description = "IEEE MA-S, 36-bit OUI. 8C-1F-64-ED-B 0-00 through F-FF."
        },
        new()
        {
            Id = 2,
            Name = "ADL OUI 00-50-C2",
            AssignmentType = "OUI",
            Prefix = "00:50:C2",
            StartAddress = Convert.ToInt64("0050C26D6000", 16),
            EndAddress = Convert.ToInt64("0050C26D6FFF", 16),
            IsEnabled = true,
            Description = "OUI 00-50-C2, Company ID block 6D6000-6D6FFF."
        }
    ];

    /// <summary>Создаёт отсутствующие стандартные записи в общей БД.</summary>
    public static async Task SeedAsync(AdlpDbContext db, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        foreach(var range in DefaultRanges)
        {
            bool exists = await db.MacAddressRanges
                .AnyAsync(x => x.Id == range.Id, cancellationToken)
                .ConfigureAwait(false);

            if(!exists)
                db.MacAddressRanges.Add(new MacAddressRangeEntity
                {
                    Id = range.Id,
                    Name = range.Name,
                    AssignmentType = range.AssignmentType,
                    Prefix = range.Prefix,
                    StartAddress = range.StartAddress,
                    EndAddress = range.EndAddress,
                    IsEnabled = range.IsEnabled,
                    Description = range.Description
                });
        }

        if(db.ChangeTracker.HasChanges())
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

using AdlpLib.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ADL.Server.Services;

/// <summary>
/// Информация о SID из справочника.
/// </summary>
public sealed record SidOverviewItem(
    string Number,
    string Name,
    string? Comment);

/// <summary>
/// Получение справочной информации для страницы обзора.
/// Список физических устройств берётся из ADL Runtime.
/// </summary>
public sealed class OverviewService
{
    private readonly IDbContextFactory<AdlpDbContext> _dbFactory;

    public OverviewService(IDbContextFactory<AdlpDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    /// <summary>
    /// Получение списка SID из справочника listSID.
    /// </summary>
    public async Task<IReadOnlyList<SidOverviewItem>> GetSidsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db =
            await _dbFactory.CreateDbContextAsync(cancellationToken);

        var records = await db.ListSids
            .AsNoTracking()
            .OrderBy(x => x.NameObjSid)
            .ThenBy(x => x.PkListSid)
            .ToListAsync(cancellationToken);

        return records.Select(x => new SidOverviewItem(
            x.PkListSid.Trim(),
            x.NameObjSid,
            string.IsNullOrWhiteSpace(x.Comment)
                ? null
                : x.Comment.Trim()
        )).ToList();
    }
}
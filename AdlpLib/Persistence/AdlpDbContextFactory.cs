using AdlpLib.Configuration.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microting.EntityFrameworkCore.MySql.Infrastructure;

namespace AdlpLib.Persistence;

public static class AdlpDbContextFactory
{
    public static AdlpDbContext Create(string connectionString, DatabaseType databaseType)
    {
        if(databaseType != DatabaseType.MySQL)
            throw new NotSupportedException(
                $"Database type {databaseType} is not supported. ADL uses MySQL only.");

        if(string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("MySQL connection string is required.", nameof(connectionString));

        var csb = new MySqlConnector.MySqlConnectionStringBuilder(connectionString)
        {
            GuidFormat = MySqlConnector.MySqlGuidFormat.None
        };

        var options = new DbContextOptionsBuilder<AdlpDbContext>();
        options.UseMySql(
            csb.ConnectionString,
            new MySqlServerVersion(new Version(8, 4, 0)),
            x => x.MigrationsAssembly(typeof(AdlpDbContext).Assembly.FullName));

        return new AdlpDbContext(options.Options);
    }
}

public sealed class AdlpDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AdlpDbContext>
{
    public AdlpDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("ADLP_DB_PROVIDER") ?? "MySQL";
        if(!string.Equals(provider, "MySQL", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException(
                $"Database provider '{provider}' is not supported. ADL uses MySQL only.");

        var connectionString = Environment.GetEnvironmentVariable("ADLP_CONNECTION_STRING");
        if(string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Для EF Core design-time работы задайте переменную окружения ADLP_CONNECTION_STRING.");
        }

        return AdlpDbContextFactory.Create(connectionString, DatabaseType.MySQL);
    }
}

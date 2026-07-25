using Microsoft.EntityFrameworkCore;

namespace DERP.Data;

public static class DerpDbContextOptionsBuilderExtensions
{
    public static DbContextOptionsBuilder<TContext> UseDerpDatabase<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        DerpDataOptions dataOptions)
        where TContext : DbContext
    {
        UseDerpDatabase((DbContextOptionsBuilder)builder, dataOptions);
        return builder;
    }

    public static DbContextOptionsBuilder UseDerpDatabase(this DbContextOptionsBuilder builder, DerpDataOptions dataOptions)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(dataOptions);

        dataOptions.Validate();

        return builder.UseNpgsql(
            dataOptions.ConnectionString,
            providerOptions => ConfigurePostgreSql(providerOptions, dataOptions));
    }

    private static void ConfigurePostgreSql(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder builder, DerpDataOptions dataOptions)
    {
        if (!string.IsNullOrWhiteSpace(dataOptions.MigrationsAssembly))
        {
            builder.MigrationsAssembly(dataOptions.MigrationsAssembly);
        }

        if (dataOptions.CommandTimeoutSeconds is { } commandTimeoutSeconds)
        {
            builder.CommandTimeout(commandTimeoutSeconds);
        }

        if (dataOptions.EnableRetryOnFailure)
        {
            builder.EnableRetryOnFailure();
        }
    }
}

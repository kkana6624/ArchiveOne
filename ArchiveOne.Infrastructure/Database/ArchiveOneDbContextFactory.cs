using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ArchiveOne.Infrastructure.Database;

/// <summary>
/// Design-time factory for ArchiveOneDbContext.
/// This is used by EF Core tools for migrations.
/// </summary>
public sealed class ArchiveOneDbContextFactory : IDesignTimeDbContextFactory<ArchiveOneDbContext>
{
    public ArchiveOneDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ArchiveOneDbContext>();
        
        // Use a default connection string for design-time
        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ArchiveOne",
            "archiveone.db");

        optionsBuilder.UseSqlite($"Data Source={dbPath}");

        return new ArchiveOneDbContext(optionsBuilder.Options);
    }

    /// <summary>
    /// Creates a DbContext with a custom database path.
    /// </summary>
    public static ArchiveOneDbContext Create(string? databasePath = null)
    {
        var dbPath = databasePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ArchiveOne",
            "archiveone.db");

        // Ensure directory exists
        var directory = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var optionsBuilder = new DbContextOptionsBuilder<ArchiveOneDbContext>();
        optionsBuilder.UseSqlite($"Data Source={dbPath}");

        var context = new ArchiveOneDbContext(optionsBuilder.Options);
        
        // Ensure database is created
        context.Database.EnsureCreated();

        return context;
    }
}

using System.Text.RegularExpressions;
using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Helpers;

public static class ProcedureInstaller
{
    private static readonly Regex GoSeparator =
        new(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public static async Task InstallAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "sql", "procedures");
        if (!Directory.Exists(folder))
        {
            logger.LogWarning("Procedure folder not found at {Folder}; nothing installed", folder);
            return;
        }

        foreach (var file in Directory.GetFiles(folder, "*.sql").OrderBy(f => f))
        {
            var script = await File.ReadAllTextAsync(file, ct);
            var batches = GoSeparator.Split(script).Where(b => !string.IsNullOrWhiteSpace(b));

            foreach (var batch in batches)
                await db.Database.ExecuteSqlRawAsync(batch, ct);

            logger.LogInformation("Installed procedures from {File}", Path.GetFileName(file));
        }
    }
}
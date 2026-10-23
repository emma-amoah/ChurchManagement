using System.Text.RegularExpressions;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Storage;

public interface IFileStorage
{
    // Saves the stream under a generated name and returns that name
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct);
    Stream OpenRead(string storedName);
    void Delete(string storedName);
}

// Files are stored under generated names (32 hex chars + .jpg/.png). The client never chooses a path,
// and every name is re-validated before it touches the disk, so path traversal is impossible.
public partial class LocalFileStorage(IOptions<StorageOptions> options, IHostEnvironment environment) : IFileStorage
{
    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png)$")]
    private static partial Regex SafeName();

    private string Folder => Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.RootPath, "photos"));

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
    {
        var name = $"{Guid.NewGuid():N}{extension}";
        EnsureSafe(name);

        Directory.CreateDirectory(Folder);
        await using var file = new FileStream(Path.Combine(Folder, name), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
        return name;
    }

    public Stream OpenRead(string storedName)
    {
        EnsureSafe(storedName);
        var path = Path.Combine(Folder, storedName);
        if (!File.Exists(path)) throw new NotFoundException("The file no longer exists.");
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
    }

    public void Delete(string storedName)
    {
        EnsureSafe(storedName);
        var path = Path.Combine(Folder, storedName);
        if (File.Exists(path)) File.Delete(path);
    }

    private static void EnsureSafe(string name)
    {
        if (!SafeName().IsMatch(name))
            throw new InvalidOperationException("Unsafe file name.");
    }
}

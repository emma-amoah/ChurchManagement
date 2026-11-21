using System.Text.RegularExpressions;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Storage;

public interface IFileStorage
{
    // Saves the stream under a generated name in the current church's folder and returns that name
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct);
    Stream OpenRead(string storedName);
    void Delete(string storedName);
}

// Each church has its own folder: {RootPath}/photos/{churchId}/. A church's files can be backed up, measured or removed on their own,
// and one church can never be pointed at another's files, because the folder comes from the signed-in church, never from the request.
// Files are stored under generated names (32 hex chars + .jpg/.png). The client never chooses a path,
// and every name is re-validated before it touches the disk, so path traversal is impossible.
// Photos saved before churches had folders sit directly in photos/. They are still found there (reads and deletes fall back to it);
// a record can only point at them if it already belongs to the church that owns the record.
public partial class LocalFileStorage(IOptions<StorageOptions> options, IHostEnvironment environment, ITenantContext tenant) : IFileStorage
{
    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png)$")]
    private static partial Regex SafeName();

    private string PhotosRoot => Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.RootPath, "photos"));

    // Guid "N" format is 32 hex characters: nothing else can appear in the folder name
    private string ChurchFolder => Path.Combine(PhotosRoot, tenant.Require().ToString("N"));

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
    {
        var name = $"{Guid.NewGuid():N}{extension}";
        EnsureSafe(name);

        var folder = ChurchFolder;
        Directory.CreateDirectory(folder);
        await using var file = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
        return name;
    }

    public Stream OpenRead(string storedName)
    {
        var path = Locate(storedName) ?? throw new NotFoundException("The file no longer exists.");
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
    }

    public void Delete(string storedName)
    {
        var path = Locate(storedName);
        if (path is not null) File.Delete(path);
    }

    // The church's own folder first, then the old shared folder
    private string? Locate(string storedName)
    {
        EnsureSafe(storedName);
        var own = Path.Combine(ChurchFolder, storedName);
        if (File.Exists(own)) return own;
        var legacy = Path.Combine(PhotosRoot, storedName);
        return File.Exists(legacy) ? legacy : null;
    }

    private static void EnsureSafe(string name)
    {
        if (!SafeName().IsMatch(name))
            throw new InvalidOperationException("Unsafe file name.");
    }
}

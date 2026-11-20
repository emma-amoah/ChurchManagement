using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public record BrandingDto(string? Name, bool HasLogo, bool HasDarkLogo, string Version);
public record UpdateChurchProfileRequest(string? Name);
public record LogoFile(byte[] Bytes, string ContentType);

/// <summary>Recognises PNG, JPEG and WebP by their first bytes. The file name and the browser's content type are never trusted.</summary>
public static class ImageSniffer
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static string? ContentTypeOf(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 &&
            b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return "image/png";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 &&
            b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return "image/webp";
        return null; // includes SVG, which can carry scripts
    }
}

public interface IChurchProfileService
{
    Task<BrandingDto> GetAsync(CancellationToken ct);
    Task<BrandingDto> UpdateNameAsync(UpdateChurchProfileRequest request, CancellationToken ct);
    Task<BrandingDto> SetLogoAsync(Stream content, bool dark, CancellationToken ct);
    Task<BrandingDto> RemoveLogoAsync(bool dark, CancellationToken ct);
    Task<LogoFile?> GetLogoAsync(bool dark, CancellationToken ct);
}

public class ChurchProfileService(AppDbContext db, IEntitlementService entitlements) : IChurchProfileService
{
    private async Task<ChurchProfile> LoadOrCreateAsync(CancellationToken ct)
    {
        var profile = await db.ChurchProfiles.OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct);
        if (profile is not null) return profile;
        profile = new ChurchProfile();
        db.ChurchProfiles.Add(profile);
        return profile;
    }

    private static BrandingDto ToDto(ChurchProfile? p) =>
        p is null
            ? new BrandingDto(null, false, false, "0")
            : new BrandingDto(p.Name, p.Logo is { Length: > 0 }, p.DarkLogo is { Length: > 0 }, p.LogoVersion.ToString("N"));

    public async Task<BrandingDto> GetAsync(CancellationToken ct) =>
        ToDto(await db.ChurchProfiles.AsNoTracking().OrderBy(p => p.CreatedAt).FirstOrDefaultAsync(ct));

    public async Task<BrandingDto> UpdateNameAsync(UpdateChurchProfileRequest request, CancellationToken ct)
    {
        await entitlements.RequireBrandingAsync(ct);
        var name = request.Name?.Trim();
        if (name is { Length: > 80 }) throw new BadRequestException("The church name can be at most 80 characters.");

        var profile = await LoadOrCreateAsync(ct);
        profile.Name = string.IsNullOrEmpty(name) ? null : name;
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    public async Task<BrandingDto> SetLogoAsync(Stream content, bool dark, CancellationToken ct)
    {
        await entitlements.RequireBrandingAsync(ct);
        // Read at most one byte more than allowed, so an oversized upload is refused without loading all of it
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > ImageSniffer.MaxBytes) throw new BadRequestException("The logo must be 2 MB or smaller.");
        }
        var bytes = buffer.ToArray();
        var contentType = ImageSniffer.ContentTypeOf(bytes)
            ?? throw new BadRequestException("Use a PNG, JPG or WebP picture. SVG files are not accepted.");

        var profile = await LoadOrCreateAsync(ct);
        if (dark)
        {
            if (profile.Logo is not { Length: > 0 }) throw new BadRequestException("Upload the main logo first.");
            profile.DarkLogo = bytes;
            profile.DarkLogoContentType = contentType;
        }
        else
        {
            profile.Logo = bytes;
            profile.LogoContentType = contentType;
        }
        profile.LogoVersion = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    public async Task<BrandingDto> RemoveLogoAsync(bool dark, CancellationToken ct)
    {
        await entitlements.RequireBrandingAsync(ct);
        var profile = await LoadOrCreateAsync(ct);
        if (dark)
        {
            profile.DarkLogo = null;
            profile.DarkLogoContentType = null;
        }
        else
        {
            // Without the main logo the dark version has nothing to go with
            profile.Logo = null;
            profile.LogoContentType = null;
            profile.DarkLogo = null;
            profile.DarkLogoContentType = null;
        }
        profile.LogoVersion = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ToDto(profile);
    }

    public async Task<LogoFile?> GetLogoAsync(bool dark, CancellationToken ct)
    {
        var p = await db.ChurchProfiles.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (p is null) return null;
        // A church with no dark version uses its normal logo on dark backgrounds
        if (dark && p.DarkLogo is { Length: > 0 }) return new LogoFile(p.DarkLogo, p.DarkLogoContentType ?? "image/png");
        return p.Logo is { Length: > 0 } ? new LogoFile(p.Logo, p.LogoContentType ?? "image/png") : null;
    }
}

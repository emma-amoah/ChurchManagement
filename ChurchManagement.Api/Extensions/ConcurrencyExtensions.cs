using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Extensions;

public static class ConcurrencyExtensions
{
    public static string ToRowVersionString(this byte[] rowVersion) => Convert.ToBase64String(rowVersion);

    // Tells EF which version the CLIENT last saw. It must be the ORIGINAL value:
    // setting CurrentValue would silently overwrite whatever is in the database.
    // If someone else saved in between, SaveChanges throws and the client receives 409.
    public static void SetClientRowVersion<T>(this AppDbContext db, T entity, string rowVersion) where T : BaseEntity
    {
        // Empty values are rejected at the API edge by [Required] on every DTO.
        if (rowVersion is null)
            throw new BadRequestException("rowVersion is required.");

        byte[] bytes;
        try { bytes = Convert.FromBase64String(rowVersion); }
        catch (FormatException) { throw new BadRequestException("rowVersion is not valid."); }

        db.Entry(entity).Property(e => e.RowVersion).OriginalValue = bytes;
    }
}

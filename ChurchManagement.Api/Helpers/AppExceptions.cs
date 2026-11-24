namespace ChurchManagement.Api.Helpers;

// Base for expected, client-facing errors. Mapped to ProblemDetails by GlobalExceptionHandler
public abstract class AppException(string message, int statusCode, string title) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;

    // Machine-readable reason the web app can switch on (sent as "code" in the ProblemDetails)
    public virtual string? Code => null;
}

public class BadRequestException(string message) : AppException(message, StatusCodes.Status400BadRequest, "Bad request");
public class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized, "Unauthorized");
public class ForbiddenException(string message) : AppException(message, StatusCodes.Status403Forbidden, "Forbidden");
public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound, "Not found");
public class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict, "Conflict");

// The session is alive but the person has been away: the web app must show the PIN screen.
// The refresh token is NOT revoked, so unlocking with the PIN carries on the same session.
public class PinRequiredException() : AppException("Enter your PIN to continue.", StatusCodes.Status403Forbidden, "PIN required")
{
    public override string? Code => "pin_required";
}

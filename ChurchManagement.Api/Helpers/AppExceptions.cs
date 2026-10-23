namespace ChurchManagement.Api.Helpers;

// Base for expected, client-facing errors. Mapped to ProblemDetails by GlobalExceptionHandler
public abstract class AppException(string message, int statusCode, string title) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

public class BadRequestException(string message) : AppException(message, StatusCodes.Status400BadRequest, "Bad request");
public class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized, "Unauthorized");
public class ForbiddenException(string message) : AppException(message, StatusCodes.Status403Forbidden, "Forbidden");
public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound, "Not found");
public class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict, "Conflict");

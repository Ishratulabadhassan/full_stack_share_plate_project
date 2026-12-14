using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SharePlate.Application.Common;
using SharePlate.Domain.Common;

namespace SharePlate.Api.Common;

/// <summary>Converts exceptions from inner layers into consistent HTTP problem responses.</summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            var (status, title) = ex switch
            {
                NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
                ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden"),
                ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
                UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
                AppValidationException or DomainException => (StatusCodes.Status400BadRequest, "Invalid request"),
                _ => (StatusCodes.Status500InternalServerError, "Server error")
            };

            if (status == 500) logger.LogError(ex, "Unhandled error");

            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = status == 500 ? "Something went wrong. Please try again." : ex.Message
            });
        }
    }
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sub"), out var id) ? id : throw new UnauthorizedAccessException();
}

public static class Roles
{
    public const string Donor = "Donor";
    public const string Ngo = "Ngo";
    public const string Admin = "Admin";
}

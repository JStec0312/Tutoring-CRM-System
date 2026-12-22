
using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Api;
using Features.Common.Exceptions;

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var error = exception switch
        {
            Tutoring.Api.Features.LearningMaterials.Exceptions.MaterialDownloadFailedException downloadFailed => new ErrorDetails(
                StatusCodes.Status500InternalServerError, "Download failed",
                Tutoring.Api.Features.LearningMaterials.Exceptions.MaterialDownloadFailedException.Code,
                downloadFailed.Message),
            Tutoring.Api.Features.LearningMaterials.Exceptions.MaterialUploadFailedException uploadFailed => new ErrorDetails(
                StatusCodes.Status500InternalServerError, "Upload failed",
                Tutoring.Api.Features.LearningMaterials.Exceptions.MaterialUploadFailedException.Code,
                uploadFailed.Message),
            Tutoring.Infrastructure.FileStorage.UploadTooLargeException tooLarge => new ErrorDetails(
                StatusCodes.Status413PayloadTooLarge, "File too large", tooLarge.Code, tooLarge.Message),
            Tutoring.Infrastructure.LiveKit.LiveKitUnavailableException liveKitUnavailable => new ErrorDetails(
                StatusCodes.Status503ServiceUnavailable, "Service unavailable", "Lessons.VideoCallPresenceUnavailable", liveKitUnavailable.Message),
            BadHttpRequestException badRequest => new ErrorDetails(
                badRequest.StatusCode, "Invalid request", "Request.Invalid", badRequest.Message),
            NotFoundException notFoundException => new ErrorDetails(
                StatusCodes.Status404NotFound,
                "Resource not found",
                notFoundException.Code,
                notFoundException.Message),

            ConflictException conflictException => new ErrorDetails(
                StatusCodes.Status409Conflict,
                "Conflict",
                conflictException.Code,
                conflictException.Message),

            ForbiddenException forbiddenException => new ErrorDetails(
                StatusCodes.Status403Forbidden,
                "Forbidden",
                forbiddenException.Code,
                forbiddenException.Message),

            Tutoring.Infrastructure.Authentication.Google.InvalidGoogleSignInTokenException invalidGoogleToken => new ErrorDetails(
                StatusCodes.Status401Unauthorized, "Unauthorized", "Auth.InvalidGoogleSignIn", invalidGoogleToken.Message),
            Tutoring.Infrastructure.Authentication.Google.GoogleSignInVerificationUnavailableException googleUnavailable => new ErrorDetails(
                StatusCodes.Status503ServiceUnavailable, "Service unavailable", "Auth.GoogleSignInUnavailable", googleUnavailable.Message),
            AuthException authException => new ErrorDetails(
                StatusCodes.Status401Unauthorized,
                "Unauthorized",
                authException.Code,
                authException.Message),

            DomainException domainException => new ErrorDetails(
                StatusCodes.Status422UnprocessableEntity,
                "Business rule violation",
                domainException.Code,
                domainException.Message),

            UseCaseException useCaseException => new ErrorDetails(
                StatusCodes.Status400BadRequest,
                "Request could not be completed",
                useCaseException.Code,
                useCaseException.Message),

            ArgumentException argumentException => new ErrorDetails(
                StatusCodes.Status400BadRequest,
                "Invalid request",
                "Request.Invalid",
                argumentException.Message),

            _ => new ErrorDetails(
                StatusCodes.Status500InternalServerError,
                "Unexpected error",
                "Server.UnexpectedError",
                "An unexpected error occurred. Use the traceId when contacting support.")
        };
        // Keep exception messages and objects out of logs: they may contain user data.
        if (error.StatusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                "Request failed. Code: {Code}, ExceptionType: {ExceptionType}, TraceId: {TraceId}, StackTrace: {StackTrace}",
                error.Code, exception.GetType().Name, httpContext.TraceIdentifier, exception.StackTrace);
        }
        else
        {
            logger.LogWarning(
                "Request rejected. Code: {Code}, StatusCode: {StatusCode}, TraceId: {TraceId}",
                error.Code, error.StatusCode, httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = error.StatusCode;

        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = error.StatusCode,
                    Title = error.Title,
                    Detail = error.Detail,
                    Extensions =
                    {
                        ["code"] = error.Code,
                        ["traceId"] = httpContext.TraceIdentifier
                    }
                }
            });
    }

    private sealed record ErrorDetails(
        int StatusCode,
        string Title,
        string Code,
        string Detail);
}

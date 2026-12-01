using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Exceptions;
namespace SmartWallet.API.ErrorHandling;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
            return true;

        var (status, title) = exception switch
        {
            InvalidAmountException => (StatusCodes.Status400BadRequest, "Invalid amount."),
            WalletNotFoundException => (StatusCodes.Status404NotFound, "Wallet not found."),
            InvalidRequestException => (StatusCodes.Status400BadRequest, "Invalid request."),
            RecipientNotFoundException => (StatusCodes.Status404NotFound, "Recipient not found."),
            TransactionNotFoundException => (StatusCodes.Status404NotFound, "Transaction not found."),
            DomainException or IdempotencyConflictException => (StatusCodes.Status422UnprocessableEntity, "The request could not be processed."),
            DuplicateIdempotencyKeyException or ConcurrencyConflictException => (StatusCodes.Status409Conflict, "Conflict."),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };

        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception.");
        else
            logger.LogWarning("Request rejected: {ExceptionType}", exception.GetType().Name);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status == StatusCodes.Status500InternalServerError ? null : exception.Message
        };
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
        return true;
    }
}
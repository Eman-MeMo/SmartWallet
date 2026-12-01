using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartWallet.API.ErrorHandling;
using SmartWallet.Application.Exceptions;
using SmartWallet.Domain.Enums;
using SmartWallet.Domain.Exceptions;

namespace SmartWallet.IntegrationTests;

public class GlobalExceptionHandlerTests
{
    public static IEnumerable<object[]> Cases() =>
    [
        [new InvalidAmountException("bad amount"), 400],
        [new InsufficientBalanceException(), 422],
        [new WalletNotActiveException(WalletStatus.Frozen), 422],
        [new IdempotencyConflictException(), 422],
        [new WalletNotFoundException(), 404],
        [new DuplicateIdempotencyKeyException(new Exception()), 409],
        [new ConcurrencyConflictException(new Exception()), 409],
        [new UnauthorizedAccessException(), 401],
        [new InvalidOperationException("secret-detail"), 500],
        [new InvalidRequestException("bad request"), 400],
        [new SelfTransferException(), 422],
        [new CurrencyMismatchException(), 422],
        [new RecipientNotFoundException(), 404],
        [new TransactionNotFoundException(), 404]
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Exceptions_are_mapped_to_the_expected_status(Exception exception, int expectedStatus)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        var handled = await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, exception, CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("secret-detail", body); // internals never leak
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.DTOs.Wallet;
using SmartWallet.Application.Services;
using System.Security.Claims;

namespace SmartWallet.API.Controllers;

[ApiController]
[Authorize]
[Route("api/wallet")]
public class WalletController(IWalletService walletService, ITransferService transferService) : ControllerBase
{
    [HttpGet("me")]
    [EnableRateLimiting("wallet-read")]
    public async Task<ActionResult<WalletDto>> GetMyWallet(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await walletService.GetMyWalletAsync(cancellationToken));
    }
    [HttpPost("deposit")]
    [EnableRateLimiting("money")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<TransactionResultDto>> Deposit(
        [FromBody] DepositRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken,
        CancellationToken cancellationToken)
    {
        var identityError = ValidateExpectedUser();
        if (identityError is not null) return identityError;
        var outcome = await walletService.DepositAsync(request, idempotencyKey, cancellationToken);
        Response.Headers.CacheControl = "no-store";

        if (outcome.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(outcome.Value);
        }

        return StatusCode(StatusCodes.Status201Created, outcome.Value);
    }

    [HttpPost("withdraw")]
    [EnableRateLimiting("money")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<TransactionResultDto>> Withdraw(
        [FromBody] WithdrawRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken,
        CancellationToken cancellationToken)
    {
        var identityError = ValidateExpectedUser();
        if (identityError is not null) return identityError;
        var outcome = await walletService.WithdrawAsync(request, idempotencyKey, cancellationToken);
        Response.Headers.CacheControl = "no-store";

        if (outcome.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(outcome.Value);
        }

        return StatusCode(StatusCodes.Status201Created, outcome.Value);
    }
    [HttpPost("transfer")]
    [EnableRateLimiting("money")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<TransactionResultDto>> Transfer(
        [FromBody] TransferRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken,
        CancellationToken cancellationToken)
    {
        var identityError = ValidateExpectedUser();
        if (identityError is not null) return identityError;
        var outcome = await transferService.TransferAsync(request, idempotencyKey, cancellationToken);
        Response.Headers.CacheControl = "no-store";

        if (outcome.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(outcome.Value);
        }

        return StatusCode(StatusCodes.Status201Created, outcome.Value);

    }

    private ActionResult? ValidateExpectedUser()
    {
        Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var authenticatedUserId))
            return Unauthorized();
        if (!Request.Headers.TryGetValue("X-Expected-User-Id", out var values) || values.Count != 1 ||
            !Guid.TryParse(values[0], out var expectedUserId))
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Invalid request.", Detail = "A valid X-Expected-User-Id header is required." });
        if (expectedUserId != authenticatedUserId)
            return Conflict(new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Account mismatch.", Detail = "The signed-in account does not match the account for this operation." });
        return null;
    }
}

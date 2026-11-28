using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Transactions;
using SmartWallet.Application.DTOs.Wallet;

namespace SmartWallet.API.Controllers;

[ApiController]
[Authorize]
[Route("api/wallet")]
public class WalletController(IWalletService walletService) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<WalletDto>> GetMyWallet(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await walletService.GetMyWalletAsync(cancellationToken));
    }
    [HttpPost("deposit")]
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<TransactionResultDto>> Deposit(
        [FromBody] DepositRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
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
    [ValidateAntiForgeryToken]
    public async Task<ActionResult<TransactionResultDto>> Withdraw(
        [FromBody] WithdrawRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var outcome = await walletService.WithdrawAsync(request, idempotencyKey, cancellationToken);
        Response.Headers.CacheControl = "no-store";

        if (outcome.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(outcome.Value);
        }

        return StatusCode(StatusCodes.Status201Created, outcome.Value);
    }
}
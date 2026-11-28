using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartWallet.Application.Abstractions.Services;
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
}
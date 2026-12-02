using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.TransactionHistory;
using SmartWallet.Application.DTOs.Transactions;

namespace SmartWallet.API.Controller
{
    [ApiController]
    [Authorize]
    [EnableRateLimiting("wallet-read")]
    [Route("api/wallet/transactions")]
    public class TransactionsController(ITransactionHistoryService historyService) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<PagedResult<TransactionDto>>> GetHistory(
            [FromQuery] TransactionHistoryQueryDto query, CancellationToken cancellationToken)
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(await historyService.GetHistoryAsync(query, cancellationToken));
        }

        [HttpGet("{referenceNumber}")]
        public async Task<ActionResult<TransactionDetailsDto>> GetDetails(
            string referenceNumber, CancellationToken cancellationToken)
        {
            Response.Headers.CacheControl = "no-store";
            return Ok(await historyService.GetDetailsAsync(referenceNumber, cancellationToken));
        }
    }
}
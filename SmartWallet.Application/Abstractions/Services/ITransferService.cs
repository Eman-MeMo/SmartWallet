using SmartWallet.Application.DTOs.Transactions;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Services
{
    public interface ITransferService
    {
        Task<IdempotentResult<TransactionResultDto>> TransferAsync(
            TransferRequestDto request, string? idempotencyKey, CancellationToken cancellationToken = default);
    }
}

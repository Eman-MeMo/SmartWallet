using SmartWallet.Application.DTOs.Wallet;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions.Services
{
    public interface IWalletService
    {
        Task<WalletDto> GetMyWalletAsync(CancellationToken cancellationToken = default);

    }
}

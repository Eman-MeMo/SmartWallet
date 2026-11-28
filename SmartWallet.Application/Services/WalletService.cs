using System;
using System.Collections.Generic;
using System.Text;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Services;
using SmartWallet.Application.DTOs.Wallet;
using SmartWallet.Application.Exceptions;

namespace SmartWallet.Application.Services;

public class WalletService(IUnitOfWork unitOfWork, ICurrentUser currentUser) : IWalletService
{
    public async Task<WalletDto> GetMyWalletAsync(CancellationToken cancellationToken = default)
    {
        var wallet = await unitOfWork.Wallets.GetByUserIdAsync(currentUser.UserId, cancellationToken)
            ?? throw new WalletNotFoundException();

        return new WalletDto(
            wallet.AvailableBalance,
            wallet.Currency.Code,
            wallet.Status.ToString(),
            wallet.UpdatedAt);
    }

}
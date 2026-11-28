using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Abstractions
{
    public interface ICurrentUser
    {
        Guid UserId { get; }
    }
}

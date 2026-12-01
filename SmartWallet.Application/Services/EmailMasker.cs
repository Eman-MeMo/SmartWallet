using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.Application.Services
{
    public static class EmailMasker
    {
        public static string Mask(string email)
        {
            var at = email.LastIndexOf('@');
            return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
        }
    }
}

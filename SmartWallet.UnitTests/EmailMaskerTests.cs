using SmartWallet.Application.Services;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartWallet.UnitTests
{
    public class EmailMaskerTests
    {
        [Theory]
        [InlineData("bob@example.com", "b***@example.com")]
        [InlineData("a@x.io", "a***@x.io")]
        [InlineData("first.last@sub.example.com", "f***@sub.example.com")]
        [InlineData("no-at-sign", "***")]
        [InlineData("@example.com", "***")]
        public void Masks_everything_but_the_first_letter_and_the_domain(string email, string expected)
            => Assert.Equal(expected, EmailMasker.Mask(email));
    }
}

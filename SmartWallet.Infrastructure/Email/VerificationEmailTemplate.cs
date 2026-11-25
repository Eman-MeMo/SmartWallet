using SmartWallet.Application.Abstractions.Services;
using System.Net;

namespace SmartWallet.Infrastructure.Email;

public class VerificationEmailTemplate : IVerificationEmailTemplate
{
    public string CreateHtml(string firstName, string code)
    {
        var safeName = WebUtility.HtmlEncode(firstName);
        var safeCode = WebUtility.HtmlEncode(code);

        return $"""
            <!doctype html>
            <html lang="en">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"></head>
            <body style="margin:0;padding:24px 12px;background:#f2f5f4;font-family:Arial,Helvetica,sans-serif;color:#1c3030;">
              <table role="presentation" style="width:100%;max-width:560px;margin:0 auto;border-collapse:collapse;">
                <tr><td style="padding:8px 8px 20px;font-size:18px;font-weight:bold;color:#176c5b;">SMART WALLET</td></tr>
                <tr><td style="background:#ffffff;border:1px solid #e0e9e5;border-radius:12px;padding:32px;">
                  <p style="margin:0 0 12px;color:#357b6d;font-size:12px;font-weight:bold;letter-spacing:1px;">EMAIL VERIFICATION</p>
                  <h1 style="margin:0 0 20px;font-size:26px;line-height:1.3;">Confirm your email</h1>
                  <p style="margin:0 0 16px;font-size:15px;line-height:1.7;">Hi {safeName},</p>
                  <p style="margin:0 0 20px;font-size:15px;line-height:1.7;">Welcome to Smart Wallet! Enter this code to verify your email address:</p>
                  <div style="padding:18px;text-align:center;background:#eaf5f0;border:1px solid #cbe5d8;border-radius:8px;font-size:32px;font-weight:bold;letter-spacing:6px;color:#145b4d;">{safeCode}</div>
                  <p style="margin:20px 0 0;font-size:14px;line-height:1.7;">This code expires in <strong>10 minutes</strong>. Please don't share it with anyone.</p>
                  <p style="margin:16px 0 0;color:#61736e;font-size:13px;line-height:1.6;">If you didn't request this code, you can ignore this email.</p>
                </td></tr>
                <tr><td style="padding:20px 8px;color:#758982;font-size:12px;">Smart Wallet &bull; Account security</td></tr>
              </table>
            </body>
            </html>
            """;
    }
}


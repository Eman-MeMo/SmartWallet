using SmartWallet.Application.Abstractions.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartWallet.API.Authentication;
using SmartWallet.Application.Validators;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.Services;

namespace SmartWallet.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    IRegistrationService registrationService,
    ILoginService loginService,
    JwtTokenService tokenService,
    IAntiforgery antiforgery,
    IEmailVerificationService emailVerification,
    IAccountSecurityService accountSecurity,
    ILogger<AuthController> logger) : ControllerBase
{
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("register")]
    [EnableRateLimiting("verification")]
    public async Task<IActionResult> Register([FromBody] RegisterRequestDto request, CancellationToken cancellationToken)
    {
        var result = await registrationService.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded) return BadRequest(new { errors = result.Errors });
        bool verificationEmailSent;
        try
        {
            await emailVerification.SendAsync(request.Email, cancellationToken);
            verificationEmailSent = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Unable to send verification email.");
            verificationEmailSent = false;
        }
        return StatusCode(StatusCodes.Status201Created, new { userId = result.UserId, verificationEmailSent });
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("verify-email")]
    [EnableRateLimiting("verification")]
    public async Task<IActionResult> VerifyEmail([FromBody] EmailVerificationRequestDto request, CancellationToken cancellationToken)
    {
        if (!await emailVerification.VerifyAsync(request.Email, request.Code, cancellationToken))
            return BadRequest(new { message = "Invalid or expired verification code." });

        return Ok(new { message = "Email confirmed." });
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("resend-email-verification")]
    [EnableRateLimiting("verification")]
    public async Task<IActionResult> ResendEmail([FromBody] ResendVerificationRequestDto request, CancellationToken cancellationToken)
    {
        try
        {
            await emailVerification.SendAsync(request.Email, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Unable to send verification email.");
        }
        return Ok(new { message = "If the account is eligible, a verification email will be sent." });
    }

    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [HttpGet("csrf")]
    public IActionResult GetCsrfToken()
    {
        Response.Headers.CacheControl = "no-store";
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
    }

    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request, [FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken, CancellationToken cancellationToken)
    {
        var loginResult = await loginService.LoginAsync(request, cancellationToken);
        if (loginResult == null) return Unauthorized(new { message = "Invalid email or password." });

        var stampHash = await accountSecurity.GetSecurityStampHashAsync(loginResult.UserId, cancellationToken);
        if (stampHash == null || stampHash != loginResult.SecurityStampHash) return Unauthorized();
        Response.Cookies.Append("smartwallet_access", tokenService.CreateToken(loginResult.UserId, stampHash), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = TimeSpan.FromMinutes(15),
            IsEssential = true
        });
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("forgot-password")]
    [EnableRateLimiting("verification")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request, CancellationToken cancellationToken)
    {
        try { await accountSecurity.SendPasswordResetAsync(request.Email, cancellationToken); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Unable to send password reset email.");
        }
        return Ok(new { message = "If the account is eligible, a reset email will be sent." });
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("reset-password")]
    [EnableRateLimiting("verification")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request, CancellationToken cancellationToken)
    {
        if (request.NewPassword != request.ConfirmPassword ||
            !await accountSecurity.ResetPasswordAsync(request.Email, request.Token, request.NewPassword, cancellationToken))
            return BadRequest(new { message = "Invalid reset request or password." });

        return Ok(new { message = "Password reset successfully. Please sign in again." });
    }

    [Authorize]
    [HttpPost("change-password")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequestDto request,
        [FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        if (!ChangePasswordValidator.IsValid(request) ||
            !await accountSecurity.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, cancellationToken))
            return BadRequest(new { message = "Current password or new password is invalid." });

        Response.Cookies.Delete("smartwallet_access", new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/"
        });
        Response.Headers.CacheControl = "no-store";
        return Ok(new { message = "Password changed successfully. Please sign in again." });
    }

    [Authorize]
    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout([FromHeader(Name = "X-CSRF-TOKEN")] string csrfToken, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ||
            !await accountSecurity.RevokeAllSessionsAsync(userId, cancellationToken))
            return StatusCode(StatusCodes.Status500InternalServerError);

        Response.Cookies.Delete("smartwallet_access", new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/"
        });
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    [ValidateAntiForgeryToken]
    public IActionResult Me()
    {
        return Ok(new { userId = User.FindFirstValue(ClaimTypes.NameIdentifier) });
    }
}









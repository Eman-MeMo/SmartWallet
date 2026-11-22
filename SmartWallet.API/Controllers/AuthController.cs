using SmartWallet.Application.Abstractions.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartWallet.API.Authentication;
using SmartWallet.Application.Authentication;
using SmartWallet.Application.DTOs.Auth;
using SmartWallet.Application.Registration.Services;

namespace SmartWallet.API.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    IRegistrationService registrationService,
    ILoginService loginService,
    JwtTokenService tokenService,
    IAntiforgery antiforgery) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequestDto request, CancellationToken cancellationToken)
    {
        var result = await registrationService.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded) return BadRequest(new { errors = result.Errors });
        return StatusCode(StatusCodes.Status201Created, new { userId = result.UserId });
    }

    [HttpGet("csrf")]
    public IActionResult GetCsrfToken()
    {
        Response.Headers.CacheControl = "no-store";
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { token = tokens.RequestToken });
    }

    [HttpPost("login")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login([FromBody] LoginRequestDto request, CancellationToken cancellationToken)
    {
        var userId = await loginService.LoginAsync(request, cancellationToken);
        if (!userId.HasValue) return Unauthorized(new { message = "Invalid email or password." });

        Response.Cookies.Append("smartwallet_access", tokenService.CreateToken(userId.Value), new CookieOptions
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

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        return Ok(new { userId = User.FindFirstValue(ClaimTypes.NameIdentifier) });
    }
}


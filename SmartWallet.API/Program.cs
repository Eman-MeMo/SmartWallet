using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartWallet.Application.Abstractions.Services;
using System.Text;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartWallet.API.Authentication;
using SmartWallet.Application.Abstractions;
using SmartWallet.Application.Abstractions.Repositories;
using SmartWallet.Domain.Entities;
using SmartWallet.Infrastructure.Data;
using SmartWallet.Infrastructure.Email;
using SmartWallet.API.ErrorHandling;
using SmartWallet.Infrastructure.Verification;
using SmartWallet.Infrastructure.Repositories;
using SmartWallet.Application.Services;

namespace SmartWallet.API;
public partial class Program
{
    private static string RateLimitKey(HttpContext context)
    => context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } id
        ? $"user:{id}"
        : $"ip:{context.Connection.RemoteIpAddress}";

    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddControllersWithViews(options =>
        {
            options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        });
        builder.Services.AddOpenApi();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddDbContext<SmartWalletContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SmartWallet") ?? throw new InvalidOperationException("Connection string 'SmartWallet' is required.")));
        builder.Services.AddIdentityCore<AppUser>(o => { o.User.RequireUniqueEmail = true; o.Password.RequiredLength = 8; }).AddEntityFrameworkStores<SmartWalletContext>().AddDefaultTokenProviders();
        builder.Services.AddScoped<IUserStore<AppUser>>(sp => new UserStore<AppUser, IdentityRole<Guid>, SmartWalletContext, Guid>(sp.GetRequiredService<SmartWalletContext>()) { AutoSaveChanges = false });
        builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        builder.Services.AddScoped<IUserRepository, UserRepository>();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IWalletRepository, WalletRepository>();
        builder.Services.AddScoped<ITransferService, TransferService>();
        builder.Services.AddScoped<ITransactionHistoryService, TransactionHistoryService>();
        builder.Services.AddScoped<ITransactionRepository, TransactionRepository>();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddScoped<IWalletService, WalletService>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IRegistrationService, RegistrationService>();
        builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
        builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
        builder.Services.AddScoped<IIdentityAccountRepository, IdentityAccountRepository>();
        builder.Services.AddScoped<IEmailVerificationRepository, EmailVerificationRepository>();
        builder.Services.AddScoped<IVerificationCodeProtector, VerificationCodeProtector>();
        builder.Services.AddScoped<IVerificationEmailTemplate, VerificationEmailTemplate>();
        builder.Services.AddScoped<IEmailVerificationService, EmailVerificationService>();
        builder.Services.AddScoped<IAccountSecurityService, AccountSecurityService>();
        builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromMinutes(30));
        builder.Services.AddScoped<ILoginService, LoginService>();
        builder.Services.AddScoped<JwtTokenService>();
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        var jwtKey = builder.Configuration["Jwt:Key"];
        var issuer = builder.Configuration["Jwt:Issuer"];
        var audience = builder.Configuration["Jwt:Audience"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32 || string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Configure Jwt:Key (at least 32 bytes), Jwt:Issuer and Jwt:Audience.");
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = audience,
                ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],

            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                    if (!Guid.TryParse(id, out var userId))
                    {
                        context.Fail("Invalid user.");
                        return;
                    }

                    var security = context.HttpContext.RequestServices.GetRequiredService<IAccountSecurityService>();
                    var expectedStamp = await security.GetSecurityStampHashAsync(userId, context.HttpContext.RequestAborted);
                    var tokenStamp = context.Principal?.FindFirstValue("security_stamp_hash");
                    if (expectedStamp == null || tokenStamp != expectedStamp)
                    {
                        context.Fail("Session is no longer valid.");
                        return;
                    }
                    var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
                    var identity = context.Principal?.Identity as ClaimsIdentity;
                    var roles = await users.GetRolesAsync(userId, context.HttpContext.RequestAborted);
                    foreach (var role in roles)
                        identity?.AddClaim(new Claim(ClaimTypes.Role, role));
                    if (!await users.IsActiveAsync(userId, context.HttpContext.RequestAborted))
                    {
                        context.Fail("User is not active.");
                    }
                },
                OnMessageReceived = context =>
                {
                    var token = context.Request.Cookies["smartwallet_access"];
                    if (string.IsNullOrEmpty(token))
                        context.NoResult(); 
                    else
                        context.Token = token;
                    return Task.CompletedTask;
                }
            };
        });
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);

                await response.WriteAsJsonAsync(
                    new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Too many requests.", Detail = "Slow down and try again shortly." },
                    options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
            };

            options.AddPolicy("verification", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            var moneyPerMinute = builder.Configuration.GetValue("RateLimiting:MoneyPerMinute", 30);
            var readPerMinute = builder.Configuration.GetValue("RateLimiting:ReadPerMinute", 120);
            options.AddPolicy("money", context => RateLimitPartition.GetFixedWindowLimiter(
                RateLimitKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = moneyPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("wallet-read", context => RateLimitPartition.GetFixedWindowLimiter(
                RateLimitKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = readPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        var app = builder.Build();
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        app.UseExceptionHandler();
        app.UseHttpsRedirection();
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapControllers();
        app.Run();
    }
}











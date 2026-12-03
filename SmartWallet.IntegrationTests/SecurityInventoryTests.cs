using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SmartWallet.IntegrationTests;

/// <summary>
/// A reviewed inventory of every controller action. A new endpoint makes these tests fail until someone
/// consciously classifies it (anonymous or protected, CSRF-exempt or not, rate-limited or not).
/// </summary>
public class SecurityInventoryTests
{
    private static readonly string[] ExpectedAnonymous =
    [
        "POST /api/auth/register",
        "POST /api/auth/verify-email",
        "POST /api/auth/resend-email-verification",
        "GET /api/auth/csrf",
        "POST /api/auth/login",
        "POST /api/auth/forgot-password",
        "POST /api/auth/reset-password"
    ];

    private static readonly string[] ExpectedProtected =
    [
        "POST /api/auth/change-password",
        "POST /api/auth/logout",
        "GET /api/auth/me",
        "GET /api/wallet/me",
        "POST /api/wallet/deposit",
        "POST /api/wallet/withdraw",
        "POST /api/wallet/transfer",
        "GET /api/wallet/transactions",
        "GET /api/wallet/transactions/{referenceNumber}"
    ];

    // Pre-login endpoints: there is no session to hijack, and they are rate limited instead.
    private static readonly string[] ExpectedCsrfExempt =
    [
        "POST /api/auth/register",
        "POST /api/auth/verify-email",
        "POST /api/auth/resend-email-verification",
        "POST /api/auth/forgot-password",
        "POST /api/auth/reset-password"
    ];

    private static readonly string[] SafeMethods = ["GET", "HEAD", "OPTIONS", "TRACE"];

    private static readonly HashSet<string> OwnerIdentifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "userId", "walletId", "sourceWalletId", "destinationWalletId", "recipientWalletId",
        "recipientUserId", "initiatedByUserId", "ownerId", "accountId", "customerId", "user", "wallet"
    };

    private sealed record Endpoint(string Method, string Route, ControllerActionDescriptor Descriptor)
    {
        public string Key => $"{Method} /{Route}";
        public IList<object> Metadata => Descriptor.EndpointMetadata;
    }

    private static List<Endpoint> Load(TestApp app)
    {
        var descriptors = app.Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items.OfType<ControllerActionDescriptor>();

        var endpoints = new List<Endpoint>();
        foreach (var descriptor in descriptors)
        {
            var methods = descriptor.ActionConstraints?.OfType<HttpMethodActionConstraint>()
                .SelectMany(c => c.HttpMethods).Distinct().ToList() ?? [];
            Assert.True(methods.Count == 1, $"{descriptor.DisplayName} must declare exactly one HTTP method.");
            endpoints.Add(new Endpoint(methods[0], descriptor.AttributeRouteInfo!.Template!, descriptor));
        }
        return endpoints;
    }

    [Fact]
    public async Task Only_the_documented_endpoints_are_anonymous_and_every_other_one_requires_a_signed_in_user()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);
        var endpoints = Load(app);

        // The whole surface is exactly the reviewed list (also guards against the scan silently finding nothing).
        Assert.Equal(ExpectedAnonymous.Concat(ExpectedProtected).Order(), endpoints.Select(e => e.Key).Order());

        var anonymous = endpoints.Where(e => e.Metadata.OfType<IAllowAnonymous>().Any()).Select(e => e.Key).Order().ToArray();
        Assert.Equal(ExpectedAnonymous.Order(), anonymous);

        foreach (var endpoint in endpoints.Where(e => !anonymous.Contains(e.Key)))
            Assert.True(endpoint.Metadata.OfType<IAuthorizeData>().Any(), $"{endpoint.Key} is neither [AllowAnonymous] nor [Authorize].");
    }

    [Fact]
    public async Task The_fallback_policy_protects_anything_nobody_classified()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);

        var fallback = await app.Factory.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();

        Assert.NotNull(fallback);
        Assert.Contains(fallback!.Requirements, requirement => requirement is DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public async Task Every_state_changing_endpoint_is_csrf_protected_except_the_documented_pre_login_ones()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);
        var endpoints = Load(app);
        var unsafeEndpoints = endpoints.Where(e => !SafeMethods.Contains(e.Method)).ToList();

        // Secure by default: the global filter validates every unsafe method...
        var mvc = app.Factory.Services.GetRequiredService<IOptions<MvcOptions>>().Value;
        Assert.Contains(mvc.Filters, filter => filter is AutoValidateAntiforgeryTokenAttribute);

        // ...and exactly the pre-login endpoints opt out, explicitly.
        var exempt = unsafeEndpoints.Where(e => e.Metadata.OfType<IgnoreAntiforgeryTokenAttribute>().Any()).Select(e => e.Key);
        Assert.Equal(ExpectedCsrfExempt.Order(), exempt.Order());

        // Money endpoints also carry the explicit attribute (belt and braces).
        foreach (var endpoint in unsafeEndpoints.Where(e => e.Route.StartsWith("api/wallet", StringComparison.Ordinal)))
            Assert.True(endpoint.Metadata.OfType<ValidateAntiForgeryTokenAttribute>().Any(), $"{endpoint.Key} has no [ValidateAntiForgeryToken].");
    }

    [Fact]
    public async Task Wallet_endpoints_use_the_intended_rate_limit_policies()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);
        var endpoints = Load(app).ToDictionary(e => e.Key);

        string? Policy(string key) => endpoints[key].Metadata.OfType<EnableRateLimitingAttribute>().LastOrDefault()?.PolicyName;

        Assert.Equal("money", Policy("POST /api/wallet/deposit"));
        Assert.Equal("money", Policy("POST /api/wallet/withdraw"));
        Assert.Equal("money", Policy("POST /api/wallet/transfer"));
        Assert.Equal("wallet-read", Policy("GET /api/wallet/me"));
        Assert.Equal("wallet-read", Policy("GET /api/wallet/transactions"));
        Assert.Equal("wallet-read", Policy("GET /api/wallet/transactions/{referenceNumber}"));
    }

    [Fact]
    public async Task No_request_model_accepts_a_user_or_wallet_identifier()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);
        var inspectedModels = 0;

        foreach (var endpoint in Load(app))
        {
            foreach (var parameter in endpoint.Descriptor.Parameters)
            {
                if (parameter.ParameterType == typeof(CancellationToken))
                    continue;

                Assert.False(OwnerIdentifiers.Contains(parameter.Name), $"{endpoint.Key} takes a parameter named '{parameter.Name}'.");

                if (parameter.ParameterType.IsClass && parameter.ParameterType != typeof(string))
                {
                    inspectedModels++;
                    foreach (var property in parameter.ParameterType.GetProperties())
                        Assert.False(OwnerIdentifiers.Contains(property.Name),
                            $"{endpoint.Key}: {parameter.ParameterType.Name}.{property.Name} lets the client name an owner.");
                }
            }
        }

        Assert.True(inspectedModels >= 8, "The scan inspected too few request models to be meaningful.");
    }
    [Fact]
    public async Task Read_only_endpoints_never_demand_a_csrf_token()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);

        var offenders = Load(app)
            .Where(e => SafeMethods.Contains(e.Method))
            .Where(e => e.Metadata.Any(m => m is ValidateAntiForgeryTokenAttribute or AutoValidateAntiforgeryTokenAttribute))
            .Select(e => $"{e.Key}: " + string.Join(", ", e.Metadata
                .Where(m => m is ValidateAntiForgeryTokenAttribute or AutoValidateAntiforgeryTokenAttribute)
                .Select(m => m.GetType().Name)))
            .ToList();

        Assert.True(offenders.Count == 0,
            "GET endpoints carry CSRF validation attributes (on the action or on the controller): " + string.Join("; ", offenders));
    }
}
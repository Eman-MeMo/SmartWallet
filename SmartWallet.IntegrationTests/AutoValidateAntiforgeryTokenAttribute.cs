using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SmartWallet.IntegrationTests;

public class CsrfDiagnosticTests
{
    [Fact]
    public async Task Diagnose_get_csrf()
    {
        await using var app = await TestApp.CreateAsync(seedDefaults: false);
        using var client = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

        var response = await client.GetAsync("/api/auth/csrf");
        var body = await response.Content.ReadAsStringAsync();

        var mvc = app.Factory.Services.GetRequiredService<IOptions<MvcOptions>>().Value;
        var descriptor = app.Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Single(d => d.AttributeRouteInfo?.Template == "api/auth/csrf");

        var report = new StringBuilder();
        report.AppendLine($"Status: {(int)response.StatusCode}");
        report.AppendLine($"Response headers: {response.Headers}");
        report.AppendLine($"Body: '{body}'");
        report.AppendLine("Global MVC filters: " + string.Join(", ", mvc.Filters.Select(f => f.GetType().Name)));
        report.AppendLine("Filters that run for GET /api/auth/csrf: " +
            string.Join(", ", descriptor.FilterDescriptors.Select(f => $"{f.Filter.GetType().Name} ({f.Scope})")));
        report.AppendLine("Attributes on the action: " +
            string.Join(", ", descriptor.EndpointMetadata.Select(m => m.GetType().Name)));

        Assert.True(response.IsSuccessStatusCode, report.ToString());
    }
}
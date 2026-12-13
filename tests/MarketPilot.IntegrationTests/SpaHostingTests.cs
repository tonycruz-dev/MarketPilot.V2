using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MarketPilot.IntegrationTests;

public sealed class SpaHostingTests
{
    [Fact]
    public async Task RootAndDirectClientRoutesServeTheSpaWhileUnknownApiRoutesRemain404()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), "MarketPilot.SpaTest", Guid.NewGuid().ToString("N"));
        var webRoot = Path.Combine(contentRoot, "wwwroot");
        Directory.CreateDirectory(webRoot);
        await File.WriteAllTextAsync(Path.Combine(webRoot, "index.html"), "<!doctype html><title>SPA Fixture</title>", TestContext.Current.CancellationToken);
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:MarketPilot", "Server=(localdb)\\projectModels;Database=MarketPilot_CI_Synthetic;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly");
                builder.UseSetting("ConnectionStrings:MarketPilotIdentity", "Server=(localdb)\\projectModels;Database=MarketPilot_CI_Synthetic;Integrated Security=True;TrustServerCertificate=True");
                builder.UseSetting("SnapshotCollection:Enabled", "false");
                builder.UseContentRoot(contentRoot);
            });
            Assert.Equal(webRoot, factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath);
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Accept.ParseAdd("text/html");

            using var root = await client.GetAsync("/", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, root.StatusCode);
            Assert.Contains("SPA Fixture", await root.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            using var direct = new HttpRequestMessage(HttpMethod.Get, "/ai");
            direct.Headers.Accept.ParseAdd("text/html");
            using var route = await client.SendAsync(direct, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, route.StatusCode);
            Assert.Contains("SPA Fixture", await route.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            using var unknownApi = new HttpRequestMessage(HttpMethod.Get, "/api/v2/does-not-exist");
            unknownApi.Headers.Accept.ParseAdd("text/html");
            using var apiResponse = await client.SendAsync(unknownApi, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, apiResponse.StatusCode);
            Assert.Equal("application/problem+json", apiResponse.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }
}

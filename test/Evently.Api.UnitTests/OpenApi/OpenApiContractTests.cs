using System.Net;
using System.Text.Json;
using FluentAssertions;

namespace Evently.Api.UnitTests.OpenApi;

public sealed class OpenApiContractTests(OpenApiWebApplicationFactory factory)
    : IClassFixture<OpenApiWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task HealthLive_ShouldReturnHealthyWithSecurityAndCorrelationHeaders()
    {
        const string correlationId = "contract-test-corr-123";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-Id", correlationId);

        HttpResponseMessage response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
        response.Headers.GetValues("X-Correlation-Id").Should().ContainSingle().Which.Should().Be(correlationId);
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle().Which.Should().Be("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().ContainSingle().Which.Should().Be("DENY");
    }

    [Fact]
    public async Task OpenApiV1Document_ShouldBeValidAndExposeAllModules()
    {
        HttpResponseMessage response = await _client.GetAsync("/openapi/v1.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        string json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        root.TryGetProperty("openapi", out JsonElement openApiVersion).Should().BeTrue();
        openApiVersion.GetString().Should().StartWith("3.");

        root.TryGetProperty("paths", out JsonElement paths).Should().BeTrue();
        string[] routeKeys = paths.EnumerateObject().Select(p => p.Name).ToArray();

        routeKeys.Should().Contain("/users/register");
        routeKeys.Should().Contain("/users/profile");
        routeKeys.Should().Contain("/events");
        routeKeys.Should().Contain("/categories");
        routeKeys.Should().Contain("/ticket-types");
        routeKeys.Should().Contain("/carts");
        routeKeys.Should().Contain("/orders");
        routeKeys.Should().Contain("/tickets/{id}");
        routeKeys.Should().Contain("/attendees/check-in");
    }

    [Fact]
    public async Task OpenApiV1Document_ShouldMatchCommittedRouteSnapshot()
    {
        HttpResponseMessage response = await _client.GetAsync("/openapi/v1.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        string json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        string[] actualRoutes = document.RootElement
            .GetProperty("paths")
            .EnumerateObject()
            .SelectMany(path => path.Value
                .EnumerateObject()
                .Select(method => $"{method.Name.ToUpperInvariant()} {path.Name}"))
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();

        string snapshotPath = Path.Combine(AppContext.BaseDirectory, "OpenApi", "openapi-v1.routes.snapshot.json");
        string snapshotJson = await File.ReadAllTextAsync(snapshotPath);
        string[] expectedRoutes = JsonSerializer.Deserialize<string[]>(snapshotJson)!;

        actualRoutes.Should().Equal(expectedRoutes);
    }

    [Fact]
    public async Task ScalarApiReference_ShouldServeInteractiveDocumentationUi()
    {
        HttpResponseMessage response = await _client.GetAsync("/scalar/v1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("scalar");
    }
}

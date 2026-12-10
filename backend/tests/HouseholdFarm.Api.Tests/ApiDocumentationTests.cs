using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HouseholdFarm.Api.Tests;

public class ApiDocumentationTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory(DisplayName = "Môi trường Development mở tài liệu OpenAPI và Swagger UI")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task Development_ServesApiDocumentation(string path)
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();

        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact(DisplayName = "Tài liệu OpenAPI liệt kê API đăng nhập, thửa đất và khai báo access token để thử API trên Swagger UI")]
    public async Task Development_DocumentListsAuthEndpointsAndBearerScheme()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();

        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", ct);

        var paths = document.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/auth/me", out _));
        Assert.True(paths.TryGetProperty("/api/plots", out _));
        Assert.True(paths.TryGetProperty("/api/plots/{id}", out _));
        var scheme = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
    }

    [Fact(DisplayName = "Tài liệu OpenAPI của POST /api/stock-transactions mô tả phản hồi 201 là một giao dịch, ghi chú dạng danh sách khi gửi lines")]
    public async Task Development_DocumentsStockTransactionCreateResponses()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();

        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", ct);

        var post = document.GetProperty("paths").GetProperty("/api/stock-transactions").GetProperty("post");
        var schema = post.GetProperty("responses").GetProperty("201")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Equal("#/components/schemas/StockTransactionResponse", schema.GetProperty("$ref").GetString());
        Assert.Contains("lines", post.GetProperty("description").GetString());
    }

    [Theory(DisplayName = "Môi trường Production không mở tài liệu OpenAPI và Swagger UI")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task Production_HidesApiDocumentation(string path)
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Production")).CreateClient();

        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public class FileStorageSetupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact(DisplayName = "Ứng dụng khi test dùng kho trên máy ở thư mục tạm, giới hạn yêu cầu vừa đủ 5 ảnh × 5 MB")]
    public void TestHost_UsesLocalStorageInTempDirectory()
    {
        var storage = factory.Services.GetRequiredService<IFileStorage>();
        var options = factory.Services.GetRequiredService<IOptions<StorageOptions>>().Value;
        var form = factory.Services.GetRequiredService<IOptions<FormOptions>>().Value;

        Assert.IsType<LocalFileStorage>(storage);
        Assert.Equal(ApiFactory.StorageRoot, options.LocalRoot);
        Assert.Equal(2 * 1024 * 1024, options.AvatarMaxBytes);
        Assert.Equal(5 * 1024 * 1024, options.EvidenceMaxBytes);
        Assert.Equal((5L * 5 * 1024 * 1024) + (1024 * 1024), form.MultipartBodyLengthLimit);
    }

    [Fact(DisplayName = "Chọn Supabase mà thiếu địa chỉ hoặc khóa service thì báo lỗi cấu hình, không chạy với kho thiếu")]
    public void SupabaseWithoutSettings_FailsValidation()
    {
        using var services = Services(new() { ["Storage:Provider"] = "Supabase", ["Storage:SupabaseUrl"] = "https://x.supabase.co" });

        var error = Assert.Throws<OptionsValidationException>(
            () => services.GetRequiredService<IOptions<StorageOptions>>().Value);
        Assert.Contains("Storage:SupabaseServiceKey", error.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Chọn Supabase đủ cấu hình thì kho là SupabaseFileStorage")]
    public void SupabaseWithSettings_UsesSupabaseStorage()
    {
        using var services = Services(new()
        {
            ["Storage:Provider"] = "Supabase",
            ["Storage:SupabaseUrl"] = "https://x.supabase.co",
            ["Storage:SupabaseServiceKey"] = "khoa-gia",
        });

        Assert.IsType<SupabaseFileStorage>(services.GetRequiredService<IFileStorage>());
    }

    [Fact(DisplayName = "Phản hồi ảnh: đúng Content-Type, Cache-Control private, nosniff, Vary theo Authorization")]
    public void ImageResult_SetsHeaders()
    {
        var controller = new TestController { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };

        var result = controller.Image(new StoredFile(StorageTestFiles.Png(), "image/png"));

        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(StorageTestFiles.Png(), result.FileContents);
        var headers = controller.Response.Headers;
        Assert.Equal("private, max-age=3600", headers.CacheControl.ToString());
        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.Equal("Authorization", headers.Vary.ToString());
    }

    private static ServiceProvider Services(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection()
            .AddLogging()
            .AddFileStorage(configuration)
            .BuildServiceProvider();
    }

    private sealed class TestController : ControllerBase;
}

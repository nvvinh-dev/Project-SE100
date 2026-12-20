using HouseholdFarm.Api.Common.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Tests.Common.Storage;

/// <summary>Vài byte đầu hợp lệ của từng định dạng ảnh; test không cần ảnh thật.</summary>
internal static class StorageTestFiles
{
    public static async Task<ByteArrayContent> TruncateMultipartAsync(MultipartFormDataContent form, CancellationToken ct)
    {
        var bytes = await form.ReadAsByteArrayAsync(ct);
        // Cắt ngay trong tệp cuối, để Content-Length vẫn khớp với số byte thực gửi.
        var end = bytes.AsSpan().LastIndexOf("\r\n--"u8);
        Assert.True(end > 0);
        var content = new ByteArrayContent(bytes, 0, end - 1);
        content.Headers.ContentType = form.Headers.ContentType;
        return content;
    }

    public static byte[] Jpeg(int length = 16) => WithHeader([0xFF, 0xD8, 0xFF, 0xE0], length);

    public static byte[] Png(int length = 16) => WithHeader([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], length);

    public static byte[] WebP(int length = 16) => WithHeader("RIFF\0\0\0\0WEBP"u8.ToArray(), length);

    public static byte[] Pdf(int length = 16) => WithHeader("%PDF-1.7"u8.ToArray(), length);

    /// <summary>Tệp gửi lên với tên, kiểu nội dung tùy ý: backend không được tin hai thông tin này.</summary>
    public static IFormFile FormFile(byte[] content, string name = "file", string fileName = "anh.jpg", string contentType = "image/jpeg") =>
        new FormFile(new MemoryStream(content), 0, content.Length, name, fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };

    public static IOptions<StorageOptions> Options(string? localRoot = null) =>
        Microsoft.Extensions.Options.Options.Create(new StorageOptions { LocalRoot = localRoot });

    public static string NewTempDirectory() =>
        Path.Combine(Path.GetTempPath(), "householdfarm-tests", Guid.NewGuid().ToString("N"));

    private static byte[] WithHeader(byte[] header, int length)
    {
        var content = new byte[Math.Max(length, header.Length)];
        header.CopyTo(content, 0);
        return content;
    }
}

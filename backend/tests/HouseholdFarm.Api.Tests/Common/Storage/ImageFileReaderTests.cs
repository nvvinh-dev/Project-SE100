using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using Microsoft.AspNetCore.Http;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public class ImageFileReaderTests
{
    private const int MB = 1024 * 1024;

    private readonly ImageFileReader _reader = new(StorageTestFiles.Options());

    [Fact(DisplayName = "BR-GEN-16: tệp PDF đặt đuôi .jpg, kiểu image/jpeg bị từ chối với FILE_INVALID gắn vào trường file")]
    public async Task ReadAvatar_PdfRenamedAsJpg_IsRejected()
    {
        var file = StorageTestFiles.FormFile(StorageTestFiles.Pdf(), fileName: "anh.jpg", contentType: "image/jpeg");

        var error = await Assert.ThrowsAsync<AppException>(() => _reader.ReadAvatarAsync(file, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCodes.FileInvalid, error.Code);
        Assert.Equal(["Chỉ nhận ảnh JPEG, PNG hoặc WebP."], error.Errors![ImageFileReader.AvatarField]);
    }

    [Fact(DisplayName = "BR-GEN-16: ảnh đại diện JPEG 3 MB bị từ chối vì quá 2 MB")]
    public async Task ReadAvatar_OverTwoMegabytes_IsRejected()
    {
        var file = StorageTestFiles.FormFile(StorageTestFiles.Jpeg(3 * MB));

        var error = await Assert.ThrowsAsync<AppException>(() => _reader.ReadAvatarAsync(file, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCodes.FileInvalid, error.Code);
        Assert.Equal(["Ảnh đại diện tối đa 2 MB."], error.Errors![ImageFileReader.AvatarField]);
    }

    [Fact(DisplayName = "BR-GEN-16: ảnh đại diện đúng 2 MB được nhận")]
    public async Task ReadAvatar_ExactlyTwoMegabytes_IsAccepted()
    {
        var image = await _reader.ReadAvatarAsync(
            StorageTestFiles.FormFile(StorageTestFiles.Jpeg(2 * MB)),
            TestContext.Current.CancellationToken);

        Assert.Equal(2 * MB, image.Content.Length);
    }

    [Theory(DisplayName = "BR-GEN-16: định dạng lấy từ byte đầu của tệp, không theo tên tệp hay kiểu gửi lên")]
    [InlineData("jpeg", ImageFormat.Jpeg)]
    [InlineData("png", ImageFormat.Png)]
    [InlineData("webp", ImageFormat.WebP)]
    public async Task ReadAvatar_DetectsFormatFromContent(string kind, ImageFormat expected)
    {
        var content = kind switch
        {
            "jpeg" => StorageTestFiles.Jpeg(),
            "png" => StorageTestFiles.Png(),
            _ => StorageTestFiles.WebP(),
        };
        // Tên và kiểu gửi lên cố ý sai.
        var file = StorageTestFiles.FormFile(content, fileName: "tai-lieu.pdf", contentType: "application/pdf");

        var image = await _reader.ReadAvatarAsync(file, TestContext.Current.CancellationToken);

        Assert.Equal(expected, image.Format);
        Assert.Equal(content, image.Content);
    }

    [Fact(DisplayName = "BR-GEN-16: tệp rỗng, tệp chỉ có chữ RIFF mà không phải WebP bị từ chối")]
    public async Task ReadAvatar_EmptyOrFakeRiff_IsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var content in new[] { Array.Empty<byte>(), "RIFF\0\0\0\0WAVE"u8.ToArray() })
        {
            var error = await Assert.ThrowsAsync<AppException>(
                () => _reader.ReadAvatarAsync(StorageTestFiles.FormFile(content), ct));
            Assert.Equal(ErrorCodes.FileInvalid, error.Code);
        }
    }

    [Fact(DisplayName = "Không gửi tệp ảnh đại diện thì VALIDATION_ERROR ở trường file")]
    public async Task ReadAvatar_NoFile_IsValidationError()
    {
        var error = await Assert.ThrowsAsync<AppException>(() => _reader.ReadAvatarAsync(null, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCodes.ValidationError, error.Code);
        Assert.True(error.Errors!.ContainsKey(ImageFileReader.AvatarField));
    }

    [Fact(DisplayName = "BR-GEN-16: 0 ảnh minh chứng hợp lệ, 5 ảnh được nhận, 6 ảnh bị từ chối ở trường photos")]
    public async Task ReadEvidence_CountLimit()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty(await _reader.ReadEvidenceAsync([], ct));
        Assert.Empty(await _reader.ReadEvidenceAsync(null, ct));

        Assert.Equal(5, (await _reader.ReadEvidenceAsync(Photos(5), ct)).Count);

        var error = await Assert.ThrowsAsync<AppException>(() => _reader.ReadEvidenceAsync(Photos(6), ct));
        Assert.Equal(ErrorCodes.FileInvalid, error.Code);
        Assert.Equal(["Chỉ gửi được tối đa 5 ảnh minh chứng."], error.Errors![ImageFileReader.EvidenceField]);
    }

    [Fact(DisplayName = "BR-GEN-16: ảnh minh chứng tối đa 5 MB mỗi ảnh, một ảnh quá cỡ thì cả lần gửi bị từ chối")]
    public async Task ReadEvidence_OneTooLarge_IsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Single(await _reader.ReadEvidenceAsync([Photo(StorageTestFiles.Jpeg(5 * MB))], ct));

        var error = await Assert.ThrowsAsync<AppException>(
            () => _reader.ReadEvidenceAsync([Photo(StorageTestFiles.Png()), Photo(StorageTestFiles.Jpeg((5 * MB) + 1))], ct));

        Assert.Equal(ErrorCodes.FileInvalid, error.Code);
        Assert.Equal(["Mỗi ảnh minh chứng tối đa 5 MB."], error.Errors![ImageFileReader.EvidenceField]);
    }

    private static IFormFile Photo(byte[] content) => StorageTestFiles.FormFile(content, name: ImageFileReader.EvidenceField);

    private static IFormFile[] Photos(int count) =>
        Enumerable.Range(0, count).Select(_ => Photo(StorageTestFiles.Jpeg())).ToArray();
}

using System.Net;
using System.Text.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Tests.Common.Probe;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public class ImageUploadTests(ProbeApiFactory factory) : IClassFixture<ProbeApiFactory>
{
    [Theory(DisplayName = "BR-GEN-16: yêu cầu quá lớn trả FILE_INVALID đúng trường ảnh")]
    [InlineData("avatar", "file")]
    [InlineData("evidence", "photos")]
    public async Task Upload_TooLarge_ReturnsFileInvalid(string path, string field)
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(new byte[26 * 1024 * 1024]), field, "anh.png");

        var response = await factory.CreateClient().PostAsync($"/api/probe/{path}", content, ct);
        var body = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.Contains("quá lớn", body.GetProperty("errors").GetProperty(field)[0].GetString());
    }

    [Fact(DisplayName = "BR-GEN-16: không có Content-Length, máy chủ báo 413 trong lúc đọc vẫn trả lỗi đúng ô ảnh")]
    public async Task Upload_TooLargeWhileReading_ReturnsFileInvalid()
    {
        var ct = TestContext.Current.CancellationToken;
        var context = await SendUploadAsync(_ => throw new BadHttpRequestException(
            "Request body too large.", StatusCodes.Status413PayloadTooLarge), ct);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: ct);
        Assert.Equal(ErrorCodes.FileInvalid, body.RootElement.GetProperty("code").GetString());
        Assert.Contains("quá lớn", body.RootElement.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact(DisplayName = "BR-GEN-16: lỗi I/O từ luồng yêu cầu không phải lỗi định dạng ảnh")]
    public async Task Upload_ReadFailure_PreservesServerError()
    {
        var ct = TestContext.Current.CancellationToken;
        var context = await SendUploadAsync(_ => throw new IOException("Unexpected end of Stream"), ct);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: ct);
        Assert.Equal(ErrorCodes.InternalError, body.RootElement.GetProperty("code").GetString());
    }

    [Fact(DisplayName = "BR-GEN-16: ngắt kết nối khi đọc multipart không trả lỗi định dạng ảnh")]
    public async Task Upload_RequestAborted_PreservesDisconnect()
    {
        var context = await SendUploadAsync(http =>
        {
            http.RequestAborted = new CancellationToken(canceled: true);
            return 0;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(StatusCodes.Status499ClientClosedRequest, context.Response.StatusCode);
    }

    private Task<HttpContext> SendUploadAsync(Func<HttpContext, int> read, CancellationToken ct) =>
        factory.Server.SendAsync(http =>
        {
            http.Request.Method = HttpMethods.Post;
            http.Request.Path = "/api/probe/avatar";
            http.Request.ContentType = "multipart/form-data; boundary=images";
            http.Request.Headers.TransferEncoding = "chunked";
            http.Request.Body = new TestUploadStream(() => read(http));
        }, ct);

    private sealed class TestUploadStream(Func<int> read) : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(read());

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(read());
    }

    [Fact(DisplayName = "BR-GEN-16: multipart thiếu ranh giới trả lỗi tệp, không lộ chi tiết máy chủ")]
    public async Task Upload_MissingBoundary_ReturnsFileInvalid()
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new ByteArrayContent(StorageTestFiles.Png());
        content.Headers.ContentType = new("multipart/form-data");

        var response = await factory.CreateClient().PostAsync("/api/probe/avatar", content, ct);
        var body = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.Contains("Dữ liệu ảnh", body.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact(DisplayName = "BR-GEN-16: MVC vẫn nhận đủ nội dung ảnh sau kiểm tra dung lượng")]
    public async Task Upload_ValidForm_BindsFile()
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent();
        var bytes = StorageTestFiles.Png();
        content.Add(new ByteArrayContent(bytes), "file", "anh.png");

        var response = await factory.CreateClient().PostAsync("/api/probe/avatar", content, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(bytes.Length, (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("length").GetInt32());
    }
}

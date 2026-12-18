using System.Net;
using System.Text;
using System.Text.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;

namespace HouseholdFarm.Api.Tests.Common.Storage;

/// <summary>
/// Kho Supabase chạy với bộ mô phỏng HTTP: kiểm tra yêu cầu gửi đi đúng REST API của Supabase Storage, đúng bucket riêng tư,
/// và cách xử lý phản hồi lỗi. Không gọi Supabase thật.
/// </summary>
public class SupabaseFileStorageTests
{
    private const string ServiceKey = "khoa-service-gia-cho-test";

    private readonly FakeSupabase _supabase = new();
    private readonly CapturingLogger<SupabaseFileStorage> _logger = new();
    private readonly SupabaseFileStorage _storage;

    public SupabaseFileStorageTests()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new StorageOptions
        {
            Provider = StorageProvider.Supabase,
            SupabaseUrl = "https://du-an-demo.supabase.co/",
            Bucket = "household-farm-private",
            SupabaseServiceKey = ServiceKey,
        });
        _storage = new SupabaseFileStorage(new HttpClient(_supabase), options, _logger);
    }

    [Fact(DisplayName = "Supabase: lưu tệp gửi POST tới bucket riêng tư kèm khóa service, kiểu ảnh theo đuôi khóa")]
    public async Task Save_PostsToPrivateBucket()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        _supabase.Respond(HttpStatusCode.OK, """{"Key":"x"}""");

        await _storage.SaveAsync(key, StorageTestFiles.Png(), ct);

        var request = Assert.Single(_supabase.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://du-an-demo.supabase.co/storage/v1/object/household-farm-private/{key}", request.Uri);
        Assert.Equal($"Bearer {ServiceKey}", request.Authorization);
        Assert.Equal(ServiceKey, request.ApiKey);
        Assert.Equal("image/png", request.ContentType);
        Assert.Equal(StorageTestFiles.Png(), request.Body);
    }

    [Fact(DisplayName = "Supabase: đọc tệp qua đường dẫn cần xác thực, không dùng đường dẫn công khai hay ký sẵn")]
    public async Task Read_UsesAuthenticatedEndpoint()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);
        _supabase.Respond(HttpStatusCode.OK, StorageTestFiles.Jpeg(), "application/octet-stream");

        var file = await _storage.ReadAsync(key, ct);

        Assert.NotNull(file);
        Assert.Equal(StorageTestFiles.Jpeg(), file.Content);
        // Kiểu nội dung lấy theo khóa tệp, không theo kiểu kho trả về.
        Assert.Equal("image/jpeg", file.ContentType);
        var request = Assert.Single(_supabase.Requests);
        Assert.Equal($"https://du-an-demo.supabase.co/storage/v1/object/authenticated/household-farm-private/{key}", request.Uri);
        Assert.DoesNotContain("/public/", request.Uri, StringComparison.Ordinal);
        Assert.DoesNotContain("/sign/", request.Uri, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "Supabase: không có tệp (404, hoặc 400 kèm statusCode 404) thì đọc trả null, xóa coi như xong")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.BadRequest, """{"statusCode":"404","error":"not_found","message":"Object not found"}""")]
    public async Task NotFound_IsNotAnError(HttpStatusCode status, string body)
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);
        _supabase.Respond(status, body);
        _supabase.Respond(status, body);

        Assert.Null(await _storage.ReadAsync(key, ct));
        await _storage.DeleteAsync(key, ct);

        Assert.Equal(HttpMethod.Delete, _supabase.Requests[1].Method);
        Assert.Equal($"https://du-an-demo.supabase.co/storage/v1/object/household-farm-private/{key}", _supabase.Requests[1].Uri);
    }

    [Fact(DisplayName = "Supabase lỗi 500, 400 khác, mất kết nối, quá thời gian: FILE_STORAGE_UNAVAILABLE; log không có khóa tệp, khóa service")]
    public async Task Failures_AreStorageUnavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);
        _supabase.Respond(HttpStatusCode.InternalServerError, $"lỗi tại {key}");
        _supabase.Respond(HttpStatusCode.BadRequest, """{"statusCode":"400","error":"InvalidJWT"}""");
        _supabase.Throw(new HttpRequestException("Không kết nối được"));
        _supabase.Throw(new TaskCanceledException("Hết thời gian chờ"));

        foreach (var action in new Func<Task>[]
        {
            () => _storage.SaveAsync(key, StorageTestFiles.Jpeg(), ct),
            () => _storage.ReadAsync(key, ct),
            () => _storage.DeleteAsync(key, ct),
            () => _storage.ReadAsync(key, ct),
        })
        {
            var error = await Assert.ThrowsAsync<AppException>(action);
            Assert.Equal(ErrorCodes.FileStorageUnavailable, error.Code);
        }

        Assert.Equal(4, _logger.Entries.Count);
        Assert.All(_logger.Entries, log =>
        {
            Assert.DoesNotContain(key, log.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(ServiceKey, log.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("supabase.co", log.Message, StringComparison.Ordinal);
        });
    }

    [Fact(DisplayName = "Supabase: liệt kê đi hết các thư mục con, chỉ trả khóa đúng mẫu")]
    public async Task List_WalksFolders()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.CreateVersion7();
        var fileName = $"{Guid.CreateVersion7():D}.jpg";
        _supabase.Respond(HttpStatusCode.OK, """[{"name":"avatars","id":null},{"name":"rac.txt","id":"1"}]""");
        _supabase.Respond(HttpStatusCode.OK, $$"""[{"name":"{{userId:D}}","id":null}]""");
        _supabase.Respond(HttpStatusCode.OK, $$"""[{"name":"{{fileName}}","id":"2"}]""");

        var keys = await _storage.ListAsync(ct).ToListAsync(ct);

        Assert.Equal([$"avatars/{userId:D}/{fileName}"], keys);
        Assert.All(_supabase.Requests, r => Assert.Equal(
            "https://du-an-demo.supabase.co/storage/v1/object/list/household-farm-private",
            r.Uri));
        Assert.Equal(["", "avatars", $"avatars/{userId:D}"], _supabase.Requests.Select(r =>
            JsonDocument.Parse(r.Body).RootElement.GetProperty("prefix").GetString()));
    }

    /// <summary>Bộ mô phỏng REST API của Supabase Storage: trả lần lượt các phản hồi đã xếp, ghi lại yêu cầu.</summary>
    private sealed class FakeSupabase : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();

        public List<RecordedRequest> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body) =>
            _responses.Enqueue(() => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) });

        public void Respond(HttpStatusCode status, byte[] body, string contentType) =>
            _responses.Enqueue(() =>
            {
                var content = new ByteArrayContent(body);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                return new HttpResponseMessage(status) { Content = content };
            });

        public void Throw(Exception exception) => _responses.Enqueue(() => throw exception);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("apikey", out var apiKey) ? apiKey.Single() : null,
                request.Content?.Headers.ContentType?.MediaType,
                request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct)));
            return _responses.Dequeue()();
        }
    }

    private sealed record RecordedRequest(
        HttpMethod Method,
        string Uri,
        string? Authorization,
        string? ApiKey,
        string? ContentType,
        byte[] Body);
}

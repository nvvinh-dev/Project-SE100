using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Common.Storage;

/// <summary>
/// Kho lưu tệp là một bucket riêng tư của Supabase Storage, dùng khi demo (D-57). Gọi REST API của Supabase Storage bằng
/// <see cref="HttpClient"/> với khóa service; trình duyệt không bao giờ thấy khóa này hay địa chỉ của tệp.
/// </summary>
public sealed class SupabaseFileStorage : IFileStorage
{
    private const int ListPageSize = 1000;

    private readonly HttpClient _http;
    private readonly string _bucket;
    private readonly ILogger<SupabaseFileStorage> _logger;

    public SupabaseFileStorage(HttpClient http, IOptions<StorageOptions> options, ILogger<SupabaseFileStorage> logger)
    {
        var settings = options.Value;
        _http = http;
        _http.BaseAddress = new Uri($"{settings.SupabaseUrl!.TrimEnd('/')}/storage/v1/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.SupabaseServiceKey);
        _http.DefaultRequestHeaders.Add("apikey", settings.SupabaseServiceKey);
        _bucket = Uri.EscapeDataString(settings.Bucket);
        _logger = logger;
    }

    public async Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        using var body = new ReadOnlyMemoryContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(ObjectKeys.ContentTypeOf(objectKey));
        using var request = new HttpRequestMessage(HttpMethod.Post, ObjectPath(objectKey)) { Content = body };
        // Ghi đè khi khóa đã có: chỉ gặp khi khôi phục bản sao lưu lên kho còn giữ tệp cũ.
        request.Headers.Add("x-upsert", "true");

        using var response = await SendAsync(request, "lưu", ct);
        await EnsureSuccessAsync(response, "lưu", ct);
    }

    public async Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"object/authenticated/{_bucket}/{EscapeKey(objectKey)}");
        using var response = await SendAsync(request, "đọc", ct);
        if (await IsNotFoundAsync(response, ct))
        {
            return null;
        }

        await EnsureSuccessAsync(response, "đọc", ct);
        return new StoredFile(await response.Content.ReadAsByteArrayAsync(ct), ObjectKeys.ContentTypeOf(objectKey));
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, ObjectPath(objectKey));
        using var response = await SendAsync(request, "xóa", ct);
        if (await IsNotFoundAsync(response, ct))
        {
            return;
        }

        await EnsureSuccessAsync(response, "xóa", ct);
    }

    public async IAsyncEnumerable<string> ListAsync([EnumeratorCancellation] CancellationToken ct)
    {
        // API liệt kê của Supabase trả từng cấp thư mục; mục không có id là thư mục con.
        var folders = new Stack<string>([string.Empty]);
        while (folders.TryPop(out var folder))
        {
            for (var offset = 0; ; offset += ListPageSize)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"object/list/{_bucket}")
                {
                    Content = JsonContent.Create(new
                    {
                        prefix = folder,
                        limit = ListPageSize,
                        offset,
                        sortBy = new { column = "name", order = "asc" },
                    }),
                };
                using var response = await SendAsync(request, "liệt kê", ct);
                await EnsureSuccessAsync(response, "liệt kê", ct);
                var items = await response.Content.ReadFromJsonAsync<List<ListItem>>(ct) ?? [];

                foreach (var item in items)
                {
                    var path = folder.Length == 0 ? item.Name : $"{folder}/{item.Name}";
                    if (item.Id is null)
                    {
                        folders.Push(path);
                    }
                    else if (ObjectKeys.IsValid(path))
                    {
                        yield return path;
                    }
                }

                if (items.Count < ListPageSize)
                {
                    break;
                }
            }
        }
    }

    private string ObjectPath(string objectKey) => $"object/{_bucket}/{EscapeKey(objectKey)}";

    private static string EscapeKey(string objectKey)
    {
        if (!ObjectKeys.IsValid(objectKey))
        {
            throw new ArgumentException("Khóa tệp không đúng mẫu.", nameof(objectKey));
        }

        return string.Join('/', objectKey.Split('/').Select(Uri.EscapeDataString));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string operation, CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw Unavailable(operation, e.GetType().Name);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Hết thời gian chờ của HttpClient, không phải người dùng hủy yêu cầu.
            throw Unavailable(operation, "Timeout");
        }
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            // Đọc hết body để trả kết nối về pool; không ghi body vào log vì có thể chứa đường dẫn tệp.
            await response.Content.ReadAsByteArrayAsync(ct);
            throw Unavailable(operation, $"HTTP {(int)response.StatusCode}");
        }
    }

    // Supabase Storage báo không có tệp bằng 404, hoặc 400 kèm "statusCode":"404" trong body tùy phiên bản.
    private static async Task<bool> IsNotFoundAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return true;
        }

        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            return false;
        }

        var body = await response.Content.ReadAsStringAsync(ct);
        return body.Contains("\"statusCode\":\"404\"", StringComparison.Ordinal)
            || body.Contains("not_found", StringComparison.OrdinalIgnoreCase);
    }

    private Common.Errors.AppException Unavailable(string operation, string reason)
    {
        // Không ghi khóa tệp, địa chỉ, khóa service: chỉ ghi thao tác và lý do ngắn.
        _logger.LogWarning("Supabase Storage lỗi khi {Operation} tệp: {Reason}", operation, reason);
        return FileStorageErrors.Unavailable();
    }

    private sealed record ListItem(string Name, string? Id);
}

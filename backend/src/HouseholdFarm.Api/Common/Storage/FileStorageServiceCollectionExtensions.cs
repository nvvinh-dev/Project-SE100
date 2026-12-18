using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Common.Storage;

public static class FileStorageServiceCollectionExtensions
{
    /// <summary>Kho lưu tệp theo <c>Storage:Provider</c>, bộ đọc ảnh, lệnh sao lưu tệp và giới hạn kích thước yêu cầu.</summary>
    public static IServiceCollection AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(StorageOptions.SectionName);
        services.AddOptions<StorageOptions>()
            .Bind(section)
            .Validate(
                o => o.Provider != StorageProvider.Supabase
                    || (Uri.TryCreate(o.SupabaseUrl, UriKind.Absolute, out var uri)
                        && uri.Scheme is "http" or "https"
                        && !string.IsNullOrWhiteSpace(uri.Host)
                        && !string.IsNullOrWhiteSpace(o.Bucket)
                        && !string.IsNullOrWhiteSpace(o.SupabaseServiceKey)),
                "Kho Supabase cần Storage:SupabaseUrl là địa chỉ HTTP hoặc HTTPS hợp lệ, Storage:Bucket và Storage:SupabaseServiceKey.")
            .Validate(o => o.AvatarMaxBytes > 0 && o.EvidenceMaxBytes > 0, "Giới hạn dung lượng ảnh phải lớn hơn 0.")
            .ValidateOnStart();

        if (section.GetValue<StorageProvider?>(nameof(StorageOptions.Provider)) == StorageProvider.Supabase)
        {
            // Không ghi log của HttpClient: dòng log mặc định chứa địa chỉ đầy đủ, gồm khóa tệp có mã tài khoản.
            services.AddHttpClient<IFileStorage, SupabaseFileStorage>(client => client.Timeout = TimeSpan.FromSeconds(30))
                .RemoveAllLoggers();
        }
        else
        {
            services.AddSingleton<IFileStorage, LocalFileStorage>();
        }

        services.AddSingleton<ImageFileReader>();
        services.AddScoped<FileBackup>();
        services.Configure<MvcOptions>(options => options.Filters.Add<ImageUploadFilter>());

        // Vừa đủ một lần gửi nhiều ảnh minh chứng lớn nhất; JSON của các API khác nhỏ hơn nhiều.
        services.AddOptions<FormOptions>().Configure<IOptions<StorageOptions>>(
            (form, storage) => form.MultipartBodyLengthLimit = storage.Value.MaxRequestBodyBytes);
        services.AddOptions<KestrelServerOptions>().Configure<IOptions<StorageOptions>>(
            (kestrel, storage) => kestrel.Limits.MaxRequestBodySize = storage.Value.MaxRequestBodyBytes);

        return services;
    }
}

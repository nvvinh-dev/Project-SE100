using HouseholdFarm.Api.Common.Errors;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Common.Storage;

// BR-GEN-16: đọc trước khi MVC liên kết dữ liệu để lỗi multipart được trả đúng ô ảnh.
// ReadFormAsync giữ kết quả cho MVC, không đọc lại nội dung tệp.
public sealed class ImageUploadFilter(IOptions<StorageOptions> options) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        var parameters = context.ActionDescriptor.Parameters;
        if (request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true
            && request.HasFormContentType
            && parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Form
                || p.BindingInfo?.BindingSource == BindingSource.FormFile))
        {
            var field = parameters.Any(p => p.ParameterType == typeof(IFormFile))
                ? ImageFileReader.AvatarField
                : ImageFileReader.EvidenceField;
            const string tooLarge = "Dung lượng yêu cầu quá lớn. Vui lòng chọn ảnh nhỏ hơn.";
            if (request.ContentLength > options.Value.MaxRequestBodyBytes)
            {
                throw AppException.FileInvalid(field, tooLarge);
            }

            try
            {
                await request.ReadFormAsync(context.HttpContext.RequestAborted);
            }
            catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                throw AppException.FileInvalid(field, tooLarge);
            }
            // BR-GEN-16: bộ đọc multipart báo thiếu ranh giới cuối bằng IOException, cùng kiểu với lỗi I/O khác.
            catch (IOException e) when (!context.HttpContext.RequestAborted.IsCancellationRequested
                && e.GetType() == typeof(IOException)
                && e.Source == typeof(MultipartReader).Assembly.GetName().Name
                && e.Message.StartsWith("Unexpected end of Stream", StringComparison.Ordinal))
            {
                throw AppException.FileInvalid(field, "Dữ liệu ảnh không đầy đủ. Vui lòng tải lại ảnh.");
            }
            catch (InvalidDataException)
            {
                throw AppException.FileInvalid(field, "Dữ liệu ảnh không hợp lệ hoặc vượt quá giới hạn dung lượng.");
            }
        }

        await next();
    }
}

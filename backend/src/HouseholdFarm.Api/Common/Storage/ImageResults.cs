using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HouseholdFarm.Api.Common.Storage;

public static class ImageResults
{
    /// <summary>
    /// Trả thẳng byte ảnh thay cho dạng <c>{ data }</c>: <c>Content-Type</c> của ảnh, chỉ trình duyệt của người xem được giữ
    /// bản sao, không cho trình duyệt đoán lại kiểu nội dung.
    /// </summary>
    /// <remarks>
    /// <c>Vary: Authorization</c> để bản sao trong bộ nhớ đệm của trình duyệt không được dùng lại cho phiên đăng nhập khác
    /// trên cùng máy, vì cùng một đường dẫn ảnh có thể được người này xem, người kia không.
    /// </remarks>
    public static FileContentResult Image(this ControllerBase controller, StoredFile file)
    {
        var headers = controller.Response.Headers;
        headers.CacheControl = "private, max-age=3600";
        headers.XContentTypeOptions = "nosniff";
        headers.Append(HeaderNames.Vary, HeaderNames.Authorization);
        return controller.File(file.Content, file.ContentType);
    }
}

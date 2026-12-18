using HouseholdFarm.Api.Common.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HouseholdFarm.Api.Features.Auth;

// Ảnh đọc qua backend để kiểm tra quyền mỗi lần xem (BR-GEN-16); trả thẳng byte ảnh, không bọc dạng { data }.
[ApiController]
[Route("api/avatars")]
[Authorize]
public sealed class AvatarsController(IAvatarService avatarService) : ControllerBase
{
    [HttpGet("{userId:guid}")]
    [Produces("image/jpeg", "image/png", "image/webp")]
    public async Task<IActionResult> GetAsync(Guid userId, CancellationToken ct) =>
        this.Image(await avatarService.GetAsync(userId, ct));
}

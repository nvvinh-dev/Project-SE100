using HouseholdFarm.Api.Common.Storage;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public class ObjectKeysTests
{
    [Fact(DisplayName = "Khóa ảnh đại diện có dạng avatars/<user_id>/<guid>.<đuôi>, đuôi theo định dạng thật")]
    public void ForAvatar_HasDocumentedShape()
    {
        var userId = Guid.CreateVersion7();

        var key = ObjectKeys.ForAvatar(userId, ImageFormat.WebP);

        Assert.Matches($"^avatars/{userId:D}/[0-9a-f-]{{36}}\\.webp$", key);
        Assert.True(ObjectKeys.IsValid(key));
        Assert.NotEqual(key, ObjectKeys.ForAvatar(userId, ImageFormat.WebP));
        Assert.Equal("image/webp", ObjectKeys.ContentTypeOf(key));
    }

    [Fact(DisplayName = "Khóa ảnh minh chứng có dạng households/<hộ>/task-assignments/<lần giao>/<guid>.<đuôi>")]
    public void ForEvidence_HasDocumentedShape()
    {
        var householdId = Guid.CreateVersion7();
        var assignmentId = Guid.CreateVersion7();

        var key = ObjectKeys.ForEvidence(householdId, assignmentId, ImageFormat.Jpeg);

        Assert.Matches($"^households/{householdId:D}/task-assignments/{assignmentId:D}/[0-9a-f-]{{36}}\\.jpg$", key);
        Assert.Equal("image/jpeg", ObjectKeys.ContentTypeOf(key));
    }

    [Fact(DisplayName = "Khóa chỉ dùng được đúng mục đích, đúng chủ")]
    public void IsAvatarOf_IsEvidenceOf_CheckPurposeAndOwner()
    {
        var user = Guid.CreateVersion7();
        var otherUser = Guid.CreateVersion7();
        var household = Guid.CreateVersion7();
        var assignment = Guid.CreateVersion7();
        var avatar = ObjectKeys.ForAvatar(user, ImageFormat.Png);
        var evidence = ObjectKeys.ForEvidence(household, assignment, ImageFormat.Png);

        Assert.True(ObjectKeys.IsAvatarOf(avatar, user));
        Assert.False(ObjectKeys.IsAvatarOf(avatar, otherUser));
        Assert.False(ObjectKeys.IsAvatarOf(evidence, user));
        Assert.True(ObjectKeys.IsEvidenceOf(evidence, household, assignment));
        Assert.False(ObjectKeys.IsEvidenceOf(evidence, household, Guid.CreateVersion7()));
        Assert.False(ObjectKeys.IsEvidenceOf(avatar, household, assignment));
    }

    [Theory(DisplayName = "Khóa không đúng mẫu (đường dẫn lùi thư mục, tên tệp người dùng, đuôi lạ) không hợp lệ")]
    [InlineData("")]
    [InlineData("avatars/../../etc/passwd")]
    [InlineData("avatars/0191d3a2-0000-7000-8000-000000000000/../0191d3a2-0000-7000-8000-000000000001.jpg")]
    [InlineData("avatars/0191d3a2-0000-7000-8000-000000000000/anh-cua-toi.jpg")]
    [InlineData("avatars/0191d3a2-0000-7000-8000-000000000000/0191d3a2-0000-7000-8000-000000000001.pdf")]
    [InlineData("/avatars/0191d3a2-0000-7000-8000-000000000000/0191d3a2-0000-7000-8000-000000000001.jpg")]
    [InlineData("AVATARS/0191d3a2-0000-7000-8000-000000000000/0191d3a2-0000-7000-8000-000000000001.jpg")]
    [InlineData("other/0191d3a2-0000-7000-8000-000000000000/0191d3a2-0000-7000-8000-000000000001.jpg")]
    public void IsValid_RejectsOtherShapes(string key)
    {
        Assert.False(ObjectKeys.IsValid(key));
    }
}

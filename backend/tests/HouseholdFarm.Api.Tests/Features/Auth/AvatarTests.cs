using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Auth;
using HouseholdFarm.Api.Tests.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HouseholdFarm.Api.Tests.Features.Auth;

/// <summary>Đổi, gỡ, xem ảnh đại diện (FR-AUTH-08, BR-USR-18, BR-GEN-16).</summary>
public class AvatarTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string AvatarPath = "/api/auth/avatar";
    private const int Megabyte = 1024 * 1024;

    [Fact(DisplayName = "TC-30: tệp .jpg nội dung PDF, ảnh 3 MB trả FILE_INVALID, giữ ảnh cũ; ảnh 1 MB thay ảnh và xóa tệp cũ")]
    public async Task TC30_UploadAvatar_InvalidThenValid_KeepsOldUntilReplaced()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var client = factory.CreateClientFor(household.Owner);
        await UploadAsync(client, StorageTestFiles.Png(), "cu.png", ct);
        var oldKey = await AvatarKeyAsync(household.Owner.Id, ct);

        // (a) Đuôi .jpg, kiểu image/jpeg nhưng nội dung là PDF.
        var pdf = await PutAvatarAsync(client, StorageTestFiles.Pdf(), "anh.jpg", ct);
        var problem = await pdf.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.Equal("Chỉ nhận ảnh JPEG, PNG hoặc WebP.", problem.GetProperty("errors").GetProperty("file")[0].GetString());

        // (b) Ảnh JPEG 3 MB, quá 2 MB.
        var tooLarge = await PutAvatarAsync(client, StorageTestFiles.Jpeg(3 * Megabyte), "lon.jpg", ct);
        problem = await tooLarge.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.Equal("Ảnh đại diện tối đa 2 MB.", problem.GetProperty("errors").GetProperty("file")[0].GetString());

        Assert.Equal(oldKey, await AvatarKeyAsync(household.Owner.Id, ct));
        Assert.NotNull(await ReadStoredAsync(oldKey!, ct));

        // (c) Ảnh JPEG 1 MB.
        var me = await UploadAsync(client, StorageTestFiles.Jpeg(Megabyte), "moi.jpg", ct);

        var newKey = await AvatarKeyAsync(household.Owner.Id, ct);
        Assert.NotNull(newKey);
        Assert.NotEqual(oldKey, newKey);
        Assert.EndsWith(".jpg", newKey);
        Assert.True(ObjectKeys.IsAvatarOf(newKey, household.Owner.Id));
        Assert.Null(await ReadStoredAsync(oldKey!, ct));
        Assert.Equal(Path.GetFileNameWithoutExtension(newKey), me.GetProperty("avatarVersion").GetString());

        var image = await client.GetAsync($"/api/avatars/{household.Owner.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Megabyte, (await image.Content.ReadAsByteArrayAsync(ct)).Length);
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact(DisplayName = "BR-GEN-16: thiếu ranh giới cuối khi đổi ảnh trả lỗi ở file và giữ nguyên ảnh cũ")]
    public async Task UploadAvatar_TruncatedMultipart_KeepsOldFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var client = factory.CreateClientFor(household.Owner);
        var original = StorageTestFiles.Png();
        await UploadAsync(client, original, "cu.png", ct);
        var oldKey = await AvatarKeyAsync(household.Owner.Id, ct);
        Assert.NotNull(oldKey);
        using var form = new MultipartFormDataContent { { new ByteArrayContent(StorageTestFiles.Jpeg()), "file", "moi.jpg" } };
        using var content = await StorageTestFiles.TruncateMultipartAsync(form, ct);

        var response = await client.PutAsync(AvatarPath, content, ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty("file").EnumerateArray());
        Assert.Equal(oldKey, await AvatarKeyAsync(household.Owner.Id, ct));
        Assert.Equal(original, (await ReadStoredAsync(oldKey, ct))!.Content);
        var path = Path.GetFullPath(Path.Combine(ApiFactory.StorageRoot, oldKey));
        Assert.Equal(path, Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(path)!)));
    }

    [Fact(DisplayName = "BR-USR-18: gỡ ảnh xóa tệp, để trống khóa tệp; me trả avatarVersion null; xem ảnh trả NOT_FOUND")]
    public async Task RemoveAvatar_DeletesFileAndClearsKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var client = factory.CreateClientFor(household.Member);
        await UploadAsync(client, StorageTestFiles.WebP(), "anh.webp", ct);
        var key = await AvatarKeyAsync(household.Member.Id, ct);

        var response = await client.DeleteAsync(AvatarPath, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, data.GetProperty("avatarVersion").ValueKind);
        Assert.Null(await AvatarKeyAsync(household.Member.Id, ct));
        Assert.Null(await ReadStoredAsync(key!, ct));
        await (await client.GetAsync($"/api/avatars/{household.Member.Id}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-GEN-02: người hộ khác, Nhân công cùng hộ đọc ảnh đại diện trả NOT_FOUND")]
    public async Task GetAvatar_ByOutsiderOrWorker_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var other = await factory.CreateHouseholdAsync(ct);
        await UploadAsync(factory.CreateClientFor(household.Owner), StorageTestFiles.Jpeg(), "anh.jpg", ct);
        var path = $"/api/avatars/{household.Owner.Id}";

        await (await factory.CreateClientFor(other.Owner).GetAsync(path, ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        await (await factory.CreateClientFor(household.Worker).GetAsync(path, ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-USR-18: Thành viên hộ xem ảnh Chủ hộ, không xem ảnh người không cùng mùa vụ; danh sách trả avatarVersion")]
    public async Task GetAvatar_ByMember_FollowsMemberListVisibility()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await UploadAsync(factory.CreateClientFor(household.Owner), StorageTestFiles.Jpeg(), "anh.jpg", ct);
        await UploadAsync(factory.CreateClientFor(household.Worker), StorageTestFiles.Png(), "anh.png", ct);
        var memberClient = factory.CreateClientFor(household.Member);

        Assert.Equal(HttpStatusCode.OK, (await memberClient.GetAsync($"/api/avatars/{household.Owner.Id}", ct)).StatusCode);
        // Nhân công chưa cùng mùa vụ với Thành viên hộ nên không nằm trong danh sách Thành viên hộ xem được.
        await (await memberClient.GetAsync($"/api/avatars/{household.Worker.Id}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "T01", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        Assert.Equal(HttpStatusCode.OK, (await memberClient.GetAsync($"/api/avatars/{household.Worker.Id}", ct)).StatusCode);

        var list = (await (await memberClient.GetAsync("/api/members", ct)).ReadJsonAsync(ct)).GetProperty("data");
        var owner = list.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == household.Owner.Id);
        var ownerKey = await AvatarKeyAsync(household.Owner.Id, ct);
        Assert.Equal(Path.GetFileNameWithoutExtension(ownerKey), owner.GetProperty("avatarVersion").GetString());
    }

    [Fact(DisplayName = "FR-AUTH-08: Quản trị hệ thống đổi ảnh của mình, xem ảnh tài khoản thuộc hộ")]
    public async Task SystemAdmin_UploadsOwnAvatar_AndViewsHouseholdAccountAvatar()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateSystemAdminAsync(ct);
        var household = await factory.CreateHouseholdAsync(ct);
        await UploadAsync(factory.CreateClientFor(household.Owner), StorageTestFiles.Jpeg(), "anh.jpg", ct);
        var adminClient = factory.CreateClientFor(admin);

        var me = await UploadAsync(adminClient, StorageTestFiles.Png(), "admin.png", ct);

        Assert.NotNull(me.GetProperty("avatarVersion").GetString());
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/avatars/{admin.Id}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/avatars/{household.Owner.Id}", ct)).StatusCode);
        // Chủ hộ không xem được ảnh của tài khoản Quản trị.
        await (await factory.CreateClientFor(household.Owner).GetAsync($"/api/avatars/{admin.Id}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "FR-AUTH-08: gửi yêu cầu không có tệp trả VALIDATION_ERROR ở ô file")]
    public async Task UploadAvatar_WithoutFile_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        using var content = new MultipartFormDataContent { { new StringContent("x"), "khac" } };

        var response = await factory.CreateClientFor(household.Owner).PutAsync(AvatarPath, content, ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));
    }

    [Theory(DisplayName = "BR-USR-18: kho lỗi khi đổi hoặc gỡ, chỉ thử xóa ảnh cũ và trả trạng thái đã lưu")]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 4)]
    [InlineData(true, 4)]
    public async Task ChangeAvatar_DeleteFails_RetriesOnlyOldFile(bool remove, int failures)
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = household.Owner;
        using var client = factory.CreateClientFor(owner);
        await UploadAsync(client, StorageTestFiles.Png(), "cu.png", ct);
        var oldKey = (await AvatarKeyAsync(owner.Id, ct))!;
        var storage = new FailingDeleteStorage(factory.Services.GetRequiredService<IFileStorage>(), oldKey, failures);
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IFileStorage>(storage)));
        using var retryClient = app.CreateClient();
        retryClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        if (remove)
        {
            var response = await retryClient.DeleteAsync(AvatarPath, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Null((await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("avatarVersion").GetString());
            Assert.Null(await AvatarKeyAsync(owner.Id, ct));
        }
        else
        {
            var bytes = StorageTestFiles.Jpeg();
            var me = await UploadAsync(retryClient, bytes, "moi.jpg", ct);
            var key = await AvatarKeyAsync(owner.Id, ct);
            Assert.NotNull(key);
            Assert.Equal(Path.GetFileNameWithoutExtension(key), me.GetProperty("avatarVersion").GetString());
            Assert.Equal(bytes, await client.GetByteArrayAsync($"/api/avatars/{owner.Id}", ct));
        }

        if (failures == 1)
        {
            Assert.Null(await ReadStoredAsync(oldKey, ct));
            Assert.Equal(2, storage.Attempts);
        }
        else
        {
            Assert.NotNull(await ReadStoredAsync(oldKey, ct));
            Assert.Equal(3, storage.Attempts);
        }
    }

    [Fact(DisplayName = "BR-USR-18: ngắt yêu cầu lúc bắt đầu xóa sau commit vẫn dọn được ảnh cũ")]
    public async Task RemoveAvatar_RequestCanceledAfterCommit_StillDeletesOldFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var owner = (await factory.CreateHouseholdAsync(ct)).Owner;
        await UploadAsync(factory.CreateClientFor(owner), StorageTestFiles.Png(), "cu.png", ct);
        var oldKey = (await AvatarKeyAsync(owner.Id, ct))!;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var storage = new FailingDeleteStorage(factory.Services.GetRequiredService<IFileStorage>(), oldKey, 0, request.Cancel);
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFileStorage>(storage);
            services.AddScoped<ICurrentUser>(_ => TestCurrentUser.For(owner));
        }));
        await using var scope = app.Services.CreateAsyncScope();
        var avatars = scope.ServiceProvider.GetRequiredService<IAvatarService>();

        // Việc đọc lại hồ sơ có thể bị hủy, nhưng giao dịch gỡ ảnh đã commit.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => avatars.RemoveAsync(request.Token));
        Assert.True(request.IsCancellationRequested);
        Assert.Null(await AvatarKeyAsync(owner.Id, ct));
        Assert.Null(await ReadStoredAsync(oldKey, ct));
    }

    [Fact(DisplayName = "BR-USR-18: hai lần đổi liên tiếp chỉ xóa ảnh đã thay, giữ ảnh hiện hành và ảnh tài khoản khác")]
    public async Task UploadAvatar_Twice_KeepsCurrentAndOtherUsersFiles()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        using var client = factory.CreateClientFor(household.Owner);
        await UploadAsync(factory.CreateClientFor(household.Member), StorageTestFiles.Png(), "khac.png", ct);
        var other = (await AvatarKeyAsync(household.Member.Id, ct))!;
        await UploadAsync(client, StorageTestFiles.Png(), "a.png", ct);
        var first = (await AvatarKeyAsync(household.Owner.Id, ct))!;
        await UploadAsync(client, StorageTestFiles.Jpeg(), "b.jpg", ct);
        var second = (await AvatarKeyAsync(household.Owner.Id, ct))!;
        await UploadAsync(client, StorageTestFiles.WebP(), "c.webp", ct);

        Assert.Null(await ReadStoredAsync(first, ct));
        Assert.Null(await ReadStoredAsync(second, ct));
        Assert.Equal(StorageTestFiles.WebP(), await client.GetByteArrayAsync($"/api/avatars/{household.Owner.Id}", ct));
        Assert.NotNull(await ReadStoredAsync(other, ct));
    }

    [Fact(DisplayName = "BR-USR-18: khóa cũ trỏ nhầm ảnh tài khoản khác thì không xóa tệp của người đó")]
    public async Task RemoveAvatar_ForeignKey_KeepsOtherUsersFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        using var member = factory.CreateClientFor(household.Member);
        await UploadAsync(member, StorageTestFiles.Png(), "anh.png", ct);
        var otherKey = await AvatarKeyAsync(household.Member.Id, ct);
        await using var db = factory.Postgres.CreateDbContext();
        await db.Users.Where(u => u.Id == household.Owner.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.AvatarObjectKey, otherKey), ct);

        var response = await factory.CreateClientFor(household.Owner).DeleteAsync(AvatarPath, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(await AvatarKeyAsync(household.Owner.Id, ct));
        Assert.Equal(StorageTestFiles.Png(), await member.GetByteArrayAsync($"/api/avatars/{household.Member.Id}", ct));
    }

    [Fact(DisplayName = "BR-GEN-16: ghi khóa mới thất bại thì dọn tệp vừa tải, giữ nguyên ảnh cũ")]
    public async Task UploadAvatar_SaveChangesFails_RollsBackOnlyNewFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var owner = (await factory.CreateHouseholdAsync(ct)).Owner;
        using var client = factory.CreateClientFor(owner);
        await UploadAsync(client, StorageTestFiles.Png(), "cu.png", ct);
        var oldKey = await AvatarKeyAsync(owner.Id, ct);
        var failure = new FailAvatarSave();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(failure))));
        using var failingClient = app.CreateClient();
        failingClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var response = await PutAvatarAsync(failingClient, StorageTestFiles.Jpeg(), "moi.jpg", ct);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
        Assert.NotNull(failure.NewKey);
        Assert.Null(await ReadStoredAsync(failure.NewKey, ct));
        Assert.Equal(oldKey, await AvatarKeyAsync(owner.Id, ct));
        Assert.NotNull(await ReadStoredAsync(oldKey!, ct));
    }

    private sealed class FailAvatarSave : SaveChangesInterceptor
    {
        public string? NewKey { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            NewKey = eventData.Context!.ChangeTracker.Entries<ApplicationUser>()
                .Single(u => u.Property(x => x.AvatarObjectKey).IsModified).Entity.AvatarObjectKey;
            throw new DbUpdateConcurrencyException();
        }
    }

    private sealed class FailingDeleteStorage(IFileStorage inner, string oldKey, int failures, Action? cancel = null) : IFileStorage
    {
        public int Attempts { get; private set; }

        public Task DeleteAsync(string objectKey, CancellationToken ct)
        {
            Assert.Equal(oldKey, objectKey);
            cancel?.Invoke();
            ct.ThrowIfCancellationRequested();
            if (++Attempts <= failures)
            {
                throw new AppException(ErrorCodes.FileStorageUnavailable, "Kho lỗi.");
            }

            return inner.DeleteAsync(objectKey, ct);
        }

        public Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct) =>
            inner.SaveAsync(objectKey, content, ct);

        public Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct) => inner.ReadAsync(objectKey, ct);

        public IAsyncEnumerable<string> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
    }

    private static async Task<HttpResponseMessage> PutAvatarAsync(
        HttpClient client,
        byte[] bytes,
        string fileName,
        CancellationToken ct)
    {
        var file = new ByteArrayContent(bytes);
        // Kiểu nội dung gửi lên luôn là image/jpeg: backend phải tự nhận định dạng thật theo byte đầu.
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var content = new MultipartFormDataContent { { file, ImageFileReader.AvatarField, fileName } };
        return await client.PutAsync(AvatarPath, content, ct);
    }

    private static async Task<System.Text.Json.JsonElement> UploadAsync(
        HttpClient client,
        byte[] bytes,
        string fileName,
        CancellationToken ct)
    {
        var response = await PutAvatarAsync(client, bytes, fileName, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data");
    }

    private async Task<string?> AvatarKeyAsync(Guid userId, CancellationToken ct)
    {
        await using var db = factory.Postgres.CreateDbContext();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.AvatarObjectKey).SingleAsync(ct);
    }

    private Task<StoredFile?> ReadStoredAsync(string objectKey, CancellationToken ct) =>
        factory.Services.GetRequiredService<IFileStorage>().ReadAsync(objectKey, ct);
}

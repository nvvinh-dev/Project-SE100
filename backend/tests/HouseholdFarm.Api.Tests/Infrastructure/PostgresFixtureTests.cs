namespace HouseholdFarm.Api.Tests.Infrastructure;

public class PostgresFixtureTests
{
    [Fact(DisplayName = "Chỉ dùng PostgreSQL chung cho cả lượt kiểm thử để không dọn kho ảnh khi lớp khác còn chạy")]
    public void PostgresFixture_IsNotRegisteredPerClassOrCollection()
    {
        // Mỗi fixture đều dọn cùng thư mục ảnh khi kết thúc, kể cả khi các lớp khác còn dùng.
        var types = typeof(PostgresFixture).Assembly.GetTypes();
        Assert.DoesNotContain(types, type =>
            typeof(IClassFixture<PostgresFixture>).IsAssignableFrom(type) ||
            typeof(ICollectionFixture<PostgresFixture>).IsAssignableFrom(type));
    }
}

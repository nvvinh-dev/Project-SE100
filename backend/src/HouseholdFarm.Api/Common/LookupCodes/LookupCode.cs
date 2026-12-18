using System.Globalization;

namespace HouseholdFarm.Api.Common.LookupCodes;

/// <summary>
/// Dạng mã tra cứu (BR-GEN-15): tiền tố + ngày tạo theo giờ Việt Nam <c>ddMMyy</c> + <c>-</c> + số thứ tự tối thiểu 3 chữ số,
/// quá 999 thì dài thêm (<c>MV171226-1000</c>), không quay vòng.
/// </summary>
public static class LookupCode
{
    /// <summary>Độ dài cột <c>code</c>: đủ cho số thứ tự 11 chữ số, lớn hơn mọi giá trị của <c>last_number</c> (integer).</summary>
    public const int MaxLength = 20;

    public static string Format(string prefix, DateOnly dateKey, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}{dateKey:ddMMyy}-{number:D3}");
}

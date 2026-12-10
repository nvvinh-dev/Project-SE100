using FluentValidation;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Admin;

public sealed class AdminAccountQueryValidator : AbstractValidator<AdminAccountQuery>
{
    public AdminAccountQueryValidator()
    {
        // page, pageSize do PageQueryValidator chung kiểm tra, không kiểm tra lại ở đây.
        RuleFor(q => q.Sort)
            .Must(sort => sort is null || AdminAccountQuery.SortFields.Contains(sort.TrimStart('-')))
            .WithMessage($"Chỉ sắp xếp được theo: {string.Join(", ", AdminAccountQuery.SortFields)}.");
        // BR-USR-06: danh sách không có tài khoản Quản trị nên không lọc theo vai trò này.
        RuleFor(q => q.Role)
            .Must(role => role is null or UserRole.Owner or UserRole.Member or UserRole.Worker)
            .WithMessage("Vai trò chỉ được là Chủ hộ, Thành viên hộ hoặc Nhân công.");
    }
}

public sealed class ResetAccountPasswordRequestValidator : AbstractValidator<ResetAccountPasswordRequest>
{
    public ResetAccountPasswordRequestValidator()
    {
        RuleFor(r => r.NewPassword).MustBeValidPassword("Vui lòng nhập mật khẩu mới.");
    }
}

public sealed class SupportAccessRequestValidator : AbstractValidator<SupportAccessRequest>
{
    public SupportAccessRequestValidator()
    {
        // BR-GEN-06: lý do không rỗng sau khi bỏ khoảng trắng.
        RuleFor(r => r.Reason)
            .NotEmpty().WithMessage("Vui lòng nhập lý do truy cập hỗ trợ.")
            // Nhật ký lưu lý do đã bỏ khoảng trắng hai đầu nên giới hạn tính trên chuỗi đó.
            .Must(reason => reason is null || reason.Trim().Length <= 500).WithMessage("Lý do tối đa 500 ký tự.");
    }
}

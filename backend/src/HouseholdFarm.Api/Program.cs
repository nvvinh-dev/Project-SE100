using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using HouseholdFarm.Api.Common.Auditing;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.LookupCodes;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Common.Validation;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Data.Seed;
using HouseholdFarm.Api.Features.Admin;
using HouseholdFarm.Api.Features.Ai;
using HouseholdFarm.Api.Features.AuditLogs;
using HouseholdFarm.Api.Features.Auth;
using HouseholdFarm.Api.Features.Crops;
using HouseholdFarm.Api.Features.Expenses;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Harvests;
using HouseholdFarm.Api.Features.Households;
using HouseholdFarm.Api.Features.Notifications;
using HouseholdFarm.Api.Features.Plots;
using HouseholdFarm.Api.Features.Reports.Common;
using HouseholdFarm.Api.Features.Reports.FarmTasks;
using HouseholdFarm.Api.Features.Reports.Finance;
using HouseholdFarm.Api.Features.Reports.Production;
using HouseholdFarm.Api.Features.Reports.Supplies;
using HouseholdFarm.Api.Features.Sales;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Features.Supplies;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;
using Serilog;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Đăng ký Serilog qua DI thay vì logger tĩnh, để nhiều host trong cùng lượt test không giành nhau một logger toàn cục.
builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(
        Path.Combine(builder.Environment.ContentRootPath, "logs", "log-.txt"),
        rollingInterval: RollingInterval.Day));

builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add<ValidationFilter>();
        // Giữ hậu tố Async trong tên action để CreatedAtAction(nameof(GetAsync), ...) tìm được action theo đúng tên hàm.
        options.SuppressAsyncSuffixInActionNames = false;
        options.Filters.Add<ResponseEnvelopeFilter>();
        // Không tự coi thuộc tính không nullable là bắt buộc: validator là nơi duy nhất báo thiếu, bằng tiếng Việt.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    })
    .AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions))
    // ValidationFilter tự trả VALIDATION_ERROR cho lỗi đọc dữ liệu, thay cho phản hồi 400 mặc định của [ApiController].
    .ConfigureApiBehaviorOptions(options => options.SuppressModelStateInvalidFilter = true);

// ProblemDetails và tài liệu OpenAPI dùng cấu hình JSON riêng, tách khỏi cấu hình JSON của controller.
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = AppProblemDetails.Customize);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddScoped<IWarningCollector, WarningCollector>();

// Thông báo mặc định bằng tiếng Việt cho quy tắc nào quên WithMessage.
ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("vi");
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IAppClock, AppClock>();

// Người dùng hiện tại nạp từ database mỗi yêu cầu (D-11), dùng cho Global Query Filter và kiểm tra quyền.
builder.Services.AddAppAuthentication();

// Chuỗi kết nối đọc lúc tạo DbContext, không đọc lúc khởi động, để test thay được bằng database của Testcontainers.
// Không bật EnableRetryOnFailure: cơ chế tự thử lại không chạy được với giao dịch database mở bằng tay.
builder.Services.AddScoped<CommonColumnsInterceptor>();
builder.Services.AddSingleton<ILookupCodeGenerator, LookupCodeGenerator>();
builder.Services.AddScoped<LookupCodeInterceptor>();
builder.Services.AddSingleton<AuditLogImmutabilityInterceptor>();
builder.Services.AddDbContext<AppDbContext>((services, options) => options
    .UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Default"))
    .UseSnakeCaseNamingConvention()
    .AddInterceptors(
        services.GetRequiredService<CommonColumnsInterceptor>(),
        // Sau CommonColumnsInterceptor: mã tra cứu lấy ngày từ CreatedAt, hộ từ HouseholdId vừa điền (BR-GEN-15).
        services.GetRequiredService<LookupCodeInterceptor>(),
        services.GetRequiredService<AuditLogImmutabilityInterceptor>()));

// Scoped để dùng chung AppDbContext với service gọi nó: nhật ký được lưu cùng lần SaveChangesAsync của thao tác (BR-GEN-07).
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
builder.Services.AddScoped<ICrossHouseholdAuditLogger, AuditLogger>();

// Điểm nối giữa các module: scoped để bên gọi và bên được gọi dùng chung một AppDbContext, một giao dịch database.
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<ISaleHarvestLinkService, SaleHarvestLinkService>();
builder.Services.AddScoped<ISeasonFinanceService, SeasonFinanceService>();
builder.Services.AddScoped<IFinanceReportService, FinanceReportService>();
builder.Services.AddScoped<ISupplyReportService, SupplyReportService>();
builder.Services.AddScoped<IProduceStockService, ProduceStockService>();
builder.Services.AddScoped<ISeasonStateGuard, SeasonStateGuard>();

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IAvatarService, AvatarService>();
builder.Services.AddScoped<IPlotService, PlotService>();
builder.Services.AddScoped<ICropService, CropService>();
builder.Services.AddScoped<IHouseholdService, HouseholdService>();
builder.Services.AddScoped<IMemberService, MemberService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<ISeasonService, SeasonService>();
builder.Services.AddScoped<ISeasonAssignmentService, SeasonAssignmentService>();
builder.Services.AddScoped<ISeasonNoteService, SeasonNoteService>();
builder.Services.AddScoped<ISeasonSupplyPlanService, SeasonSupplyPlanService>();
builder.Services.AddScoped<IFarmTaskService, FarmTaskService>();
builder.Services.AddScoped<IFarmTaskAssignmentService, FarmTaskAssignmentService>();
builder.Services.AddScoped<IFarmTaskAssignmentHistoryService, FarmTaskAssignmentHistoryService>();
builder.Services.AddScoped<ISupplyService, SupplyService>();
builder.Services.AddScoped<IHarvestService, HarvestService>();
builder.Services.AddScoped<IProduceStockAdjustmentService, ProduceStockAdjustmentService>();
builder.Services.AddScoped<StockLedger>();
builder.Services.AddScoped<StockOperations>();
builder.Services.AddScoped<IStockTransactionService, StockTransactionService>();
builder.Services.AddScoped<IExpenseService, ExpenseService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<ISaleService, SaleService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IReportAccessService, ReportAccessService>();
builder.Services.AddSingleton<ExcelReportWriter>();
builder.Services.AddSingleton<PdfReportWriter>();
builder.Services.AddScoped<IReportExportService, ReportExportService>();
builder.Services.AddScoped<IPreviousSeasonService, PreviousSeasonService>();
builder.Services.AddScoped<IProductionReportService, ProductionReportService>();
builder.Services.AddScoped<IFarmTaskReportService, FarmTaskReportService>();

// Dịch vụ AI qua interface của nhóm (D-44); singleton để dùng lại một kết nối tới nhà cung cấp.
builder.Services.Configure<AIOptions>(builder.Configuration.GetSection(AIOptions.SectionName));
builder.Services.AddSingleton<IAIClient, GeminiAIClient>();
builder.Services.AddScoped<IAIUsageService, AIUsageService>();
builder.Services.AddScoped<AssistantToolbox>();
builder.Services.AddScoped<IAIAssistantService, AIAssistantService>();
builder.Services.AddScoped<IAISeasonSummaryService, AISeasonSummaryService>();
builder.Services.AddScoped<IAITaskEntryDraftService, AITaskEntryDraftService>();
builder.Services.AddScoped<IAITaskPlanDraftService, AITaskPlanDraftService>();

builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<INotificationInboxService, NotificationInboxService>();
builder.Services.AddScoped<TimeNotificationService>();

// Kho lưu tệp ảnh riêng tư: thư mục trên máy khi phát triển, test; Supabase Storage khi demo (D-57).
builder.Services.AddFileStorage(builder.Configuration);
builder.Services.AddScoped<IFileReferenceSource, AvatarFileReferenceSource>();
builder.Services.AddScoped<IFileReferenceSource, EvidenceFileReferenceSource>();
builder.Services.AddScoped<DevDataSeeder>();

var app = builder.Build();

// `dotnet run -- --seed`: tạo dữ liệu mẫu rồi thoát, không mở máy chủ; chạy lại lệnh không có --seed để dùng ứng dụng.
if (args.Contains("--seed"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DevDataSeeder>().SeedAsync(app.Lifetime.ApplicationStopping);
    return;
}

// `dotnet run -- --backup-files <thư mục>`, `--restore-files <thư mục>`: sao lưu, khôi phục tệp của kho lưu tệp rồi thoát.
if (FileBackupCommand.Parse(args) is { } fileBackupCommand)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FileBackup>().RunAsync(fileBackupCommand, app.Lifetime.ApplicationStopping);
    return;
}

// Chỉ ghi phương thức, đường dẫn, mã trả về và thời gian; không ghi query string vì có thể chứa số điện thoại khi tìm kiếm.
app.UseSerilogRequestLogging();

// Đặt sau ghi log yêu cầu để log ghi đúng mã HTTP cuối cùng, không ghi lỗi hai lần.
app.UseExceptionHandler();
// Lỗi framework trả về không có body (route không khớp, xác thực từ chối) cũng thành ProblemDetails.
app.UseStatusCodePages();

// Tài liệu API và Swagger UI chỉ mở ở môi trường phát triển.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "v1"));
}

app.UseAuthentication();
app.UseAuthorization();
// Sau bước phân quyền theo [Authorize]: yêu cầu thiếu token đã bị từ chối, chỉ còn yêu cầu cần nạp người dùng.
app.UseMiddleware<CurrentUserMiddleware>();

app.MapControllers();

app.Run();

// Tên trường camelCase và DateOnly dạng yyyy-MM-dd là mặc định của cấu hình JSON cho web.
static void ConfigureJson(JsonSerializerOptions options) =>
    // Enum gửi, nhận dạng chuỗi đúng tên enum; không nhận số để giá trị luôn đọc được.
    options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));

// Cho phép project test dựng ứng dụng bằng WebApplicationFactory<Program>.
public partial class Program;

using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QuestPDF.Infrastructure;
using Wigo.Data;
using Wigo.Models;
using Wigo.Services;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("RouterAi", c =>
    c.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("RouterAi:TimeoutSeconds", 60)));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("ocr", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RouterAi:OcrPerMinute", 10),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // 1w31: gợi ý vùng che bằng AI, mỗi trang một lần gọi.
    options.AddPolicy("redactai", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        "ra|" + (httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RouterAi:RedactSuggestPerMinute", 40),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // 1w1 đợt E: các POST ẩn danh của link nộp cho người ngoài (nộp, đọc QR tài khoản) giới hạn theo địa chỉ IP; OCR của họ dùng thêm chính sách "ocr".
    options.AddPolicy("guest", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        "g|" + (httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon"),
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("Guest:RequestsPerMinute", 12),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.AddPolicy("ocrlab", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("OcrLab:RequestsPerMinute", 60),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            success = false,
            message = "Bạn gửi quá nhiều yêu cầu, vui lòng thử lại sau một phút."
        }, token);
    };
});
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<WigoDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<User, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.SignIn.RequireConfirmedEmail = false;
    options.Password.RequireDigit = false;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
})
.AddEntityFrameworkStores<WigoDbContext>()
.AddClaimsPrincipalFactory<WigoClaimsPrincipalFactory>()
.AddDefaultTokenProviders();

// Role changes, locks and password resets call UpdateSecurityStampAsync; the cookie is re-validated every minute so they take effect fast.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/Login";
    // Member pages ("Giao dịch của tôi", "Bổ sung chứng từ") sign in with a phone number instead.
    options.Events.OnRedirectToLogin = context =>
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var target = path.StartsWith("/Expenses/MyExpenses", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/Expenses/Resubmit", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/Expenses/Create", StringComparison.OrdinalIgnoreCase)
            ? context.RedirectUri.Replace("/Account/Login", "/Account/MemberLogin")
            : context.RedirectUri;
        context.Response.Redirect(target);
        return Task.CompletedTask;
    };
});

builder.Services.AddScoped<IExpenseService, ExpenseService>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<IPublicPortalService, PublicPortalService>();
builder.Services.AddScoped<IReportExportService, ReportExportService>();
builder.Services.AddScoped<IRouterAiService, RouterAiService>();
builder.Services.AddScoped<ICachedOcrService, CachedOcrService>();
builder.Services.AddScoped<IDocumentCheckService, DocumentCheckService>();
builder.Services.AddScoped<IExpenseDraftService, ExpenseDraftService>();
builder.Services.AddSingleton<OcrCatalogSettings>();
builder.Services.AddScoped<IOcrModelCatalog, OcrModelCatalog>();
builder.Services.AddScoped<IOcrLabService, OcrLabService>();
builder.Services.AddScoped<IWigoUiService, WigoUiService>();
builder.Services.AddScoped<IProjectAccessService, ProjectAccessService>();
builder.Services.AddScoped<IProjectInviteService, ProjectInviteService>();
builder.Services.AddScoped<ISubmitLinkService, SubmitLinkService>();
builder.Services.AddScoped<IRefundService, RefundService>();
builder.Services.AddScoped<ISponsorService, SponsorService>();
builder.Services.AddScoped<IRedactionService, RedactionService>();
builder.Services.AddScoped<IRedactionSuggestService, RedactionSuggestService>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();

// Member sign-in by phone + SMS OTP. "Sms:Provider": "Esms" | "Twilio" | "Log" (default: no SMS, code in the log /
// on screen in Development).
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IMemberOtpService, MemberOtpService>();
switch ((builder.Configuration["Sms:Provider"] ?? "Log").Trim().ToLowerInvariant())
{
    case "esms":
        builder.Services.AddHttpClient<Wigo.Services.Sms.ISmsSender, Wigo.Services.Sms.EsmsSmsSender>();
        break;
    case "twilio":
        builder.Services.AddHttpClient<Wigo.Services.Sms.ISmsSender, Wigo.Services.Sms.TwilioSmsSender>();
        break;
    default:
        builder.Services.AddSingleton<Wigo.Services.Sms.ISmsSender, Wigo.Services.Sms.LogSmsSender>();
        break;
}
builder.Services.AddHttpContextAccessor();
Wigo.Helpers.WigoPlan.Configure(builder.Configuration["Wigo:Plan"]);
// EPPlus 8 refuses to create workbooks until a license is chosen. Set "EPPlus:ExcelPackage:License" in
// appsettings for a commercial key; otherwise the non-commercial license is used (student / non-profit project).
if (string.IsNullOrWhiteSpace(builder.Configuration["EPPlus:ExcelPackage:License"]))
    ExcelPackage.License.SetNonCommercialOrganization(builder.Configuration["Wigo:Organization"] ?? "WIGO");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DbInitializer.SeedAsync(scope.ServiceProvider);
}

// HTTPS is opt-in outside Development: the free host URL has no SSL certificate yet.
// Set "Wigo:ForceHttps": true in appsettings.Production.json once SSL is enabled.
var forceHttps = app.Configuration.GetValue("Wigo:ForceHttps", app.Environment.IsDevelopment());

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (forceHttps) app.UseHsts();
}

if (forceHttps) app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

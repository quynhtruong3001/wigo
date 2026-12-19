# Kiến trúc

Tài liệu này mô tả cách mã nguồn được chia lớp, một request đi qua những đâu, các service trong DI làm gì, phần giao diện và phần tích hợp AI. Dữ liệu xem ở [co-so-du-lieu.md](co-so-du-lieu.md), luật nghiệp vụ xem ở [luong-nghiep-vu.md](luong-nghiep-vu.md).

## Tổng quan

WIGO là một ứng dụng ASP.NET Core MVC (`net9.0`, `Wigo.csproj`) chạy một process duy nhất: controller, view Razor và truy cập dữ liệu nằm chung một project. Không có API riêng cho SPA; ngoại lệ là `POST /api/Chat` và vài endpoint trả JSON (OCR, bật/tắt công khai) mà trang Razor gọi bằng `fetch`.

Dữ liệu lưu trong SQL Server qua Entity Framework Core. Tài khoản dùng ASP.NET Core Identity, chung database với dữ liệu nghiệp vụ.

## Các lớp

| Lớp | Thư mục | Vai trò |
|---|---|---|
| Controller | `Controllers/` | Nhận request, kiểm tra quyền, gọi service, chọn view hoặc redirect. Không truy cập `DbContext` trực tiếp. |
| Service | `Services/` | Logic nghiệp vụ và truy vấn. `WigoUiService` là service chính. |
| Luật thuần (không DB) | `Services/Rules/` | `AnomalyRules` (cảnh báo bất thường) và `LedgerQuery` (chatbot tra cứu). Là static class, nhận dữ liệu đã nạp sẵn. |
| Truy cập dữ liệu | `Data/` | `WigoDbContext` (kế thừa `IdentityDbContext<User>`), `DbInitializer` (migrate và seed lúc khởi động), `Data/Sql/` (script mẫu chạy tay). |
| Entity | `Models/` | Các entity EF, enum trong `Models/Enums/`. `Models/ValueObjects/Money.cs` hiện không có nơi nào dùng. |
| ViewModel | `ViewModels/` | `WigoViewModels.cs` chứa các DTO cho màn hình (`WigoProject`, `WigoExpense`, ...). Các file `Expense*ViewModel`, `Project*ViewModel` thuộc nhóm màn hình cũ. |
| Helper | `Helpers/` | `WigoUi` (định dạng tiền, ngày giờ giờ Việt Nam, nhãn trạng thái), `WigoPlan` (gói Free/Pro/Business), `WigoControllerExtensions` (toast, cookie dự án, cookie token theo dõi), `FileNames.ShortName` (rút gọn tên file "đầu…cuối"; bản JS `wigoShortName` ở `wwwroot/js/wigo-shortname.js`). |
| View | `Views/` | Razor. Layout: `_Layout` (trang công khai), `_DashboardLayout` (khu quản lý), `_AuthLayout` (đăng nhập, đăng ký). |
| ViewComponent | `ViewComponents/` | `Sidebar` (menu và dự án gần đây) và `Notifications` (chuông cảnh báo). Cả hai lọc theo `IProjectAccessService.VisibleProjectIdsAsync`. |

Phần lớn màn hình được port từ một ứng dụng React có tên `tranbaoanh` (nhiều comment trong code nhắc tên này). Vì vậy tồn tại hai thế hệ code song song: nhóm `Wigo*` (đang dùng) và nhóm `Expense*`/`Project*` cũ, xem mục [Service cũ](#service-cũ-còn-trong-di).

## Luồng một request

Thứ tự middleware trong `Program.cs`:

1. Ngoài môi trường Development: `UseExceptionHandler("/Home/Error")`, và `UseHsts()` nếu `Wigo:ForceHttps` bật.
2. `UseHttpsRedirection()` chỉ khi `Wigo:ForceHttps` bật. Mặc định bật ở Development, tắt ở các môi trường khác (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md)).
3. `UseRouting`, `UseAuthentication`, `MustChangePasswordMiddleware`, `UseAuthorization`, `UseRateLimiter` (có bộ giới hạn toàn cục POST/phút của tài khoản demo), `DemoLimitMiddleware` (đổi `DemoLimitExceededException` thành HTTP 429).
4. `MapStaticAssets()` và một route MVC mặc định `{controller=Home}/{action=Index}/{id?}`. Không có `UseStaticFiles`, xem [Giới hạn hiện tại](cau-hinh-trien-khai.md#giới-hạn-hiện-tại).

Trước khi pipeline chạy, `Program.cs` gọi `DbInitializer.SeedAsync` (migrate và seed), nên mỗi lần khởi động ứng dụng đều chạm database. Riêng `dotnet run -- reset-demo` được bắt ngay sau `Build()`, TRƯỚC bước migrate/seed và không khởi động web (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#lệnh-reset-demo)).

Một request quản lý điển hình, ví dụ duyệt giao dịch:

1. Trình duyệt gửi `POST /Expenses/Decide/{id}` kèm cookie đăng nhập.
2. Authentication đọc cookie Identity, `[Authorize(Roles = "FinanceLead,Admin")]` kiểm tra vai trò hệ thống.
3. Action gọi `IProjectAccessService.RoleAsync` để lấy vai trò theo dự án, rồi `WigoRoles.CanApprove`.
4. `IWigoUiService.DecideAsync` đổi trạng thái, ghi `AuditLog`, lưu bằng `WigoDbContext`.
5. Controller đặt toast (qua `TempData`) và redirect; view kế tiếp hiển thị toast bằng `Views/Shared/_Toast.cshtml`.

Quyền được kiểm hai tầng: vai trò hệ thống bằng attribute, vai trò theo dự án bằng code trong action. Chi tiết ở [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md).

## Service trong DI

Đăng ký ở `Program.cs`, tất cả scoped trừ khi ghi khác.

| Service | Vai trò | Ai gọi |
|---|---|---|
| `IWigoUiService` / `WigoUiService` | Service chính của các màn hình mới: tổng hợp dự án và giao dịch thành view model, tạo dự án, nộp và nộp bổ sung chứng từ, quyết định duyệt, hạng mục và nguồn tài trợ, bật/tắt cổng công khai và nhận chứng từ, thông báo, nhật ký thao tác, logo/con dấu, báo cáo nhà tài trợ, lưu file chứng từ. | Hầu hết controller. |
| `IProjectAccessService` / `ProjectAccessService` | Vai trò theo dự án (`owner`, `approver`, `viewer`, `admin`), danh sách dự án một người được mở, thêm/đổi/xóa thành viên. | Mọi controller khu quản lý, hai ViewComponent. |
| `ISponsorService` / `SponsorService` | Tài khoản nhà tài trợ (1w32): trang tổng hợp chỉ đọc, khoản góp (xác nhận cộng `FundingSource.Amount`), quyền lợi + minh chứng, câu hỏi, gắn thành viên ↔ nguồn. Mọi truy vấn phía nhà tài trợ giới hạn theo dự án và nguồn được gắn; chứng từ chỉ lấy bản đã che. | `SponsorController`, `SponsorAdminController`, `ProjectsController`, `ProjectInviteService`, `PortalController`, view `_ProjectTabs` |
| `IUserAdminService` / `UserAdminService` | Trang Người dùng: tạo tài khoản, khóa / mở khóa, mật khẩu tạm, đổi role hệ thống, nhật ký tài khoản (`AuditLog` có `ProjectId = null`). Quy tắc phân quyền Admin/SuperAdmin nằm ở đây. Gọi từ `UsersController`. |
| `IDemoSeeder` / `DemoSeeder`, `DemoReset` | 1w36: nạp bộ demo (đọc `DemoAssets/manifest.json`), lệnh `reset-demo`. Gọi từ `DbInitializer` (khi `Seed:Demo` bật và database chưa có dự án) và `Program.cs`. |
| `IDemoLimitService` / `DemoLimitService`, `DemoLimitState` (singleton), `IDemoAdminService` | 1w36: giới hạn dùng của tài khoản demo (bộ đếm ngày trong `DemoUsageCounters`, thế hệ bộ đếm phút) và bảng quản lý ở `/Users`. Gọi từ `CachedOcrService`, `DocumentCheckService`, `RedactionSuggestService`, `ExpensesController.Create`, `DemoUploadFilter`, `UsersController`. |
| `IReportExportService` / `ReportExportService` | Xuất Excel (EPPlus) và PDF (QuestPDF). Có hai nhóm: báo cáo dự án có watermark theo gói (`GenerateProjectReportPdf`, `GenerateProjectReportExcel`) và bảng kê cũ (`GenerateExcelReportAsync`, `GeneratePdfReportAsync`). | `ProjectsController`, `ReportsController`, `PortalController.ExportPdf`. |
| `IRouterAiService` / `RouterAiService` | Gọi API kiểu OpenAI `chat/completions`: OCR chứng từ và hỏi đáp có ảnh. Xem [Tích hợp AI](#tích-hợp-ai). | `ExpensesController`, `ChatController`. |
| `IOcrModelCatalog` / `OcrModelCatalog` | Đọc provider và danh mục model từ singleton `OcrCatalogSettings` (phân tích một lần, nạp lại khi cấu hình đổi), kiểm tra model, đọc/đổi mặc định trong `AppSettings`, phân giải model OCR. | `RouterAiService`, `OcrLabController` (chỉ Admin). |
| `IExpenseService` / `ExpenseService` | Thế hệ cũ. | Chỉ các action `Edit`, `Delete`, `Review` của `ExpensesController`. |
| `IProjectService` / `ProjectService` | Thế hệ cũ. | Chỉ `ProjectsController.ToggleArchive` (gọi `ToggleArchiveAsync`). |
| `IRedactionService` / `RedactionService` | Hàng chờ che chứng từ (1w31): đồng bộ dòng `EvidenceRedaction`, lưu ảnh đã che (ImageSharp, xóa metadata), danh sách ảnh công khai của một khoản. | `ProjectsController` (hàng chờ, trình che), `PortalController`, `PublicController` (trang theo dõi). |
| `IRedactionSuggestService` / `RedactionSuggestService` | Gợi ý vùng che bằng AI cho một trang ảnh (1w31): gọi `chat/completions` của model OCR mặc định (`IOcrModelCatalog`), prompt yêu cầu `box_2d` thang 0–1000 cho 8 loại thông tin cá nhân, trả tọa độ 0..1 có lề, tối đa 40 vùng, kèm token và chi phí ước tính. Không log ảnh hay nội dung model trả. |
| `IDocumentCheckService` / `DocumentCheckService` | Kiểm tra file tải lên có phải chứng từ không (1w33): gọi Decisions API của OpenRouter (`typesafe/jev-1.16`) hỏi loại ảnh + "có phải bằng chứng thanh toán", ảnh do máy chủ thu nhỏ (PDF: ảnh trang 1 trình duyệt render bằng pdf.js, phần `preview_{i}`), lưu `DocumentChecks` theo SHA-256 file gốc, gọi song song, không log ảnh. Chỉ cảnh báo, không chặn nộp. |
| `IPublicPortalService` / `PublicPortalService` | Cổng công khai thế hệ cũ. | Không có nơi nào gọi. |
| `IMemberOtpService` / `MemberOtpService` | Tạo và kiểm tra mã OTP SMS cho đăng nhập bằng số điện thoại. | Không có nơi nào gọi. |
| `ISmsSender` | Gửi SMS. Triển khai chọn theo `Sms:Provider`: `EsmsSmsSender`, `TwilioSmsSender`, hoặc `LogSmsSender` (mặc định, chỉ ghi log). | Chỉ `MemberOtpService`. |

Ngoài ra `Program.cs` đăng ký `AddHttpClient()`, `AddMemoryCache()` (OTP dùng) và `AddHttpContextAccessor()` (để `WigoUiService` lấy người dùng và IP hiện tại khi ghi nhật ký).

Các thành phần static không đi qua DI: `AnomalyRules`, `LedgerQuery`, `WigoPlan`, `WigoUi`.

**Dọn file tải lên.** `Services/UploadCleanup` gom URL chứng từ của giao dịch/dự án bị xóa và chỉ xóa file không còn dòng nào tham chiếu (`Expenses`, `ExpenseInvoices`, `ExpenseTransfers`, `EvidenceRedactions`); file dùng chung `/uploads/demo/` không bao giờ bị xóa. `wwwroot/uploads/**` bị loại khỏi Content/publish trong `Wigo.csproj`.

**Hóa đơn cấp giao dịch (1w23 đợt 3).** `WigoUiService.MapExpense` dựng `WigoExpense.Invoices`/`Transfers` từ `ExpenseInvoices`/`ExpenseTransfers`; mọi nơi cần dữ liệu hóa đơn (`AnomalyRules`, `LedgerQuery`, `ReportExportService`, cổng công khai, trang duyệt) đọc `WigoExpense.EffectiveInvoices`, nơi DUY NHẤT dùng các cột hóa đơn cũ trên `Expenses` làm dự phòng (giao dịch không có hàng hóa đơn nào). Truy vấn cấp dự án (`GetProjectPageAsync`, `GetExpenseAsync`) phải `Include` hóa đơn và ảnh chuyển khoản (một lần nạp, tách truy vấn); `WigoExpense.Vendor`/`InvoiceNumber` là chuỗi tóm tắt các hóa đơn (nối bằng dấu phẩy), chỉ để hiển thị.

### Service cũ còn trong DI

`ExpenseService` còn các phương thức tạo, liệt kê và xem chi tiết giao dịch, `ProjectService` còn các phương thức liệt kê, tạo, sửa dự án, nhưng không action nào gọi chúng. Màn hình nộp chứng từ hiện tại đi qua `WigoUiService.SubmitAsync`. `PublicPortalService` và `MemberOtpService` được đăng ký nhưng chưa có caller, nên các khóa `Sms:*` hiện không ảnh hưởng đến đăng nhập (xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md)).

## Giao diện

### Razor và Tailwind

View là Razor thuần, không có bước build front end. Điểm đáng chú ý:

- `Views/Shared/_WigoHead.cshtml` là phần `<head>` dùng chung. Nó nạp Tailwind CSS v4 bản chạy trong trình duyệt (`wwwroot/lib/tailwindcss-browser/tailwindcss.browser.js`), nên các class tiện ích được biên dịch ở client khi tải trang, và các design token (màu, bo góc) nằm trong khối `<style type="text/tailwindcss">` của chính file này.
- Icon dùng Lucide (`wwwroot/lib/lucide/lucide.min.js`), mã QR dùng `wwwroot/lib/qrcode-generator/qrcode.js`; cả hai được vẽ ở client từ thuộc tính `data-lucide` và `data-qr`.
- Font Be Vietnam Pro tải từ Google Fonts, nên trang cần truy cập internet để hiển thị đúng font.
- `wwwroot/css/live-bundle.css` và `wwwroot/css/site.css` nằm trong repo nhưng không view nào tham chiếu.
- Layout `_DashboardLayout.cshtml` chứa luôn khung chat "Hỏi WIGO" và đoạn script `wigoChat` gọi `POST /api/Chat`.

### wigo-voice.js

> **Tạm ẩn (16/12/2026, người dùng quyết định):** `_WigoHead.cshtml` không nạp file này, nên không có nút micro trên các ô; khung "Nói một câu" ở form nộp và nút micro của hai ô chat (quản lý, cổng công khai) bị ẩn. Code còn nguyên; bật lại: bỏ comment dòng nạp script trong `_WigoHead.cshtml`, bỏ lớp `hidden` của khung "Nói một câu" trong `Views/Expenses/Create.cshtml` (chú thích "Giọng nói tạm ẩn"), bỏ thuộc tính `hidden` của nút `chatMic` (`_DashboardLayout.cshtml`) và `portalChatMic` (`Views/Portal/Project.cshtml`).

`wwwroot/js/wigo-voice.js` thêm nút micro vào mọi input có thuộc tính `data-voice` (`text`, `money`, `date`, `time`). Nó dùng Web Speech API của trình duyệt (tiếng Việt), nên âm thanh do dịch vụ nhận dạng của trình duyệt xử lý và server chỉ nhận chuỗi văn bản. File còn có bộ phân tích câu nói thành số tiền, ngày, giờ ("4 triệu 680 nghìn", "ngày 28 tháng 8") và gợi ý hạng mục dựa trên danh sách hạng mục của dự án. Nơi dùng chính là form nộp chứng từ `Views/Expenses/Create.cshtml` (logic ở `wigo-submit.js`) và ô hỏi của chat.

### wigo-ledger.js

`wwwroot/js/wigo-ledger.js` hiển thị câu trả lời của `LedgerQuery` (dạng `{ text, groups[], suggestions[] }`): danh sách nhóm giao dịch, nút xem chi tiết và một trình xem bằng chứng (dialog) cho ảnh/PDF. Cổng công khai gọi nó với endpoint `/p/{token}/ask`; khung chat quản lý dùng chung phần hiển thị này với `/api/Chat`.

### wigo-submit.js

`wwwroot/js/wigo-submit.js` là toàn bộ logic phía trình duyệt của form nộp giao dịch `Views/Expenses/Create.cshtml` (trước đây là script nhúng trong view); chỉ trang Create nạp nó. Giá trị từ server truyền qua `window.WIGO_SUBMIT` (mã dự án, mã nháp, hoạt động, hạng mục, điền sẵn, URL các action). File dựng thẻ hóa đơn (mỗi file một thẻ, OCR riêng, bỏ kết quả OCR cũ bằng token khi thẻ bị xóa / đổi ảnh / đọc lại), danh sách ảnh chuyển khoản, tổng giao dịch, dòng so khớp chuyển khoản, cảnh báo trùng số hóa đơn, xem ảnh lớn, hoàn tác xóa, thu nhỏ ảnh theo tổng điểm ảnh, tự lưu / mở nháp và dựng `InvoicesJson` khi gửi. `wigoMember` (nút trong view gọi) vẫn là đối tượng toàn cục. Không có bước build; kiểm tra cú pháp bằng `node --check wwwroot/js/wigo-submit.js`.

### wigo-filedrop.js

`wwwroot/js/wigo-filedrop.js` (nạp trong `_WigoHead.cshtml`) thay ô chọn file mặc định của trình duyệt bằng khung kéo thả cho mọi `input[type=file][data-wigo-file]` (tùy chọn `data-hint`, `data-label`): hiện tên, dung lượng, ảnh thu nhỏ hoặc nhãn PDF, nút Đổi/Bỏ chọn. Input thật vẫn nằm trong form (`sr-only`). Dùng ở `OcrLab/Index`, `OcrLab/Samples`, `Projects/SponsorReport`.

### wigo-tour.js và tour hướng dẫn (1w39)

Trang `/Guide` ("Hướng dẫn") liệt kê tour theo vai trò (Chủ dự án, Người duyệt, Người xem, Thành viên nộp, Nhà tài trợ, Người ngoài, Admin); bấm "Xem hướng dẫn" thì tour chạy ngay trên màn hình thật: nền tối, phần tử được khoanh, con trỏ chuột giả lướt tới phần tử, chú thích tiếng Việt, nút Tiếp / Quay lại / Bỏ qua, tour đi qua nhiều trang. Tour **chỉ chuyển trang và khoanh vùng**, không bao giờ bấm nút hay gửi form (`disableActiveInteraction`).

- **Thư viện:** driver.js 1.14.0 từ jsDelivr, ghim đúng phiên bản kèm `integrity` SRI (sha384) và `crossorigin` trong `Views/Shared/_Tour.cshtml`. Đổi phiên bản thì tính lại hash (`curl -sL <url> | openssl dgst -sha384 -binary | openssl base64 -A`). Không có bước build.
- **`wwwroot/js/wigo-tour.js`** (engine): `WigoTour.init(cfg)`, `start(tourId, { projectId, guestToken, ctx })`, `eligibility(tour, ctx, projectId)`, `stop()`. Con trỏ giả là một SVG tuyệt đối (`#wigoTourCursor`, `wwwroot/css/wigo-tour.css`) lướt ~600 ms từ vị trí trước tới giữa phần tử rồi mới hiện popover; `prefers-reduced-motion` thì nhảy thẳng. Trạng thái nhiều trang nằm trong `sessionStorage` (`wigo.tour.state` = id tour, chỉ số bước, vai trò hệ thống, biến mẫu URL). Khi trang hiện tại khác `page` của bước, engine chuyển trang (`location.href`) rồi tiếp tục sau khi tải; nếu đã chuyển một lần mà vẫn không ở đúng trang (bị chuyển về `/Projects`, trang đăng nhập hay từ chối quyền) thì dừng tour kèm thông báo. Phần tử không có hoặc đang ẩn thì popover hiện giữa màn hình kèm "(Mục này chưa có dữ liệu trong dự án)".
- **`wwwroot/js/wigo-tours.js`** (kịch bản): chỉ là dữ liệu `WigoTours.groups` / `WigoTours.tours`. Mỗi tour `{ id, group, title, desc, requires, welcome?, guest?, prefer?, steps[] }`; mỗi bước `{ page, el, elMobile?, missingNote?, title, text, side?, align?, fallbackPage?, onlySys? }`. `elMobile` là bộ chọn dự phòng khi `el` không nhìn thấy (mục menu nằm trong ngăn kéo đóng trên điện thoại: khoanh nút menu `data-tour="menu-button"`; không có thì popover giữa màn hình). `missingNote` thay câu mặc định "(Mục này chưa có dữ liệu trong dự án)" khi phần tử đích chưa có (ví dụ chỉ hiện sau khi tải ảnh). `page` là URL thật có mẫu `{projectId}`, `{expenseId}`, `{refundExpenseId}`, `{guestToken}` (bỏ trống = ở lại trang của bước trước); mẫu thiếu giá trị (ví dụ dự án chưa có giao dịch) thì dùng `fallbackPage`, không có thì bỏ bước. `requires` = `{ sys: [vai trò hệ thống], proj: [vai trò dự án], text }`; tour không đủ điều kiện vẫn hiện trên `/Guide` nhưng mờ, kèm `text`.
- **Quy ước `data-tour`:** bước nhắm phần tử bằng `el: "[data-tour='tên']"`. Thêm thuộc tính `data-tour="tên"` vào view (chỉ thêm thuộc tính, không đổi cấu trúc hay kiểu); không bám theo class Tailwind vì class đổi liên tục. Tên theo mẫu `<trang>-<phần>` (`budget-categories`, `refund-list`, `tab-share`). Menu bên trái được vẽ hai lần (desktop và hộp thoại điện thoại) nên engine lấy phần tử NHÌN THẤY đầu tiên khớp bộ chọn; bộ chọn có thể liệt kê nhiều lựa chọn cách nhau dấu phẩy.
- **Thêm một tour:** (1) thêm `data-tour` vào các phần tử cần khoanh; (2) thêm đối tượng vào `WigoTours.tours` (URL phải đúng đường dẫn thật như ở [route.md](route.md); chạy `node --check wwwroot/js/wigo-tours.js`); (3) nếu cần id mẫu mới thì thêm vào `GuideProjectVm` / `GuideService.BuildAsync`. Trang `/Guide` tự vẽ thẻ từ dữ liệu, không phải sửa view.
- **Phía server:** `GuideController` (`/Guide`, `[Authorize]`) + `GuideService` (`Services/GuideService.cs`): chỉ cung cấp ngữ cảnh người dùng (vai trò hệ thống, vai trò ở từng dự án qua `IProjectAccessService.RolesByProjectAsync`, giao dịch mẫu, link nộp ngoài còn hiệu lực) và cờ `User.TourSeenAt`. Controller không chạm `DbContext`.
- **Tour chào mừng:** `welcome-manager` / `welcome-member` / `welcome-sponsor` (chọn theo vai trò hệ thống, `GuideService.WelcomeKind`), kết thúc ở `/Guide` khoanh danh sách tour. `_Tour.cshtml` tự mở nó khi `TourSeenAt == null` ở các trang làm việc (controller Projects, Expenses, Sponsor, SponsorAdmin, Reports, Users, OcrLab, Guide; không ở trang chủ, cổng công khai, đăng nhập); xong hoặc bỏ qua thì gọi `POST /Guide/Seen` (đặt `TourSeenAt`). Mỗi phiên trình duyệt chỉ tự mở một lần (`wigo.tour.auto`) để lỗi mạng không làm tour lặp. `reset-demo` đặt `TourSeenAt = NULL` cho tài khoản demo.
- **Người ngoài:** `/g/{token}` không có tài khoản nên không có `/Guide`; `_MemberHeader` hiện nút "Hướng dẫn" chạy tour `guest-submit` (mã link lấy từ URL, không gọi server, không có bước "đã xem").
- **Nạp ở đâu:** `_Tour.cshtml` được `_Layout` và `_DashboardLayout` gọi ở cuối `<body>`; chỉ nạp driver.js và hai file JS cho tài khoản đã đăng nhập (và form người ngoài), trang công khai không tải gì thêm.

## Tích hợp AI

Mọi lệnh gọi AI đi qua `RouterAiService`, theo giao thức `POST {BaseUrl}/chat/completions` với header `Authorization: Bearer`. OCR dùng provider đã phân giải qua catalog; chat giữ nguyên `RouterAi:BaseUrl` và cấu hình cũ. Có đúng hai tác vụ.

| Tác vụ | Điểm vào | Model | Ghi chú |
|---|---|---|---|
| OCR chứng từ | `POST /Expenses/ExtractOcr`, `POST /Expenses/ExtractOcrBatch` (qua `CachedOcrService`) | Mặc định DB → `RouterAi:VisionModel` | Gửi ảnh hoặc PDF dưới dạng data URL (xem "Ảnh lớn, nhiều file, PDF" bên dưới), yêu cầu model trả JSON (đơn vị bán, ngày, tổng tiền, số hóa đơn, giờ, danh sách mặt hàng, độ tin cậy từng trường, mã số thuế `taxCode` và ký hiệu hóa đơn `invoiceSymbol` của người bán). Batch tối đa 20 file, song song 5. Có bộ nhớ đệm, xem bên dưới. |
| Hỏi đáp có kèm ảnh | `POST /api/Chat` khi body có `imageBase64` | `RouterAi:VisionModel` | Gửi tổng thu/chi đã ghi nhận, số giao dịch chờ duyệt và 10 giao dịch gần nhất của dự án làm ngữ cảnh. |

Điểm cần lưu ý:

- Câu hỏi chỉ có chữ (không ảnh) trong `/api/Chat` và `/p/{token}/ask` không dùng AI. Chúng được trả lời bởi `LedgerQuery` hoàn toàn bằng luật và so khớp chuỗi, xem [luong-nghiep-vu.md](luong-nghiep-vu.md#chatbot-tra-cứu-sổ). Vì vậy khóa `RouterAi:ChatModel` chỉ được đọc trong nhánh không ảnh của `AskWigoAsync`, mà `ChatController` hiện không gọi nhánh đó.
- OCR có chế độ dự phòng. Khi thiếu khóa API, khi file không phải `image/*`, khi API trả lỗi hoặc khi có exception, `ExtractReceiptAsync` trả `IsFallback = true` cùng thông báo nhập thủ công và người dùng điền tay. PDF luôn rơi vào nhánh nhập thủ công.
- **Bộ nhớ đệm OCR** (`CachedOcrService`, bảng `OcrCacheEntries`): khóa là (SHA-256 của ảnh, model mặc định hiện hành). Có bản ghi thì trả kết quả đã lưu mà không gọi AI; chưa có thì gọi `IRouterAiService` rồi chỉ lưu kết quả đọc thành công (không phải `IsFallback`, không có `ErrorKind`). Hai request ghi cùng khóa: request sau gặp lỗi chỉ mục duy nhất và bỏ qua. Đổi model mặc định thì đệm cũ không còn được dùng. `LookupByHashAsync` tra đệm theo SHA-256 (bản mới nhất, bất kể model, không gọi AI) cho việc đối chiếu AI lúc nộp ([luong-nghiep-vu.md](luong-nghiep-vu.md#đối-chiếu-với-ai)); `WigoUiService` và `ExpensesController` dùng lớp này; Phòng thử OCR gọi thẳng `IRouterAiService`, không đọc hay ghi đệm.
- Kết quả OCR chỉ gợi ý điền sẵn form. Trường có độ tin cậy dưới 85 hoặc thiếu tổng tiền được đánh dấu `NeedsReview`.
- Chat giữ nguyên `ReadSettings`; OCR gọi `IOcrModelCatalog.ResolveAsync(modelKey)`: khóa tường minh không tồn tại trả null; không chỉ định thì đọc `Ocr:DefaultModel`, khóa DB thiếu/cũ quay về cấu hình legacy (khóa cũ ghi cảnh báo). Cả hai dùng HttpClient tên `RouterAi`, thời gian chờ `RouterAi:TimeoutSeconds` (mặc định 60 giây). Chi tiết ở [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#khóa-cấu-hình).
- API OCR đơn/batch nhận `modelKey` tùy chọn để tái sử dụng cho phòng thử sau này. `JsonMode` trên model ghi đè provider; `ReasoningEffort` chỉ gửi khi có. Kết quả bổ sung `ModelKey`, `ModelId`, `ElapsedMs` (từ trước HTTP đến khi phân tích xong), `InputTokens`, `OutputTokens`, `EstimatedCostUsd`. Chi phí ước tính = `(token vào × giá vào + token ra × giá ra) / 1.000.000`, chỉ có khi đủ hai số token và ít nhất một giá lớn hơn 0; không phải hóa đơn nhà cung cấp. Lỗi vẫn giữ metadata đã biết.
- `/OcrLab` chỉ dành cho Admin, hiển thị danh mục và POST chống CSRF để đổi/xóa mặc định DB. View model chỉ có trạng thái khóa API, không chứa khóa hoặc BaseUrl. Batch tuần tự hóa truy vấn catalog trên scoped DbContext, các yêu cầu HTTP vẫn chạy song song.
- Lỗi OCR (thiếu khóa, HTTP lỗi, hết thời gian chờ, JSON không hợp lệ, exception khác) được ghi log qua `ILogger`, không ghi khóa API hay nội dung ảnh. Người dùng vẫn nhận kết quả dự phòng.
- `ExtractOcr` và `ExtractOcrBatch` yêu cầu đăng nhập (trả 401 JSON nếu chưa) và bị giới hạn tần suất theo tài khoản (`RouterAi:OcrPerMinute`, mặc định 10 lần mỗi phút, vượt thì trả 429).
- **Ảnh lớn, nhiều file, PDF (1w10, 1w11):**
  - Trình duyệt (`wwwroot/js/wigo-submit.js`, hàm `shrinkImage`) thu nhỏ ảnh JPEG/PNG/WebP ngay lúc chọn file, trước khi băm, đọc OCR, lưu nháp và nộp: tổng điểm ảnh > 3.000.000 (w×h, co theo sqrt(3.000.000 / (w×h))) hoặc file > 1,5 MB thì vẽ lại bằng canvas (giữ hướng EXIF, nền trắng) và xuất JPEG chất lượng 0,85; đổi đuôi thành `.jpg`. File sau nén THAY file gốc trong danh sách form, nên OCR, nháp và nộp dùng cùng một dãy byte, khóa bộ đệm OCR (SHA-256) và bước đối chiếu lúc nộp (1w8) vẫn khớp. Ảnh nhỏ giữ nguyên byte; PDF, GIF, SVG không bị đụng. Nếu không nén được hoặc nén không nhỏ hơn thì giữ file gốc.
  - Tối đa 20 file mỗi lần (`RouterAiService.MaxFilesPerBatch`): form giữ 20 file đầu và hiện "Chỉ nhận tối đa 20 file; đã bỏ N file cuối."; máy chủ cũng chỉ lấy 20 file đầu và trả `dropped` để trang báo lại.
  - Giới hạn request: `ExtractOcr`/`ExtractOcrBatch` có `[RequestSizeLimit]` và `[RequestFormLimits]` 40 MB tổng (`ExpensesController.MaxOcrRequestBytes`), mỗi file tối đa 10 MB (`MaxOcrFileBytes`; file lớn hơn trả kết quả "nhập thủ công" kèm lý do, các file khác vẫn đọc). `OcrRequestTooLargeAttribute` (chạy trước bộ lọc chống giả mạo) trả JSON 413 `{success:false,message}` khi `Content-Length` vượt 40 MB để trang hiện thông báo thay vì trang lỗi thô; request không có Content-Length vẫn bị Kestrel chặn bằng 413 thô. `SaveDraft` và nộp giao dịch giữ 60 MB (lớn hơn, vì có thể kèm file đã gom từ nhiều lần quét); phòng thử OCR giữ 11 MB, chỉ nhận ảnh.
  - PDF: file `application/pdf` ≤ 10 MB (`RouterAiService.MaxPdfBytes`) và bắt đầu bằng `%PDF-` được gửi thẳng cho model; ngược lại (hoặc model có `PdfInput=none`, hoặc API trả lỗi) rơi về nhập tay như mọi lỗi OCR khác. Hình dạng phần nội dung gửi theo `PdfInput`: `file` = `{"type":"file","file":{"filename","file_data":"data:application/pdf;base64,..."}}` (OpenRouter Chat Completions); `image_url` = data URL PDF đặt trong phần `image_url` (dành cho điểm cuối OpenAI-compatible của Gemini, CHƯA kiểm chứng với API thật); `none` = không đọc PDF. Bộ nhớ đệm OCR băm PDF như ảnh. Phòng thử OCR (mẫu và thử nhanh) cũng nhận PDF với cùng giới hạn 10 MB và kiểm tra `%PDF-`, đi qua cùng đường mã này nên tôn trọng `PdfInput` của từng model (`none` ghi kết quả nhập tay kèm lý do).
  - Quyền riêng tư (1w13): với nhà cung cấp OpenRouter, body có `provider.data_collection` (mặc định `deny`) và tùy chọn `zdr`; Google và nhà cung cấp khác không nhận trường `provider`. Cấu hình ở `AiProviderSettings.ProviderPreferences()`; hỏi đáp có ảnh dùng provider cấu hình cũ. Lỗi 404 khi `deny` được báo bằng thông điệp riêng (vẫn là `ErrorKind=api`). Trang `/Home/Privacy` có mục "Đọc chứng từ bằng AI" và form nộp giao dịch có dòng chú thích cạnh nút đọc.

## Sơ đồ thành phần

```mermaid
flowchart LR
    Browser["Trình duyệt<br/>Razor, Tailwind browser build,<br/>wigo-voice.js, wigo-ledger.js"]

    subgraph App["Ứng dụng ASP.NET Core MVC"]
        Ctrl["Controllers"]
        Ui["WigoUiService"]
        Access["ProjectAccessService"]
        Report["ReportExportService"]
        Ai["RouterAiService"]
        Rules["AnomalyRules<br/>LedgerQuery"]
        Init["DbInitializer<br/>migrate và seed"]
        Ctx["WigoDbContext<br/>EF Core và Identity"]
    end

    Db[("SQL Server")]
    Files["wwwroot/uploads<br/>file chứng từ"]
    Router["API kiểu OpenAI<br/>chat/completions"]

    Browser -->|HTTP| Ctrl
    Ctrl --> Ui
    Ctrl --> Access
    Ctrl --> Report
    Ctrl --> Ai
    Ui --> Rules
    Ui --> Ctx
    Access --> Ctx
    Report --> Ctx
    Ai --> Ctx
    Init --> Ctx
    Ctx --> Db
    Ui -->|ghi file| Files
    Ai -->|OCR và hỏi đáp có ảnh| Router
```

## File upload

`WigoUiService.SaveFilesAsync` ghi chứng từ vào `wwwroot/uploads/receipts/` với tên `{sha256}_{tên file gốc}`; file đã có cùng tên (tức cùng mã băm và tên gốc) thì dùng lại chứ không ghi đè và không từ chối; trùng nội dung chỉ làm `AnomalyRules` bật cờ "Chứng từ trùng file". Hiện không có đường mã nào xóa file chứng từ khỏi đĩa (xóa dự án, xóa giao dịch đều giữ file), nên việc dùng chung file giữa nhiều giao dịch an toàn. Ảnh của nháp giao dịch nằm riêng ở `App_Data/drafts/{draftId}` (ngoài `wwwroot`, phục vụ qua `Expenses/DraftFile`), do `IExpenseDraftService` quản lý, xem [luong-nghiep-vu.md](luong-nghiep-vu.md#nháp-giao-dịch-trên-server). Logo và con dấu báo cáo nhà tài trợ ghi vào `wwwroot/uploads/brand/` (chỉ nhận `.png`, `.jpg`, `.jpeg`, `.webp`, `.svg`, tối đa 5 MB). Đường dẫn lưu trong cột `Expense.EvidenceUrls` (nhiều file, ngăn cách bằng `|`) và `OrganizationProfile.LogoUrl`/`StampUrl`.

Cổng công khai không trỏ thẳng vào `/uploads/` và không bao giờ trả file gốc (1w31). Action `PortalController.EvidenceImage` (`/p/{token}/e/{id}/img/{rid}/{page}`) kiểm mã dự án, cổng đang bật, khoản đã ghi nhận và công khai, dòng `EvidenceRedaction` ở trạng thái đã che / không cần che, rồi trả ảnh đã xuất lại ở `/uploads/redacted/`. Ảnh đó do trình che (`wwwroot/js/wigo-redact.js`, PDF qua pdf.js vendored ở `wwwroot/lib/pdfjs`) vẽ ô đen vào pixel, server (`RedactionService`) giải mã lại bằng ImageSharp và xóa metadata.
- `IOcrLabService` / `OcrLabService`: bộ thử OCR chỉ Admin, ảnh hoặc PDF riêng tư trong `App_Data/ocr-lab`, ước tính/trần chi phí, chạy từng bước và tổng hợp bảng xếp hạng. Khóa theo lần chạy (`Gates`) được thả ở mọi lối thoát của `RunStepAsync` khi lần chạy không còn chạy và không có bước đang giữ chỗ. `OcrModelCatalog` lấy một snapshot cấu hình cho mỗi lần phân giải; nhà cung cấp biến mất sau nạp lại coi như model không khả dụng. `Services/Rules/OcrScoring` chấm số tiền, ngày, nơi mua, số hóa đơn, tạm tính, từng dòng điều chỉnh (loại + số tiền có dấu) và từng món (số lượng + thành tiền) bằng luật thuần, không truy cập DB. `ImportStandardSetAsync` nhập bộ mẫu chuẩn 51 mẫu từ `OcrSamples/standard` (sinh bằng `tools/ocr-samples/make_samples.py` + `extra_samples.py` / `sample_render.py` / `render_lib.py`, được đưa vào output publish qua `Wigo.csproj`): thêm mẫu mới, cập nhật đáp án (kể cả giảm giá và vùng nhạy cảm) của mẫu đã có và giữ ảnh. `AddSampleAsync` / `UpdateSampleAsync` dùng chung `ValidateInput` / `ApplyInput` (kiểm tra số nguyên, điều chỉnh, vùng nhạy cảm 0..1); form thêm và sửa dùng chung partial `Views/OcrLab/_SampleFields` và `_SampleFormScript`.

## Đọc mã QR tài khoản (1w1 đợt E)

`Services/QrImageReader` dùng `ZXing.Net.Bindings.ImageSharp.V3` (kéo theo `ZXing.Net` 0.16 và `SixLabors.ImageSharp` 3.x, thuần C#, không dùng System.Drawing nên chạy trên Windows và Linux). ImageSharp giải mã ảnh nên cũng xác nhận ảnh thật (PNG/JPEG/WebP/BMP/GIF, tối đa 8 MB, 40 megapixel). `Helpers/VietQr.Parse` đọc payload EMVCo: tag 38 → 01 → 00 = BIN, 01 = số tài khoản; tag 59 = tên (nếu có); chỉ nhận dịch vụ `QRIBFTTA` (tài khoản, không nhận số thẻ). CRC-16/CCITT-FALSE (tag 63) được kiểm nhưng sai CRC chỉ **cảnh báo**, không từ chối. Nếu form có cả ảnh QR đọc được lẫn ngân hàng/số tài khoản khác với mã, server từ chối.

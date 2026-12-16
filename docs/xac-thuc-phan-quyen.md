# Xác thực và phân quyền

WIGO có hai cách đăng nhập: tài khoản quản lý (email và mật khẩu) và thành viên nộp chứng từ (số điện thoại). Quyền được chia hai tầng: role hệ thống của ASP.NET Core Identity, và vai trò theo từng dự án lưu trong bảng `ProjectMembers`. Ngoài ra người nộp có thể xem giao dịch của mình bằng mã theo dõi mà không cần tài khoản.

Danh sách URL và quyền của từng action xem ở [route.md](route.md).

## Cấu hình Identity

Trong `Program.cs`:

- `AddIdentity<User, IdentityRole>` với lưu trữ EF Core (`WigoDbContext`) và token provider mặc định. `User` kế thừa `IdentityUser`, thêm `FullName` (xem [co-so-du-lieu.md](co-so-du-lieu.md#aspnetusers-user)).
- Không yêu cầu xác nhận tài khoản hay email (`RequireConfirmedAccount = false`, `RequireConfirmedEmail = false`).
- Mật khẩu: tối thiểu 6 ký tự, không bắt buộc chữ số, chữ hoa, chữ thường hay ký tự đặc biệt.
- Cookie đăng nhập: `LoginPath = /Account/Login`, `LogoutPath = /Account/Logout`, `AccessDeniedPath = /Account/Login`.
- Khi cần đăng nhập, request tới `/Expenses/MyExpenses`, `/Expenses/Resubmit` và `/Expenses/Create` được chuyển sang `/Account/MemberLogin`; mọi đường dẫn khác chuyển sang `/Account/Login`.
- `PasswordSignInAsync` được gọi với `lockoutOnFailure: false`, nên ứng dụng không khóa tài khoản khi nhập sai mật khẩu.

Role Identity được tạo lúc khởi động (`DbInitializer`): `FinanceLead`, `Member`, `Admin`, `Sponsor`. Role `Sponsor` chưa được code nào kiểm tra. Lúc khởi động cũng có một tài khoản `FinanceLead` mặc định; email và mật khẩu của nó ở `Data/DbInitializer.cs`. Hãy đổi mật khẩu này ngay trên mọi môi trường có người dùng thật.

Chưa có đăng nhập Google: `Program.cs` không đăng ký provider ngoài nào, các nút "Tiếp tục với Google" trong `Views/Account/Login.cshtml` và `Register.cshtml` chỉ hiện thông báo. Khóa `Authentication:Google:*` nếu có trong cấu hình thì không có tác dụng.

## Đăng nhập quản lý

1. `/Account/Login` nhận email và mật khẩu (`LoginViewModel`), tùy chọn "ghi nhớ đăng nhập".
2. Thành công thì chuyển về `returnUrl` nếu là đường dẫn cục bộ (`Url.IsLocalUrl`), nếu không thì về `/Projects`.
3. `/Account/Register` tạo tài khoản với email làm tên đăng nhập, `EmailConfirmed = true`, gán role `FinanceLead` (giá trị mặc định của form đăng ký), đăng nhập ngay và chuyển về `/Projects`.
4. `/Account/Logout` đăng xuất và về trang chủ.

Quyền vào khu quản lý (`/Projects`, `/Expenses` hàng chờ, `/Reports`, `/api/Chat`, thông báo) cần role `FinanceLead` hoặc `Admin`. Giao diện không có màn hình quản lý role `Admin`.

Phòng thử OCR (`GET /OcrLab`, `POST /OcrLab/SetDefault`) chỉ cho role `Admin`, không cho `FinanceLead`. Link sidebar chỉ hiện với Admin; POST đổi model mặc định kiểm tra anti-forgery và ghi log người đổi cùng khóa model.

## Đăng nhập bằng số điện thoại (thành viên)

Dành cho người nộp chứng từ, tại `/Account/MemberLogin`:

1. Người dùng nhập số điện thoại. Số được chuẩn hóa về dạng `0xxxxxxxxx` (chấp nhận khoảng trắng, dấu gạch, đầu `+84` hoặc `84`, hoặc thiếu số 0 đầu). Chỉ nhận số di động Việt Nam có đầu `03`, `05`, `07`, `08`, `09` cộng 8 chữ số, nếu không báo lỗi.
2. Số đã có tài khoản (khớp `PhoneNumber` hoặc `UserName`, kể cả số lưu dạng khác như `0768 738 714` hay `+84...`): đăng nhập luôn. Nếu tài khoản chưa có họ tên và form có điền thì cập nhật họ tên.
3. Số mới: form hỏi thêm họ tên (tối thiểu 2 ký tự), rồi tạo tài khoản `UserName = PhoneNumber = số điện thoại`, không có mật khẩu và không có email (cột `Email` để giá trị rỗng mặc định).
4. Mọi lần đăng nhập bằng số điện thoại đều thêm role `Member` cho tài khoản (kể cả tài khoản quản lý nếu có số khớp), đăng xuất phiên hiện tại của trình duyệt rồi đăng nhập lại với cookie bền (`isPersistent: true`).
5. Sau đó chuyển về `returnUrl` cục bộ, mặc định `/Expenses/Create`.

Phiên bản hiện tại không có bước xác minh OTP: comment trong `AccountController` ghi "No SMS / OTP for now". `Services/MemberOtpService.cs` (mã 6 số, hiệu lực 5 phút, tối đa 5 lần nhập sai, gửi lại sau 60 giây, tối đa 5 SMS mỗi số và 15 SMS mỗi IP mỗi giờ, trạng thái lưu trong `IMemoryCache` nên chỉ đúng với một instance) và các `ISmsSender` đã được đăng ký trong DI nhưng chưa có nơi nào gọi. Do đó các khóa `Sms:*` hiện không ảnh hưởng đến đăng nhập (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#khóa-cấu-hình)).

Thành viên chỉ dùng được các màn hình nộp và theo dõi: `Create`, `MyExpenses`, `Resubmit`. Các action này là `[AllowAnonymous]` ở cấp attribute nhưng tự gọi `RequireMember()` (đã đăng nhập và có role `Member`), vì controller `ExpensesController` đặt `[Authorize]` ở cấp class và các action quản lý bên trong yêu cầu role `FinanceLead`/`Admin`.

## Role hệ thống và vai trò theo dự án

| Tầng | Giá trị | Lưu ở | Quyết định điều gì |
|---|---|---|---|
| Role hệ thống | `FinanceLead`, `Admin`, `Member`, `Sponsor` | Identity (`AspNetUserRoles`) | Có vào được khu quản lý hay khu thành viên không (attribute `[Authorize(Roles = ...)]` và `RequireMember`). |
| Vai trò theo dự án | `owner` (Trưởng dự án), `approver` (Người duyệt), `viewer` (Người xem) | `ProjectMembers` (khớp theo email) | Người đó làm được gì trong từng dự án cụ thể. |

Role hệ thống là điều kiện cần; vai trò theo dự án thu hẹp thêm trong khu quản lý. Hai tầng độc lập: một tài khoản `FinanceLead` vẫn có thể chỉ là Người xem của một dự án.

### Cách xác định vai trò theo dự án

`ProjectAccessService.RoleAsync(user, projectId)` trả về theo thứ tự:

1. Chưa đăng nhập: không có quyền (`null`).
2. Role `Admin`: vai trò `admin` (toàn quyền với mọi dự án).
3. Dự án không tồn tại: `null`.
4. Dự án chưa có dòng `ProjectMember` nào ("dự án mở"): mọi `FinanceLead` là `owner`, người khác `null`.
5. Dự án có thành viên: dòng có email trùng email của người dùng (không phân biệt hoa thường) quyết định vai trò. Nếu không có dòng nào khớp mà người dùng là người tạo dự án (`Project.CreatedByUserId`) thì là `owner`, còn lại `null`.

Email lấy từ claim email, nếu không có thì từ bảng `AspNetUsers`. Cấp quyền cho một email không gửi lời mời; người đó phải đăng nhập bằng tài khoản có đúng email này.

`VisibleProjectIdsAsync` dùng cùng quy tắc để lọc danh sách dự án (trang `/Projects`, sidebar, thông báo). `Admin` thấy tất cả.

Quy tắc khi sửa danh sách thành viên (`AddMember`, `ChangeMemberRole`, `RemoveMember`):

- Email phải hợp lệ, vai trò thuộc `owner`/`approver`/`viewer`, mỗi email chỉ một dòng trong một dự án.
- Lần cấp quyền đầu tiên trên một dự án mở sẽ khóa dự án: người cấp được thêm làm `owner` (nếu có email và khác email được cấp) để không mất quyền.
- Không thể hạ vai trò hoặc xóa Trưởng dự án cuối cùng.
- Người tạo dự án qua giao diện được thêm làm `owner` ngay khi tạo.

### Ma trận quyền

| Thao tác | Trưởng dự án | Người duyệt | Người xem | Admin |
|---|---|---|---|---|
| Xem tổng quan, ngân sách, báo cáo, chia sẻ, hàng chờ, chi tiết giao dịch | Có | Có | Có | Có |
| Hỏi WIGO (`/api/Chat`) về dự án | Có | Có | Có | Có |
| Xuất PDF/Excel báo cáo dự án, xem báo cáo nhà tài trợ | Có | Có | Có | Có |
| Duyệt, yêu cầu bổ sung, từ chối giao dịch (`Decide`) | Có | Có | Không | Có |
| Sửa dự án (tên, thời gian, ngưỡng duyệt) | Có | Không | Không | Có |
| Thêm hạng mục ngân sách, nguồn tài trợ | Có | Không | Không | Có |
| Bật/tắt cổng công khai, bật/tắt nhận chứng từ | Có | Không | Không | Có |
| Lưu logo, con dấu, người ký (`SaveBranding`) | Có | Không | Không | Có |
| Cấp, đổi, thu hồi quyền thành viên | Có | Không | Không | Có |
| Đóng sổ, mở lại, xóa dự án | Có (và phải có role hệ thống `FinanceLead` hoặc `Admin`) | Không | Không | Có |

Hai điểm bổ sung:

- Tạo dự án mới (`/Projects/Create`) không kiểm tra vai trò theo dự án vì dự án chưa tồn tại; người tạo trở thành Trưởng dự án.
- Khu công khai (`/Portal/...`, `/track/...`, `/org/...`) và các màn hình thành viên không dùng vai trò theo dự án.

## Mã theo dõi và cookie

### Mã theo dõi (`TrackingToken`)

Mỗi lần nộp giao dịch (`SubmitAsync`) tạo một mã dạng `tk_` cộng 8 ký tự hex ngẫu nhiên và lưu trong `TrackingTokens` cùng `ExpenseId`, `UserId` (nếu có tài khoản) và `ExpiresAt` bằng thời điểm nộp cộng một năm.

Mã đóng vai trò đường dẫn riêng của giao dịch:

- `/track/{token}` và `/Public/Portal?token=` hiển thị trang theo dõi của đúng giao dịch đó, không cần đăng nhập.
- `/Expenses/Submitted?token=` là màn hình sau khi nộp.
- Khi mở trang theo dõi hoặc sau khi nộp, mã được thêm vào cookie `wigo_tracks`. Trang "Giao dịch của tôi" và quyền nộp bổ sung dùng các mã trong cookie này, cùng với `CreatedByUserId`, để xác định giao dịch nào là của trình duyệt này.
- Cột `ExpiresAt` hiện không được kiểm tra khi tra cứu, xem [Giới hạn hiện tại](cau-hinh-trien-khai.md#giới-hạn-hiện-tại).

### Cookie do ứng dụng đặt

| Cookie | Đặt ở | Nội dung | Thuộc tính |
|---|---|---|---|
| Cookie đăng nhập Identity | `SignInManager` | Phiên đăng nhập | Tên và thời hạn là mặc định của Identity; "ghi nhớ" (quản lý) hoặc `isPersistent` (thành viên) quyết định cookie bền hay cookie phiên. |
| `wigo_project` | `RememberProject` | Id dự án đang làm việc, dùng cho sidebar và các link "Hàng chờ", "Báo cáo", mặc định của `/api/Chat` | `HttpOnly`, `SameSite=Lax`, `IsEssential`, hết hạn sau 30 ngày. Bị xóa khi người dùng không còn quyền với dự án đó. |
| `wigo_tracks` | `RememberTracking` | Tối đa 50 mã theo dõi, nối bằng dấu chấm, mới nhất đứng đầu | `HttpOnly`, `SameSite=Lax`, `IsEssential`, hết hạn sau 365 ngày. Khi đọc chỉ nhận giá trị bắt đầu bằng `tk_` và dài tối đa 40 ký tự. |

Ngoài ra framework tự đặt các cookie chống giả mạo form (antiforgery) và `TempData` (toast thông báo ở trang kế tiếp); ứng dụng không cấu hình riêng cho chúng.

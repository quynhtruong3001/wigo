# Xác thực và phân quyền

WIGO có hai cách đăng nhập: tài khoản quản lý (email và mật khẩu) và thành viên nộp chứng từ (số điện thoại). Quyền được chia hai tầng: role hệ thống của ASP.NET Core Identity, và vai trò theo từng dự án lưu trong bảng `ProjectMembers`. Ngoài ra người nộp có thể xem giao dịch của mình bằng mã theo dõi mà không cần tài khoản.

Danh sách URL và quyền của từng action xem ở [route.md](route.md).

## Cấu hình Identity

Trong `Program.cs`:

- `AddIdentity<User, IdentityRole>` với lưu trữ EF Core (`WigoDbContext`) và token provider mặc định. `User` kế thừa `IdentityUser`, thêm `FullName` và `MustChangePassword` (xem [co-so-du-lieu.md](co-so-du-lieu.md#aspnetusers-user)).
- Không yêu cầu xác nhận tài khoản hay email (`RequireConfirmedAccount = false`, `RequireConfirmedEmail = false`).
- Mật khẩu: tối thiểu 6 ký tự, không bắt buộc chữ số, chữ hoa, chữ thường hay ký tự đặc biệt.
- Cookie đăng nhập: `LoginPath = /Account/Login`, `LogoutPath = /Account/Logout`, `AccessDeniedPath = /Account/Login`.
- Khi cần đăng nhập, request tới `/Expenses/MyExpenses`, `/Expenses/Resubmit` và `/Expenses/Create` được chuyển sang `/Account/MemberLogin`; mọi đường dẫn khác chuyển sang `/Account/Login`.
- `PasswordSignInAsync` được gọi với `lockoutOnFailure: false`, nên ứng dụng không tự khóa khi nhập sai mật khẩu. Tài khoản bị quản trị viên khóa (`LockoutEnd` ở tương lai) vẫn bị từ chối đăng nhập, form báo "Tài khoản của bạn đã bị khóa".
- `SecurityStampValidatorOptions.ValidationInterval = 1 phút`: mỗi lần quản trị viên khóa, mở khóa, đổi role hoặc đặt mật khẩu tạm đều gọi `UpdateSecurityStampAsync`, nên cookie của người đó hết hiệu lực trong vòng một phút (họ phải đăng nhập lại, lúc đó role mới có hiệu lực).
- `WigoClaimsPrincipalFactory` thêm claim `wigo:must_change_password` khi `User.MustChangePassword = true`; `MustChangePasswordMiddleware` (đứng sau `UseAuthentication`) chuyển mọi request của phiên đó về `/Account/ChangePassword`, trừ chính trang đó, `/Account/Logout` và file tĩnh (đường dẫn có đuôi file).

Role Identity được tạo lúc khởi động (`DbInitializer`): `FinanceLead`, `Member`, `Admin`, `Sponsor`, `SuperAdmin`. Role `Sponsor` chưa được code nào kiểm tra (đăng ký xong chỉ tới trang `Account/SponsorWelcome`). `SuperAdmin` luôn đồng thời giữ `Admin`, nên mọi `[Authorize(Roles = "Admin")]` có sẵn vẫn đúng. Lúc khởi động `lead@wigo.vn` được tạo nếu cấu hình có `Seed:LeadPassword` (thiếu thì không tạo); nếu chưa có ai là `SuperAdmin` thì `lead@wigo.vn` (nếu tồn tại) được thêm vào `SuperAdmin` và `Admin` (giữ `FinanceLead`). Bước này, việc ép mọi `SuperAdmin` có `Admin` và việc gán owner cho dự án chưa có thành viên (xem bên dưới) đều chạy lại mỗi lần khởi động nên idempotent.

Chưa có đăng nhập Google: `Program.cs` không đăng ký provider ngoài nào, các nút "Tiếp tục với Google" trong `Views/Account/Login.cshtml` và `Register.cshtml` chỉ hiện thông báo. Khóa `Authentication:Google:*` nếu có trong cấu hình thì không có tác dụng.

## Đăng nhập quản lý

1. `/Account/Login` nhận email và mật khẩu (`LoginViewModel`), tùy chọn "ghi nhớ đăng nhập".
2. Thành công thì chuyển về `returnUrl` nếu là đường dẫn cục bộ (`Url.IsLocalUrl`), nếu không thì về `/Projects`.
3. `/Account/Register` (công khai) tạo tài khoản với email làm tên đăng nhập, `EmailConfirmed = true`. Form có radio chọn đúng ba vai trò: Trưởng tài chính (`FinanceLead`), Thành viên (`Member`), Nhà tài trợ (`Sponsor`). Server kiểm danh sách cho phép này (`SystemRoles.PublicRegistration`), giá trị khác (kể cả `Admin`, `SuperAdmin`) bị từ chối bằng lỗi model và không tạo tài khoản; không bao giờ tạo role từ dữ liệu form. Sau khi đăng ký: `FinanceLead` về `/Projects`, `Member` về `/Expenses/Create`, `Sponsor` về `/Account/SponsorWelcome`.
4. `/Account/Logout` đăng xuất và về trang chủ.
5. `/Account/ChangePassword` (đăng nhập mới vào được): mật khẩu hiện tại, mật khẩu mới, nhập lại. Thành công thì xóa `MustChangePassword` và làm mới cookie. Tài khoản do quản trị viên tạo hoặc vừa được đặt mật khẩu tạm bị buộc vào trang này cho tới khi đổi xong.

Tài khoản quản lý (`FinanceLead`, `Admin`, `SuperAdmin`) chỉ đăng nhập bằng email và mật khẩu. Quyền vào khu quản lý (`/Projects`, `/Expenses` hàng chờ, `/Reports`, `/api/Chat`, thông báo) cần role `FinanceLead` hoặc `Admin`.

### Quản lý người dùng (`/Users`)

`UsersController` (`[Authorize(Roles = "Admin,SuperAdmin")]`) + `UserAdminService`: danh sách (tìm theo tên, email, số điện thoại, 25 dòng mỗi trang), tạo tài khoản (họ tên, email duy nhất, vai trò, mật khẩu tạm do quản trị viên tự nhập; tài khoản mới có `MustChangePassword = true`), khóa / mở khóa (`LockoutEnd = MaxValue` hoặc `null`), đặt mật khẩu tạm mới, đổi role hệ thống. Quy tắc được kiểm ở service (không chỉ ẩn nút):

- `SuperAdmin` làm được mọi việc, kể cả gán và thu hồi `Admin`/`SuperAdmin` (gán `SuperAdmin` luôn kèm `Admin`).
- `Admin` chỉ thao tác lên tài khoản không phải `Admin`/`SuperAdmin`, và chỉ gán `FinanceLead`/`Member`/`Sponsor`.
- Không ai tự khóa, tự đặt lại mật khẩu hay tự đổi role của chính mình ở đây.
- Luôn còn ít nhất một `SuperAdmin` chưa bị khóa (từ chối khóa hoặc hạ người cuối cùng).
- Mỗi thay đổi ghi một dòng `AuditLog` có `ProjectId = null`, `Action` bắt đầu bằng `account_` (`account_created`, `account_locked`, `account_unlocked`, `account_password_reset`, `account_role_changed`), `Detail` là "tài khoản: cũ → mới"; trang hiện 50 dòng gần nhất. Các truy vấn nhật ký theo dự án lọc theo `ProjectId` nên không thấy các dòng này.

Phòng thử OCR vẫn dùng `[Authorize(Roles = "Admin")]` (SuperAdmin cũng qua được vì giữ `Admin`).

Phòng thử OCR (`GET /OcrLab`, `POST /OcrLab/SetDefault`) chỉ cho role `Admin`, không cho `FinanceLead`. Link sidebar chỉ hiện với Admin; POST đổi model mặc định kiểm tra anti-forgery và ghi log người đổi cùng khóa model.

## Đăng nhập bằng số điện thoại (thành viên)

Dành cho người nộp chứng từ, tại `/Account/MemberLogin`:

1. Người dùng nhập số điện thoại. Số được chuẩn hóa về dạng `0xxxxxxxxx` (chấp nhận khoảng trắng, dấu gạch, đầu `+84` hoặc `84`, hoặc thiếu số 0 đầu). Chỉ nhận số di động Việt Nam có đầu `03`, `05`, `07`, `08`, `09` cộng 8 chữ số, nếu không báo lỗi.
2. Số đã có tài khoản (khớp `PhoneNumber` hoặc `UserName`, kể cả số lưu dạng khác như `0768 738 714` hay `+84...`): đăng nhập luôn. Nếu tài khoản chưa có họ tên và form có điền thì cập nhật họ tên.
3. Số mới: form hỏi thêm họ tên (tối thiểu 2 ký tự), rồi tạo tài khoản `UserName = PhoneNumber = số điện thoại`, không có mật khẩu và không có email (cột `Email` để giá trị rỗng mặc định).
4. Tài khoản khớp số mà đang giữ role `FinanceLead`, `Admin` hoặc `SuperAdmin` bị từ chối: "Tài khoản quản lý đăng nhập bằng email và mật khẩu" kèm liên kết tới `/Account/Login`; tài khoản bị khóa cũng bị từ chối. Với các tài khoản còn lại, mọi lần đăng nhập bằng số điện thoại đều thêm role `Member`, đăng xuất phiên hiện tại của trình duyệt rồi đăng nhập lại với cookie bền (`isPersistent: true`). (Bước mật khẩu cho thành viên là việc của batch kế tiếp.)
5. Sau đó chuyển về `returnUrl` cục bộ, mặc định `/Expenses/Create`.

Phiên bản hiện tại không có bước xác minh OTP: comment trong `AccountController` ghi "No SMS / OTP for now". `Services/MemberOtpService.cs` (mã 6 số, hiệu lực 5 phút, tối đa 5 lần nhập sai, gửi lại sau 60 giây, tối đa 5 SMS mỗi số và 15 SMS mỗi IP mỗi giờ, trạng thái lưu trong `IMemoryCache` nên chỉ đúng với một instance) và các `ISmsSender` đã được đăng ký trong DI nhưng chưa có nơi nào gọi. Do đó các khóa `Sms:*` hiện không ảnh hưởng đến đăng nhập (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#khóa-cấu-hình)).

Thành viên chỉ dùng được các màn hình nộp và theo dõi: `Create`, `MyExpenses`, `Resubmit`. Các action này là `[AllowAnonymous]` ở cấp attribute nhưng tự gọi `RequireMember()` (đã đăng nhập và có role `Member`), vì controller `ExpensesController` đặt `[Authorize]` ở cấp class và các action quản lý bên trong yêu cầu role `FinanceLead`/`Admin`.

## Role hệ thống và vai trò theo dự án

| Tầng | Giá trị | Lưu ở | Quyết định điều gì |
|---|---|---|---|
| Role hệ thống | `FinanceLead`, `Admin`, `SuperAdmin`, `Member`, `Sponsor` | Identity (`AspNetUserRoles`) | Có vào được khu quản lý hay khu thành viên không (attribute `[Authorize(Roles = ...)]` và `RequireMember`). |
| Vai trò theo dự án | `owner` (Trưởng dự án), `approver` (Người duyệt), `viewer` (Người xem) | `ProjectMembers` (khớp theo email) | Người đó làm được gì trong từng dự án cụ thể. |

Role hệ thống là điều kiện cần; vai trò theo dự án thu hẹp thêm trong khu quản lý. Hai tầng độc lập: một tài khoản `FinanceLead` vẫn có thể chỉ là Người xem của một dự án.

### Cách xác định vai trò theo dự án

`ProjectAccessService.RoleAsync(user, projectId)` trả về theo thứ tự:

1. Chưa đăng nhập: không có quyền (`null`).
2. Role `Admin` (hoặc `SuperAdmin`): vai trò `admin` (toàn quyền với mọi dự án).
3. Dự án không tồn tại: `null`.
4. Dòng `ProjectMember` có email trùng email của người dùng (không phân biệt hoa thường) quyết định vai trò. Nếu không có dòng nào khớp mà người dùng là người tạo dự án (`Project.CreatedByUserId`) thì là `owner`, còn lại `null`.

Từ 1w1 không còn quy tắc "dự án chưa có thành viên thì mọi `FinanceLead` là owner": role hệ thống `FinanceLead` không tự cho quyền vào dự án nào. Migration `AccountAdmin1w1A` (và `DbInitializer` mỗi lần khởi động, cho dự án mới thiếu owner) gán cho dự án chưa có dòng thành viên nào một `owner`: người tạo nếu tài khoản còn, nếu không thì `lead@wigo.vn`, nếu không có nữa thì bỏ qua (chỉ Admin thấy). Dòng chuyển đổi có `AddedBy = "Chuyển đổi 1w1"`.

Email lấy từ claim email, nếu không có thì từ bảng `AspNetUsers`. Cấp quyền cho một email không gửi lời mời; người đó phải đăng nhập bằng tài khoản có đúng email này.

`VisibleProjectIdsAsync` dùng cùng quy tắc để lọc danh sách dự án (trang `/Projects`, sidebar, thông báo). `Admin`/`SuperAdmin` thấy tất cả. `ReportsController` (xuất Excel/PDF) và các action cũ `Expenses/Edit`, `Delete`, `Review` cũng kiểm vai trò theo dự án; xuất báo cáo "mọi dự án" (không có `projectId`) chỉ dành cho Admin.

Quy tắc khi sửa danh sách thành viên (`AddMember`, `ChangeMemberRole`, `RemoveMember`):

- Email phải hợp lệ, vai trò thuộc `owner`/`approver`/`viewer`, mỗi email chỉ một dòng trong một dự án.
- Nếu dự án chưa có dòng thành viên nào (không còn xảy ra với dữ liệu đã chuyển đổi), lần cấp quyền đầu tiên thêm người cấp làm `owner` (nếu có email và khác email được cấp).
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

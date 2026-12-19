# Xác thực và phân quyền

WIGO có hai cách đăng nhập: tài khoản quản lý (email và mật khẩu) và thành viên nộp chứng từ (số điện thoại hoặc email, kèm mật khẩu). Quyền được chia hai tầng: role hệ thống của ASP.NET Core Identity, và vai trò theo từng dự án lưu trong bảng `ProjectMembers`. Ngoài ra người nộp có thể xem giao dịch của mình bằng mã theo dõi mà không cần tài khoản.

Danh sách URL và quyền của từng action xem ở [route.md](route.md).

## Cấu hình Identity

Trong `Program.cs`:

- `AddIdentity<User, IdentityRole>` với lưu trữ EF Core (`WigoDbContext`) và token provider mặc định. `User` kế thừa `IdentityUser`, thêm `FullName`, `MustChangePassword` và `LoginCount` (xem [co-so-du-lieu.md](co-so-du-lieu.md#aspnetusers-user)).
- Không yêu cầu xác nhận tài khoản hay email (`RequireConfirmedAccount = false`, `RequireConfirmedEmail = false`).
- Mật khẩu: tối thiểu 6 ký tự, không bắt buộc chữ số, chữ hoa, chữ thường hay ký tự đặc biệt.
- Cookie đăng nhập: `LoginPath = /Account/Login`, `LogoutPath = /Account/Logout`, `AccessDeniedPath = /Account/Login`.
- Khi cần đăng nhập, request tới `/Expenses/MyExpenses`, `/Expenses/Resubmit` và `/Expenses/Create` được chuyển sang `/Account/MemberLogin`; mọi đường dẫn khác chuyển sang `/Account/Login`.
- `PasswordSignInAsync` được gọi với `lockoutOnFailure: false`, nên ứng dụng không tự khóa khi nhập sai mật khẩu. Tài khoản bị quản trị viên khóa (`LockoutEnd` ở tương lai) vẫn bị từ chối đăng nhập, form báo "Tài khoản của bạn đã bị khóa".
- `SecurityStampValidatorOptions.ValidationInterval = 1 phút`: mỗi lần quản trị viên khóa, mở khóa, đổi role hoặc đặt mật khẩu tạm đều gọi `UpdateSecurityStampAsync`, nên cookie của người đó hết hiệu lực trong vòng một phút (họ phải đăng nhập lại, lúc đó role mới có hiệu lực).
- `WigoClaimsPrincipalFactory` thêm claim `wigo:must_change_password` khi `User.MustChangePassword = true`; `MustChangePasswordMiddleware` (đứng sau `UseAuthentication`) chuyển mọi request của phiên đó về `/Account/ChangePassword`, trừ chính trang đó, `/Account/Logout` và file tĩnh (đường dẫn có đuôi file). Cùng middleware chặn thành viên chưa có email từ lần đăng nhập thứ 2 (claim `wigo:needs_email`, trang `/Account/AddEmail`, xem mục đăng nhập thành viên).

Role Identity được tạo lúc khởi động (`DbInitializer`): `FinanceLead`, `Member`, `Admin`, `Sponsor`, `SuperAdmin`. Role hệ thống `Sponsor` chỉ dùng để điều hướng sau đăng nhập tới `/Sponsor`; quyền thật nằm ở vai trò dự án `sponsor` (xem mục "Nhà tài trợ (1w32)" ở cuối). `SuperAdmin` luôn đồng thời giữ `Admin`, nên mọi `[Authorize(Roles = "Admin")]` có sẵn vẫn đúng. Lúc khởi động `lead@wigo.vn` được tạo nếu cấu hình có `Seed:LeadPassword` (thiếu thì không tạo); nếu chưa có ai là `SuperAdmin` thì `lead@wigo.vn` (nếu tồn tại) được thêm vào `SuperAdmin` và `Admin` (giữ `FinanceLead`). Bước này, việc ép mọi `SuperAdmin` có `Admin` và việc gán owner cho dự án chưa có thành viên (xem bên dưới) đều chạy lại mỗi lần khởi động nên idempotent.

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

## Đăng nhập thành viên (số điện thoại hoặc email + mật khẩu)

Dành cho người nộp chứng từ, tại `/Account/MemberLogin`. Một ô nhập "số điện thoại hoặc email" rồi đi qua các bước (`MemberLoginViewModel.Step`):

1. **identify**: có `@` thì coi là email, ngược lại chuẩn hóa số về `0xxxxxxxxx` (chấp nhận khoảng trắng, dấu gạch, đầu `+84`/`84`, thiếu số 0 đầu; chỉ nhận số di động `03/05/07/08/09`). Tìm tài khoản theo `Email` hoặc theo `PhoneNumber`/`UserName` (kể cả số lưu dạng khác).
2. **Tài khoản quản lý** (`FinanceLead`/`Admin`/`SuperAdmin`): gõ số điện thoại thì bị từ chối ("Tài khoản quản lý đăng nhập bằng email và mật khẩu"); gõ email thì được chuyển sang `/Account/Login`. Tài khoản bị khóa (hoặc tạm khóa) bị từ chối.
3. **Đã có mật khẩu** → bước **login**: nhập mật khẩu, kiểm tra bằng `CheckPasswordSignInAsync(lockoutOnFailure: true)`. Lockout mặc định của Identity: 5 lần sai thì khóa 5 phút (số điện thoại dễ đoán nên bật ở đây; trang `/Account/Login` của quản lý không bật).
4. **Số mới** → bước **register**: số + họ tên (tối thiểu 2 ký tự) + mật khẩu + nhập lại; tạo `UserName = PhoneNumber = số`, `Email` rỗng, role `Member`, đăng nhập luôn (đăng ký tính là lần đăng nhập 1). Email mới (chưa có tài khoản) không đăng ký ở đây: dùng `/Account/Register`.
5. **Thành viên cũ chưa có mật khẩu** (tạo trước batch 1w1 B) → bước **setpassword** chỉ cho số điện thoại: đặt mật khẩu (`AddPasswordAsync`) rồi đăng nhập. **Bước này không có OTP**: ai biết số của tài khoản chưa có mật khẩu đều chiếm được nó (mức rủi ro bằng cách đăng nhập không mật khẩu trước đây); SMS OTP là mục backlog 1w4. Khi đã có mật khẩu, bước này không còn dùng được (bước `setpassword` gửi lên tài khoản đã có mật khẩu bị đưa về bước `login`) và đăng nhập chỉ bằng số điện thoại bị đóng. Đăng nhập bằng email cho tài khoản chưa có mật khẩu bị từ chối với hướng dẫn dùng số điện thoại.
6. Mọi đường chỉ gán role `Member` (số điện thoại luôn thêm `Member`; email chỉ thêm khi tài khoản chưa có role nào), không bao giờ cấp quyền quản lý. Đăng nhập xong: đăng xuất phiên hiện tại của trình duyệt rồi đăng nhập lại với cookie bền, chuyển về `returnUrl` cục bộ (mặc định `/Expenses/Create`).

### Email bắt buộc, muộn nhất ở lần đăng nhập thứ 2

- `User.LoginCount` tăng sau mỗi lần đăng nhập thành công ở mọi đường (đăng nhập thành viên, `/Account/Login`; đăng ký bằng email hoặc bằng số điện thoại đặt sẵn 1).
- Lần 1 chưa có email: toast cảnh báo "lần sau cần có email", dùng `/Account/AddEmail` để bổ sung ngay.
- Từ lần 2 mà `Email` trống: `WigoClaimsPrincipalFactory` thêm claim `wigo:needs_email`, `MustChangePasswordMiddleware` chuyển mọi request về `/Account/AddEmail` (trừ trang đó, `/Account/ChangePassword`, `/Account/Logout`, file tĩnh) cho tới khi lưu email. Cổng mật khẩu tạm được xét trước.
- Email phải hợp lệ và duy nhất không phân biệt hoa thường (kiểm tra cả `Email` lẫn `UserName` của tài khoản khác; `RequireUniqueEmail` không bật vì tài khoản số điện thoại có `Email` rỗng). Lưu vào `Email` (UserName vẫn là số điện thoại), không gửi email xác nhận (chưa có dịch vụ mail), `EmailConfirmed` giữ nguyên.
- `/Account/Login` tìm tài khoản theo `Email` (không theo `UserName`), nên thành viên đăng ký bằng số điện thoại sau khi thêm email vẫn đăng nhập được ở đó.
- Trang `/Users` hiện nhãn "Chưa có email" / "Chưa có mật khẩu" cạnh mỗi tài khoản.

`Services/MemberOtpService.cs` và các `ISmsSender` vẫn được đăng ký trong DI nhưng không có nơi nào gọi, nên các khóa `Sms:*` không ảnh hưởng đến đăng nhập (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#khóa-cấu-hình)).

Thành viên chỉ dùng được các màn hình nộp và theo dõi: `Create`, `MyExpenses`, `Resubmit`. `Resubmit` chỉ mở được cho chủ giao dịch, người giữ mã theo dõi hoặc người quản lý có `CanApprove` ở dự án của giao dịch (không còn đặc quyền chung cho mọi `FinanceLead`), và chỉ khi giao dịch "Cần bổ sung". Các action này là `[AllowAnonymous]` ở cấp attribute nhưng tự gọi `RequireMember()` (đã đăng nhập và có role `Member`), vì controller `ExpensesController` đặt `[Authorize]` ở cấp class và các action quản lý bên trong yêu cầu role `FinanceLead`/`Admin`.

## Role hệ thống và vai trò theo dự án

| Tầng | Giá trị | Lưu ở | Quyết định điều gì |
|---|---|---|---|
| Role hệ thống | `FinanceLead`, `Admin`, `SuperAdmin`, `Member`, `Sponsor` | Identity (`AspNetUserRoles`) | Có vào được khu quản lý hay khu thành viên không (attribute `[Authorize(Roles = ...)]` và `RequireMember`). |
| Vai trò theo dự án | `owner` (Trưởng dự án), `approver` (Người duyệt), `viewer` (Người xem), `submitter` (Thành viên nộp), `sponsor` (Nhà tài trợ) | `ProjectMembers` (khớp theo `UserId`; từ đợt D không còn khớp theo email) | Người đó làm được gì trong từng dự án cụ thể. Từ 1w1 đợt C đây là NGUỒN DUY NHẤT cho quyền vào dự án. |

Role hệ thống là điều kiện cần; vai trò theo dự án thu hẹp thêm. Hai tầng độc lập: một tài khoản `FinanceLead` vẫn có thể chỉ là Người xem của một dự án.

### Cách xác định vai trò theo dự án

`ProjectAccessService.RoleAsync(user, projectId)` trả về theo thứ tự:

1. Chưa đăng nhập: không có quyền (`null`).
2. Role `Admin` (hoặc `SuperAdmin`): vai trò `admin` (toàn quyền với mọi dự án có thật; dự án không tồn tại thì `null`).
3. Các dòng `ProjectMember` ĐANG HOẠT ĐỘNG (`Status = active`) của dự án có `UserId` khớp người dùng. Dòng bị vô hiệu hóa (`Status = disabled`) không cho vai trò nào, có hiệu lực ngay vì vai trò đọc từ DB ở mỗi request. Nhiều dòng khớp thì vai trò cao nhất thắng (thứ tự `owner` > `approver` > `viewer` > `submitter` > `sponsor`).
4. Phòng thủ: dòng `owner`/`approver`/`viewer` chỉ có hiệu lực khi tài khoản có role hệ thống `FinanceLead`, `Admin` hoặc `SuperAdmin`; ngược lại coi như không có dòng đó.
5. Người dùng là `FinanceLead` tạo dự án (`Project.CreatedByUserId`) và dự án chưa có dòng nào cho họ (kể cả dòng bị vô hiệu hóa): `owner`. Còn lại `null`.

Từ 1w1 đợt D quyền cấp trước theo email đã bỏ (email chưa xác minh nên có thể bị chiếm): không còn khớp theo email và không còn gắn lười `UserId`. Migration `ProjectInvites1w1D` gắn `UserId` lần cuối theo email cho người đã đăng ký từ sau đợt C; dòng còn `UserId` = null ở lại bảng nhưng KHÔNG có hiệu lực, trang Chia sẻ hiện nhãn "Cấp trước kiểu cũ — không còn hiệu lực, hãy gửi link mời" với nút gỡ.

Role hệ thống `FinanceLead` không tự cho quyền vào dự án nào. Migration `AccountAdmin1w1A` (và `DbInitializer` mỗi lần khởi động, cho dự án mới thiếu owner) gán cho dự án chưa có dòng thành viên nào một `owner`: người tạo nếu tài khoản còn, nếu không thì `lead@wigo.vn`, nếu không có nữa thì bỏ qua (chỉ Admin thấy). Dòng chuyển đổi có `AddedBy = "Chuyển đổi 1w1"`. Migration `ProjectMembers1w1C` thêm `UserId`, gắn các dòng cũ theo email và tạo dòng `submitter` (`AddedBy = "Tự động (1w1 đợt C)"`) cho mọi tài khoản `Member` đã từng nộp giao dịch vào dự án đó, để thành viên đang dùng không mất quyền nộp.

Các hàm lọc theo dự án (đều dựa trên cùng quy tắc trên; `Admin`/`SuperAdmin` nhận `null` = tất cả):

| Hàm | Trả về | Dùng cho |
|---|---|---|
| `VisibleProjectIdsAsync` | dự án có vai trò `owner`/`approver`/`viewer` | trang `/Projects`, sidebar, thông báo |
| `SubmittableProjectIdsAsync` | `owner`/`approver`/`viewer`/`submitter` | form nộp giao dịch (`Expenses/Create`) |
| `ApprovableProjectIdsAsync` | `owner`/`approver` | danh sách dự án ở `Expenses/Edit` |
| `SponsorProjectIdsAsync` | vai trò `sponsor` | `Account/SponsorWelcome` |

Mọi chỗ gọi `RoleAsync` KHÔNG được coi `role != null` là "xem được trang nội bộ" nữa: dùng `WigoRoles.CanView` (xem nội bộ), `CanApprove`, `CanManage`, `CanSubmit`, `CanSeeSponsorReport`. `ReportsController` (xuất Excel/PDF), `ChatController`, `Expenses/Index|Details|Evidence` và các action cũ `Expenses/Edit`, `Delete`, `Review` kiểm vai trò theo dự án; xuất báo cáo "mọi dự án" (không có `projectId`) chỉ dành cho Admin.

### Cấp quyền thành viên (`AddMember`, `ChangeMemberRole`, `RemoveMember`)

Chỉ `owner` và `admin` (`WigoRoles.CanManage`). Ô nhập nhận email HOẶC số điện thoại di động Việt Nam:

- Email hoặc số điện thoại có tài khoản: lưu `UserId` (`Email` điền từ tài khoản nếu có). Chưa có tài khoản (cả email lẫn số điện thoại): TỪ CHỐI ("Người này chưa có tài khoản. Hãy gửi link mời tham gia..."); người mới vào qua link mời + duyệt (mục dưới). Người đang bị vô hiệu hóa: từ chối, phải mở lại. Cấp trực tiếp cho người đang có yêu cầu chờ thì yêu cầu đó được đóng là đã duyệt.
- Vai trò dự án cho phép theo role hệ thống của tài khoản (`WigoRoles.AllowedFor`): `FinanceLead`/`Admin`/`SuperAdmin` được cả 5 vai trò; tài khoản chỉ có `Member` chỉ được `submitter` hoặc `sponsor`; tài khoản chỉ có `Sponsor` chỉ được `sponsor`. Kiểm ở cả `AddMember` và `ChangeMemberRole`; ô chọn vai trò trong danh sách chỉ liệt kê vai trò được phép.
- Mỗi tài khoản chỉ một dòng trong một dự án.
- Nếu dự án chưa có dòng thành viên nào, lần cấp quyền đầu tiên thêm người cấp làm `owner`.
- Không thể hạ vai trò hoặc xóa Trưởng dự án cuối cùng (chỉ tính Trưởng dự án đang hoạt động). Dòng bị vô hiệu hóa không đổi vai trò, không gỡ được.
- Người tạo dự án qua giao diện được thêm làm `owner` ngay khi tạo.
- Nhật ký `access_granted` / `access_changed` / `access_removed` ghi email hoặc số điện thoại và nhãn vai trò.

### Link mời tham gia và yêu cầu tham gia (1w1 đợt D)

`JoinController` (`/Join/{token}`) + `ProjectInviteService`. Trưởng dự án (`CanManage`) tạo link ở `Projects/Share` (mục "Link mời tham gia"): chọn vai trò được mời (cả 5), nhãn, ngày hết hạn (cuối ngày giờ Việt Nam) và số yêu cầu tối đa tùy chọn; thu hồi bất kỳ lúc nào; nhiều link mỗi dự án. Token 32 ký tự từ `RandomNumberGenerator`, unique. Link này khác link nộp chứng từ.

- `GET /Join/{token}` (`[AllowAnonymous]`): link sai/thu hồi chỉ báo "không dùng được" (không lộ gì); hết hạn / hết lượt báo tương ứng (không hiện tên dự án); link còn hiệu lực hiện tên dự án + vai trò được mời. Chưa đăng nhập: nút đăng nhập/đăng ký kèm `ReturnUrl` về trang này (vai trò quản lý: `/Account/Login` + `/Account/Register`; submitter/sponsor: `/Account/MemberLogin`). `Login`, `Register` và `MemberLogin` đều nhận `ReturnUrl` và chỉ chấp nhận `Url.IsLocalUrl`. Đã là thành viên → báo đã là thành viên (kèm nút vào); đang có yêu cầu chờ → báo đang chờ; bị vô hiệu hóa → "Bạn không thể gửi yêu cầu vào dự án này" (không nêu lý do).
- `POST /Join/{token}` (`[Authorize]` + antiforgery): tạo `ProjectJoinRequest` (chờ duyệt) kèm lời nhắn tùy chọn (300 ký tự). `UseCount` của link tăng nguyên tử (`UPDATE ... WHERE còn hiệu lực`) trong cùng transaction; `MaxUses` đếm yêu cầu. Chỉ mục duy nhất có lọc `(ProjectId, UserId) WHERE Status = 'pending'` chặn yêu cầu trùng. `RequestJoinAsync(projectId, userId, role, inviteId?, message)` cho phép `inviteId` = null để đợt E (link nộp chứng từ dài hạn) tạo yêu cầu `submitter` không qua link mời.
- MỌI yêu cầu, ở mọi vai trò, chờ duyệt. `ProjectsController.ApproveJoin` / `RejectJoin` (kiểm `CanManage`): duyệt chọn vai trò (mặc định = vai trò xin; nếu `WigoRoles.AllowedFor(role hệ thống của tài khoản)` không cho thì chọn sẵn vai trò phù hợp nhất và hiện ghi chú; server từ chối vai trò không được phép) rồi tạo `ProjectMember` có `UserId`. Từ chối có lý do tùy chọn. Duyệt một lần cho mỗi người mỗi dự án: bị gỡ rồi quay lại phải được duyệt lại.
- Nhật ký: `invite_created`, `invite_revoked`, `join_requested`, `join_approved`, `join_rejected`. Không có thông báo trong ứng dụng cho yêu cầu mới (cơ chế `LeadNotifications` gắn với giao dịch + luật bất thường nên không dùng được); thay vào đó tab "Chia sẻ" hiện huy hiệu số yêu cầu đang chờ cho Trưởng dự án.

### Vô hiệu hóa thành viên (1w1 đợt D)

`ProjectsController.DisableMember` / `EnableMember` (`CanManage`). Cột mới trên `ProjectMembers`: `Status` (`active|disabled`), `DisabledReason` (`fraud` "Nghi gian lận / khai khống", `left` "Không còn tham gia", `other` "Khác" bắt buộc ghi chú), `DisabledNote`, `DisabledAt`, `DisabledByName`. Không vô hiệu hóa chính mình, không vô hiệu hóa Trưởng dự án hoạt động cuối cùng. Vô hiệu hóa → không có vai trò nào trong dự án, loại khỏi mọi `*ProjectIds`, không gửi được yêu cầu tham gia; chỉ mở lại được ở Chia sẻ. KHÔNG gỡ được dòng đang bị vô hiệu hóa (gỡ sẽ xóa dấu chặn): "Mở lại trước khi gỡ, hoặc giữ ở trạng thái vô hiệu hóa". Nhật ký `member_disabled` (kèm lý do và ghi chú), `member_enabled`.

Ảnh hưởng tới giao dịch: giao dịch cũ giữ nguyên nhưng hiện nhãn "Người nộp đã bị vô hiệu hóa" ở danh sách `Expenses/Index` và trang `Expenses/Details` khi người nộp (`Expenses.CreatedByUserId`) đang bị vô hiệu hóa trong dự án đó. Giao dịch đang chờ duyệt của họ bị giữ: trang duyệt hiện cảnh báo đỏ kèm lý do, `Expenses/Decide` từ chối `approve` ở phía server (từ chối / yêu cầu bổ sung vẫn được). Trang theo dõi của người nộp không đổi. Quy tắc nằm ở `IProjectAccessService.IsSubmitterDisabledAsync(projectId, userId)`; 1w30 (hoàn tiền) dùng lại để giữ khoản hoàn.

### Ma trận quyền

| Thao tác | Trưởng dự án | Người duyệt | Người xem | Thành viên nộp | Nhà tài trợ | Admin |
|---|---|---|---|---|---|---|
| Xem tổng quan, ngân sách, báo cáo, chia sẻ, hàng chờ, chi tiết giao dịch, thông báo | Có | Có | Có | Không | Không | Có |
| Hỏi WIGO (`/api/Chat`) về dự án | Có | Có | Có | Không | Không | Có |
| Xuất PDF/Excel báo cáo dự án | Có | Có | Có | Không | Không | Có |
| Mở báo cáo nhà tài trợ (`SponsorReport`) và logo/con dấu | Có | Có | Có | Không | Có | Có |
| Nộp chứng từ vào dự án (khu thành viên, cần role hệ thống `Member`) | Có | Có | Có | Có | Không | Không (không phải `Member`) |
| Duyệt, yêu cầu bổ sung, từ chối giao dịch (`Decide`) | Có | Có | Không | Không | Không | Có |
| Sửa dự án (tên, thời gian, ngưỡng duyệt) | Có | Không | Không | Không | Không | Có |
| Thêm hạng mục ngân sách, nguồn tài trợ | Có | Không | Không | Không | Không | Có |
| Bật/tắt cổng công khai, bật/tắt nhận chứng từ | Có | Không | Không | Không | Không | Có |
| Lưu logo, con dấu, người ký (`SaveBranding`) | Có | Không | Không | Không | Không | Có |
| Cấp, đổi, thu hồi quyền thành viên; tạo/thu hồi link mời; duyệt/từ chối yêu cầu tham gia; vô hiệu hóa/mở lại thành viên | Có | Không | Không | Không | Không | Có |
| Đóng sổ, mở lại, xóa dự án | Có (và phải có role hệ thống `FinanceLead` hoặc `Admin`) | Không | Không | Không | Không | Có |

Cổng công khai `/p/{token}` (khi dự án bật công khai) ai có link cũng mở được nên Nhà tài trợ mở được như mọi người; khi cổng tắt, chỉ thành viên dự án đăng nhập xem được bản xem trước. Hàng chờ và trình che chứng từ (`/Projects/{id}/Redactions`) cần vai trò dự án Trưởng dự án / Người duyệt (`WigoRoles.CanApprove`).

### Cổng nộp chứng từ (khu thành viên)

`Expenses/Create` (GET và POST) yêu cầu role hệ thống `Member` (`RequireMember`) và thêm điều kiện vai trò dự án:

- GET: danh sách dự án = `SubmittableProjectIdsAsync` giao với dự án chưa lưu trữ và đang nhận chứng từ. Không có dự án nào: trang "Bạn chưa thuộc dự án nào đang nhận chứng từ" (`Views/Expenses/NoProject.cshtml`). `projectId` trên URL chỉ được dùng nếu người đó được phép nộp vào dự án đó, nếu không thì lấy dự án đầu tiên trong danh sách; có từ hai dự án thì form hiện ô chọn dự án (đổi dự án = tải lại form với `?projectId=`).
- POST `Create` và `SaveDraft`: server kiểm lại `ProjectId` bằng `RoleAsync` + `WigoRoles.CanSubmit`; sai thì chuyển về form kèm thông báo (POST) hoặc HTTP 403 JSON (nháp). `ExtractOcr`/`ExtractOcrBatch` không nhận `projectId` nên không cần kiểm.
- Không có đường nộp ẩn danh (không đăng nhập) vào dự án: nộp mới đều qua `RequireMember` hoặc link nộp `/g/{token}`. Mã theo dõi `/track/...` để xem trạng thái và, riêng khi giao dịch "Cần bổ sung", nộp bổ sung chứng từ qua `/track/{token}/bo-sung` (chỉ đúng giao dịch của mã đó).

Hai điểm bổ sung:

- Tạo dự án mới (`/Projects/Create`) chỉ cho `FinanceLead`/`Admin`/`SuperAdmin` (`[Authorize(Roles)]`, thành viên và nhà tài trợ bị chặn; nút "Tạo dự án" ẩn với họ) và không kiểm tra vai trò theo dự án vì dự án chưa tồn tại; người tạo trở thành Trưởng dự án (nếu là `FinanceLead`/`Admin`, xem quy tắc phòng thủ).
- Khu công khai (`/Portal/...`, `/track/...`, `/org/...`) không dùng vai trò theo dự án. `Account/SponsorWelcome` liệt kê các dự án mà người dùng có vai trò `sponsor` (liên kết tới cổng công khai nếu bật và tới `SponsorReport` của từng nguồn tài trợ).

## Tài khoản demo (1w36)

Tài khoản có `AspNetUsers.IsDemo` = true (bộ demo, xem [co-so-du-lieu.md](co-so-du-lieu.md#seed-lúc-khởi-động-và-script-sql-mẫu)) được dùng công khai nên chịu giới hạn ở server. `WigoClaimsPrincipalFactory` thêm claim `wigo:demo` = `1` khi đăng nhập / làm mới phiên (1 phút một lần), và bỏ qua `MustChangePassword` / `NeedsEmail` cho tài khoản này.

| Hạn chế | Cách chặn | Kết quả |
|---|---|---|
| Đổi mật khẩu, bổ sung email, SĐT (`/Account/ChangePassword`, `/Account/AddEmail`) | `[DenyDemo]` trên action | HTTP 403 + lý do tiếng Việt |
| Tạo / xóa dự án, tạo link mời, tạo link nộp (`Projects/Create`, `Delete`, `CreateInvite`, `CreateSubmitLink`) | `[DenyDemo]` | HTTP 403 |
| Trang `/Users` | `[Authorize(Roles = "Admin,SuperAdmin")]` (tài khoản demo không có role này) + `[DenyDemo]` trên controller | Về trang đăng nhập / 403 |
| AI mỗi ngày, giao dịch mỗi ngày, file / dung lượng mỗi ngày | `IDemoLimitService` (bộ đếm `DemoUsageCounters`) tại OCR, gợi ý che, kiểm file, nộp giao dịch và `DemoUploadFilter` cho mọi POST có file | HTTP 429 + thông báo, ghi `AuditLogs` `demo_limit` |
| Số POST mỗi phút | `RateLimiter` toàn cục, phân vùng theo người dùng + "thế hệ" | HTTP 429 |
| Đăng nhập sai | Trang đăng nhập quản lý dùng `lockoutOnFailure` cho tài khoản demo; khóa tối đa `Demo:LockoutMinutes` (5) phút | Thông báo khóa |

Giá trị mặc định và tên khóa cấu hình ở [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#cấu-hình-demo-và-lệnh-reset-demo-1w36). Link nộp cho người ngoài (`/g/{token}`) không đăng nhập nên không thuộc giới hạn này.

SuperAdmin xem và quản lý ở `/Users`, bảng "Tài khoản demo": mật khẩu chung hiện tại (`Seed:DemoPassword` hoặc "chưa cấu hình"), trạng thái khóa (đến mấy giờ, số lần sai), mức dùng hôm nay so với giới hạn, và nút "Gỡ khóa" / "Đặt lại giới hạn" cho từng tài khoản hoặc tất cả (POST có antiforgery, `[Authorize(Roles = "SuperAdmin")]`, ghi `AuditLogs` `demo_unlock` / `demo_reset_limits`).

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

## Link nộp cho người ngoài (1w1 đợt E)

- `GuestController` là `[AllowAnonymous]`; **mọi request** (xem trang, nộp, OCR, đọc QR) gọi lại `ISubmitLinkService.ResolveAsync(token)`: link phải còn hiệu lực (không thu hồi, chưa hết hạn, chưa hết lượt) và dự án còn nhận chứng từ. Chỉ link còn hiệu lực mới lộ tên dự án, nhãn, hạng mục.
- Tạo/thu hồi/in link: `WigoRoles.CanApprove` (Trưởng dự án, Người duyệt; Người xem và Thành viên nộp không). Xem số tài khoản đầy đủ + số điện thoại + ảnh QR: `CanApprove`.
- POST ẩn danh có antiforgery và rate limit (`guest`: 12 yêu cầu/phút/IP, cấu hình `Guest:RequestsPerMinute`; OCR dùng `ocr` + trần 20 file/giờ mỗi (link, IP) trong bộ nhớ tiến trình).
- Mã theo dõi của giao dịch người ngoài dài hơn (`tk_` + 16 hex) vì là cách duy nhất để họ xem lại.

## Nhà tài trợ (1w32)

- **Nhận diện:** vai trò dự án `sponsor` trong `ProjectMembers` (thành viên `Active`, khớp `UserId`); role hệ thống `Sponsor` chỉ giúp đăng nhập và điều hướng tới `/Sponsor`. `ProjectAccessService.RoleAsync` trả `sponsor` cho dự án đó; `WigoRoles.CanView` / `CanApprove` / `CanSubmit` đều `false` nên nhà tài trợ không mở được trang quản lý nào.
- **Gắn nguồn:** bảng `SponsorSourceLinks` (nhiều-nhiều giữa `ProjectMembers` có role `sponsor` và `FundingSources` cùng dự án). Trưởng dự án (hoặc admin) đặt khi duyệt yêu cầu tham gia hoặc ở trang Chia sẻ / tab Nhà tài trợ; mọi thay đổi ghi `AuditLogs` (`sponsor_sources`).
- **Phạm vi dữ liệu:** số liệu toàn dự án (tiền vào / ra / dòng tiền) thì xem được; quyền lợi, khoản đã chuyển, báo cáo nhà tài trợ (`Projects/SponsorReport`) chỉ của các nguồn được gắn; câu hỏi và chứng từ chuyển khoản chỉ của chính người gửi.
- **Chứng từ:** chỉ ảnh đã che (`Redacted` / `NotNeeded`) qua `Sponsor/{projectId}/Evidence/...`; chứng từ đang chờ che hiện dòng "đang được che", không công khai hoặc chưa có bản che hiện "không hiển thị". URL file gốc (`/uploads/receipts/...`), thông tin hoàn tiền (số tài khoản, QR, chứng từ hoàn), ghi chú duyệt, tên / số điện thoại người nộp, cảnh báo bất thường không được đưa vào dữ liệu gửi cho nhà tài trợ.
- **Thao tác ghi duy nhất:** báo khoản đã chuyển (chờ Trưởng dự án / Người duyệt xác nhận) và đặt câu hỏi; mọi POST có antiforgery. Thành viên bị vô hiệu hóa mất toàn bộ quyền ngay (`EffectiveRolesAsync` chỉ tính dòng `Active`).

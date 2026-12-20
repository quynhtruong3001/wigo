# Danh sách route

Liệt kê mọi action public trong `Controllers/*.cs`: method HTTP, URL, quyền truy cập và mục đích. Các luồng nghiệp vụ đứng sau từng action xem ở [luong-nghiep-vu.md](luong-nghiep-vu.md); cách kiểm tra quyền xem ở [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md).

## Cách đọc

Route mặc định (`Program.cs`) là `{controller=Home}/{action=Index}/{id?}`, nên action không có attribute route có URL `/{Controller}/{Action}/{id?}`. Action có `[Route]` chỉ truy cập được bằng URL khai báo trong attribute, không qua route mặc định.

Cột "Truy cập" dùng các ký hiệu sau:

| Ký hiệu | Nghĩa |
|---|---|
| Công khai | Không yêu cầu đăng nhập (`[AllowAnonymous]`, hoặc controller không đặt `[Authorize]`). |
| Công khai, kiểm tra Member | Đánh dấu `[AllowAnonymous]` nhưng action tự gọi `RequireMember()`: phải đăng nhập bằng số điện thoại (role `Member`), nếu không bị chuyển sang `/Account/MemberLogin`. |
| Đã đăng nhập | `[Authorize]` không giới hạn role: mọi tài khoản đã đăng nhập. |
| FinanceLead, Admin | `[Authorize(Roles = "FinanceLead,Admin")]`. |
| + vai trò dự án | Ngoài ra action kiểm tra vai trò theo dự án qua `IProjectAccessService.RoleAsync`. "Có quyền với dự án" là có bất kỳ vai trò nào (`owner`, `approver`, `viewer`, `admin`); "Trưởng dự án" là `owner` hoặc `admin` (`WigoRoles.CanManage`); "Người duyệt trở lên" là `owner`, `approver` hoặc `admin` (`WigoRoles.CanApprove`). |

Action không có attribute HTTP method nhận mọi method; cột "Method" ghi `Mọi` cho các action này. POST có `[ValidateAntiForgeryToken]` cần token chống giả mạo form (các form Razor tự thêm).

## HomeController

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | Mọi | `/`, `/Home/Index` | Công khai | Trang chủ chọn vai trò (đăng nhập quản lý, nộp giao dịch, xem cổng minh bạch). |
| `Privacy` | Mọi | `/Home/Privacy` | Công khai | Trang chính sách riêng tư. |
| `Error` | Mọi | `/Home/Error` | Công khai | Trang lỗi; `UseExceptionHandler` chuyển về đây ngoài môi trường Development. |

## AccountController

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Login` | GET | `/Account/Login` | Công khai | Form đăng nhập quản lý (email, mật khẩu). Đã đăng nhập là `FinanceLead`/`Admin` thì chuyển sang `/Projects`. |
| `Login` | POST | `/Account/Login` | Công khai | Đăng nhập bằng `PasswordSignInAsync`; thành công thì về `returnUrl` cục bộ hoặc `/Projects`. |
| `Logout` | Mọi | `/Account/Logout` | Công khai | Đăng xuất rồi về trang chủ. Attribute route `Account/Logout`. |
| `Register` | GET | `/Account/Register?returnUrl=` | Công khai | Form đăng ký với radio chọn Trưởng tài chính / Thành viên / Nhà tài trợ. |
| `Register` | POST | `/Account/Register` | Công khai | Chỉ nhận `Role` thuộc `FinanceLead`/`Member`/`Sponsor` (giá trị khác bị từ chối, không tạo role mới); tạo tài khoản, đăng nhập luôn, chuyển về `ReturnUrl` (chỉ đường dẫn nội bộ, ví dụ `/Join/{token}`) nếu có, không thì `/Projects`, `/Expenses/Create` hoặc `/Account/SponsorWelcome` theo role. |
| `SponsorWelcome` | GET | `/Account/SponsorWelcome` | Đã đăng nhập | Giữ đường dẫn cũ: chuyển hướng sang `/Sponsor` (1w32). Sau đăng nhập, người dùng role `Sponsor` cũng được đưa tới `/Sponsor`. |
| `ChangePassword` | GET, POST | `/Account/ChangePassword` | Đã đăng nhập | Đổi mật khẩu (hiện tại, mới, nhập lại); bắt buộc với tài khoản `MustChangePassword`. |
| `MemberLogin` | GET | `/Account/MemberLogin` | Công khai | Form đăng nhập thành viên (số điện thoại hoặc email). Đã có role `Member` thì chuyển thẳng đến `returnUrl`. |
| `MemberLogin` | POST | `/Account/MemberLogin` | Công khai | Các bước identify / login / register / setpassword (xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#đăng-nhập-thành-viên-số-điện-thoại-hoặc-email--mật-khẩu)); lockout 5 lần sai; chỉ gán role `Member`. |
| `AddEmail` | GET, POST | `/Account/AddEmail` | Đã đăng nhập | Bổ sung email (hợp lệ, duy nhất); bắt buộc từ lần đăng nhập thứ 2 với tài khoản chưa có email. |

Không có action `ForgotPassword` dù tồn tại `Views/Account/ForgotPassword.cshtml` và link "Quên mật khẩu?" trên trang đăng nhập; URL đó trả 404.

## ProjectsController

Controller đặt `[Authorize]` ở cấp class. Danh sách và các trang xem dựa vào `IProjectAccessService` để chỉ trả dự án mà người dùng được mở.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | GET | `/Projects` | Đã đăng nhập | Bảng điều khiển tổ chức: các dự án người dùng được mở, tổng thu/chi, số giao dịch chờ. |
| `Details` | GET | `/Projects/Details/{id?}` | Đã đăng nhập, vai trò dự án từ Người xem trở lên (Thành viên nộp và Nhà tài trợ không vào được) | Tổng quan dự án, hàng chờ, lịch sử thao tác. Bỏ `id` thì dùng dự án đang làm việc (cookie `wigo_project`) hoặc dự án mặc định. |
| `Budget` | GET | `/Projects/Budget/{id?}` | Như `Details` | Ngân sách theo hạng mục và nguồn tài trợ. |
| `Report` | GET | `/Projects/Report/{id?}` | Như `Details` | Tab báo cáo: bản xem trước và nút xuất, công tắc watermark. |
| `Share` | GET | `/Projects/Share/{id?}` | Như `Details` | Tab chia sẻ: link và mã QR cổng công khai, link nộp chứng từ, bật/tắt, phân quyền truy cập. |
| `Create` | GET | `/Projects/Create` | `FinanceLead`, `Admin`, `SuperAdmin`; `[DenyDemo]` | Form tạo dự án (bản đầy đủ của hộp thoại). |
| `Create` | POST | `/Projects/Create` | `FinanceLead`, `Admin`, `SuperAdmin`; `[DenyDemo]` | Tạo dự án ở trạng thái "Chuẩn bị" và thêm người tạo làm Trưởng dự án. |
| `Edit` | GET | `/Projects/Edit/{id}` | Đã đăng nhập, Trưởng dự án | Form sửa tên, thời gian, ngưỡng duyệt. |
| `Edit` | POST | `/Projects/Edit/{id}` | Đã đăng nhập, Trưởng dự án | Lưu thay đổi dự án. |
| `Delete` | POST | `/Projects/Delete/{id}` | FinanceLead, Admin, + Trưởng dự án | Xóa dự án và dữ liệu phụ thuộc. |
| `AddCategory` | POST | `/Projects/AddCategory/{id}` | Đã đăng nhập, Trưởng dự án | Thêm hạng mục ngân sách (`name`, `total`, `color`). |
| `AddFundingSource` | POST | `/Projects/AddFundingSource/{id}` | Đã đăng nhập, Trưởng dự án | Thêm nguồn tài trợ (`name`, `amount`). |
| `RenameFundingSource` | POST | `/Projects/RenameFundingSource/{id}` | Đã đăng nhập, Trưởng dự án | Đổi tên nguồn tài trợ (`sourceId`, `name`): đổi `FundingSourceName` của mọi khoản chi của dự án mang tên cũ trong cùng lần lưu, ghi nhật ký `funding_renamed`; từ chối tên trống, quá 150 ký tự hoặc trùng nguồn khác của dự án. |
| `SetPublic` | POST | `/Projects/SetPublic/{id}` | Đã đăng nhập, Trưởng dự án | Bật/tắt cổng minh bạch (`enabled`). Có header `X-Requested-With: fetch` thì trả JSON `{ enabled }`. |
| `SetSubmissions` | POST | `/Projects/SetSubmissions/{id}` | Đã đăng nhập, Trưởng dự án | Mở/dừng nhận chứng từ (`open`). Cùng quy ước JSON như `SetPublic`. |
| `SetListedOnOrgPage` | POST | `/Projects/SetListedOnOrgPage/{id}?listed=` | Đã đăng nhập, Trưởng dự án (như `SetPublic`) | Bật/tắt hiện dự án trên `/org`; nhật ký `org_listed_on`/`org_listed_off`. |
| `RegeneratePublicLink` | POST | `/Projects/RegeneratePublicLink/{id}` | Đã đăng nhập, Trưởng dự án | Tạo mã link cổng mới; link cũ ngừng ngay (1w31). |
| `SetPortalSections` | POST | `/Projects/SetPortalSections/{id}` | Đã đăng nhập, Trưởng dự án | Lưu các mục hiện trên cổng (`shown[]`, khóa ở `Helpers/PortalSections.cs`). |
| `Redactions` | GET | `/Projects/{id}/Redactions?filter=` | Đã đăng nhập, Trưởng dự án / Người duyệt | Hàng chờ che chứng từ (1w31): đồng bộ mỗi file của khoản công khai thành một dòng `EvidenceRedaction`; lọc `pending`/`redacted`/`notneeded`/`notpublic`/`all`. |
| `RedactionEdit` | GET | `/Projects/Redactions/{rid}` | Như `Redactions` | Trình che: tải file gốc qua `Expenses/Evidence`, PDF tách trang bằng pdf.js (`wwwroot/lib/pdfjs`), kéo ô che (`wwwroot/js/wigo-redact.js`). |
| `RedactionImage` | GET | `/Projects/Redactions/{rid}/Image/{page}` | Như `Redactions` | Ảnh đã che đang dùng trên cổng (no-store). Dùng cho ảnh thu nhỏ + trình xem ảnh toàn site (`wwwroot/js/wigo-lightbox.js`, nạp từ `_WigoHead`; thẻ `<a data-viewer data-viewer-group>` hoặc `data-lightbox`) ở hàng chờ che, khối so sánh Bản gốc / Bản đã che ở trình che, và tab "Bản đã che" ở `Expenses/Details` (chỉ người có quyền duyệt, partial `_RedactionPreview`). |
| `RedactionSave` | POST | `/Projects/Redactions/{rid}/Save` | Như `Redactions` + antiforgery | Nhận ảnh từng trang (`pages`, `status` = `redacted`/`notneeded`); server giải mã lại bằng ImageSharp, xóa metadata, lưu JPEG ở `/uploads/redacted/`; trả JSON `{ ok, next }` (`next` = file chờ che kế tiếp, hết thì chính trình che của file vừa lưu để thấy ngay bản đã che). |
| `RedactionSuggest` | POST | `/Projects/Redactions/{rid}/Suggest` | Như `Redactions` + antiforgery + rate limit `redactai` (`RouterAi:RedactSuggestPerMinute`, mặc định 40/phút) | Gợi ý vùng che bằng AI cho MỘT trang (`page` JPEG/PNG ≤ 4 MB, ≤ 4000 px; `pageIndex`, `pageCount`): gửi cho model OCR mặc định (`RedactionSuggestService`, OpenRouter giữ `data_collection: deny`), trả `{ ok, error, regions[{x,y,w,h,kind,label}], model, costUsd }` tọa độ 0..1. Không lưu gì; ghi nhật ký `redaction_ai_suggest` ở trang đầu. |
| `RedactionNotPublic` / `RedactionReset` | POST | `/Projects/Redactions/{rid}/NotPublic`, `/Projects/Redactions/{rid}/Reset` | Như `Redactions` + antiforgery | Đánh dấu file không công khai / đưa về "Chờ che" (xóa ảnh đã che). |
| `RedactionBulkNotNeeded` | POST | `/Projects/{id}/Redactions/BulkNotNeeded` | Trưởng dự án / Người duyệt + antiforgery | Đánh dấu "Không cần che" hàng loạt (`rids[]` = các dòng đang Chờ che của dự án; id lạ bị bỏ qua). Server đọc file gốc và chạy cùng luồng `SaveRedactedAsync` từng dòng; dòng PDF bỏ qua (phải mở từng dòng). Toast tổng kết, chuyển về `Redactions?filter=pending`. |
| `ExportPdf` | GET | `/Projects/ExportPdf/{id}?watermark=` | Đã đăng nhập, có quyền với dự án | Xuất "Báo cáo tài chính & tác động" (PDF), watermark theo gói. |
| `ExportExcel` | GET | `/Projects/ExportExcel/{id}?watermark=` | Đã đăng nhập, có quyền với dự án | Xuất sổ Thu · Chi và hạng mục (Excel), watermark theo gói. |
| `SponsorReport` | GET | `/Projects/SponsorReport/{id}?sourceId=&watermark=` | Đã đăng nhập, vai trò dự án từ Người xem trở lên hoặc `sponsor` | Báo cáo riêng cho một nhà tài trợ (khoản chi từ nguồn đó), kèm logo, con dấu, chữ ký. | 1w32: nhà tài trợ (vai trò dự án `sponsor`) chỉ mở được `sourceId` thuộc nguồn mình đại diện (`SponsorSourceLinks`), nguồn khác trả 404; Trưởng dự án / Người xem giữ toàn quyền.
| `SaveBranding` | POST | `/Projects/SaveBranding/{id}?sourceId=` | Đã đăng nhập, Trưởng dự án | Lưu tên tổ chức, người ký, watermark, logo và con dấu (`OrganizationProfile`). |
| `AddMember` | POST | `/Projects/AddMember/{id}` | Đã đăng nhập, Trưởng dự án | Cấp quyền cho một email hoặc số điện thoại ĐÃ có tài khoản (`identifier`, `role`); chưa có tài khoản thì từ chối (dùng link mời). Xem quy tắc ở [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#cấp-quyền-thành-viên-addmember-changememberrole-removemember). |
| `ChangeMemberRole` | POST | `/Projects/ChangeMemberRole/{id}` | Đã đăng nhập, Trưởng dự án | Đổi vai trò một thành viên (`memberId`, `role`). |
| `RemoveMember` | POST | `/Projects/RemoveMember/{id}` | Đã đăng nhập, Trưởng dự án | Thu hồi quyền (`memberId`). |
| `DisableMember` | POST | `/Projects/DisableMember/{id}` | Đã đăng nhập, Trưởng dự án | Vô hiệu hóa thành viên (`memberId`, `reason` = `fraud\|left\|other`, `note`; `other` bắt buộc ghi chú). Không với chính mình / Trưởng dự án cuối. |
| `EnableMember` | POST | `/Projects/EnableMember/{id}` | Đã đăng nhập, Trưởng dự án | Mở lại thành viên bị vô hiệu hóa (`memberId`). |
| `CreateInvite` | POST | `/Projects/CreateInvite/{id}` | Đã đăng nhập, Trưởng dự án | Tạo link mời tham gia (`role`, `label`, `expiresOn`, `maxUses`). |
| `RevokeInvite` | POST | `/Projects/RevokeInvite/{id}` | Đã đăng nhập, Trưởng dự án | Thu hồi link mời (`inviteId`). |
| `ApproveJoin` | POST | `/Projects/ApproveJoin/{id}` | Đã đăng nhập, Trưởng dự án | Duyệt yêu cầu tham gia (`requestId`, `role`; vai trò phải được phép cho tài khoản). |
| `RejectJoin` | POST | `/Projects/RejectJoin/{id}` | Đã đăng nhập, Trưởng dự án | Từ chối yêu cầu tham gia (`requestId`, `reason` tùy chọn). |
| `ToggleArchive` | POST | `/Projects/ToggleArchive/{id}` | FinanceLead, Admin, + Trưởng dự án | Đóng sổ và lưu trữ, hoặc mở lại dự án (`returnTo=details` để quay về trang chi tiết). |

Khi không đủ quyền, các action trên đặt toast cảnh báo và chuyển về `/Projects` hoặc trang chi tiết của dự án thay vì trả 403 (riêng `SetPublic`/`SetSubmissions` gọi bằng `fetch` trả `Forbid`).

## JoinController (1w1 đợt D)

| Action | Method | Đường dẫn | Quyền | Việc làm |
|---|---|---|---|---|
| `Index` | GET | `/Join/{token}` | Công khai | Trang link mời: tên dự án + vai trò được mời (link còn hiệu lực), nút đăng nhập/đăng ký kèm `ReturnUrl`, hoặc trạng thái đã là thành viên / đang chờ / bị chặn / hết hạn / hết lượt / không dùng được. |
| `Submit` | POST | `/Join/{token}` | Đã đăng nhập + antiforgery | Gửi yêu cầu tham gia (`message` tùy chọn). Chờ Trưởng dự án duyệt ở `Projects/Share`. |

## ExpensesController

Controller đặt `[Authorize]` ở cấp class; các action bên dưới ghi đè bằng role hoặc `[AllowAnonymous]`.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | GET | `/Expenses?projectId=` | FinanceLead, Admin, + có quyền với dự án | Hàng chờ Thu · Chi của dự án. |
| `Details` | GET | `/Expenses/Details/{id}` | FinanceLead, Admin, + có quyền với dự án | Chi tiết giao dịch: chứng từ, cảnh báo, nhật ký truy vết, bảng quyết định. |
| `Decide` | POST | `/Expenses/Decide/{id}` | FinanceLead, Admin, + Người duyệt trở lên | Duyệt giao dịch (`decision` = `approve`, `more`, `reject`; `note` tùy chọn). Duyệt thì khoản tự công khai (`IsPublic = true`). |
| `SetPublic` | POST | `/Expenses/SetPublic/{id}` | FinanceLead, Admin, + Người duyệt trở lên | Ẩn / công khai lại một khoản đã ghi nhận trên cổng (`isPublic`), ghi nhật ký (1w31). |
| `Create` | GET | `/Expenses/Create?projectId=` | Công khai, kiểm tra Member | Form nộp giao dịch của thành viên; chỉ liệt kê và chấp nhận dự án mà người dùng có vai trò từ Thành viên nộp trở lên (không có thì trang "Bạn chưa thuộc dự án nào..."). `projectId` ngoài quyền bị bỏ qua. |
| `Create` | POST | `/Expenses/Create` | Công khai, kiểm tra Member | Nộp giao dịch kèm file (tối đa 60.000.000 byte mỗi request), rồi chuyển sang `Submitted`. |
| `Submitted` | GET | `/Expenses/Submitted?token=` | Công khai | Màn hình "đã gửi" định danh bằng mã theo dõi. Mã sai thì 404. |
| `MyExpenses` | GET | `/Expenses/MyExpenses?projectId=` | Công khai, kiểm tra Member | "Giao dịch của tôi": giao dịch của tài khoản hoặc của mã theo dõi lưu trong cookie, kèm mục "Đang nhập dở" (nháp của tài khoản, mọi dự án). |
| `Resubmit` | GET | `/Expenses/Resubmit/{id}` | Công khai, kiểm tra Member | Form nộp bổ sung chứng từ (mỗi file chọn Hóa đơn/Chuyển khoản); chỉ chủ giao dịch, người giữ mã theo dõi hoặc người quản lý có `CanApprove` ở dự án đó (hoặc `Admin`) mở được, nếu không 404. Giao dịch không ở "Cần bổ sung" thì chuyển về `MyExpenses` kèm thông báo. |
| `Resubmit` | POST | `/Expenses/Resubmit/{id}` | Công khai, kiểm tra Member | Gửi file bổ sung (`files`, `kinds`), giao dịch về "Chờ duyệt". Cùng điều kiện như GET. |
| `ExtractOcr` | POST | `/Expenses/ExtractOcr` | Đã đăng nhập, giới hạn tần suất | OCR một file (`file`), trả JSON kết quả hoặc `IsFallback`; ảnh đã đọc thành công trước đó trả từ bộ nhớ đệm. Chưa đăng nhập: 401; quá giới hạn: 429. |
| `ExtractOcrBatch` | POST | `/Expenses/ExtractOcrBatch` | Đã đăng nhập, giới hạn tần suất | OCR nhiều file (`files`), tối đa 20 file mỗi lần, trả `{ success, items }`; file có trong bộ nhớ đệm không gọi AI. Chưa đăng nhập: 401; quá giới hạn: 429. Kèm `preview_{i}` (ảnh JPEG trang 1 của PDF thứ i, tùy chọn); phản hồi thêm `checks[i]` = `{ kind, pOther, pEvidence, suspicious }` hoặc null (1w33). |
| `Create` | GET | `/Expenses/Create?projectId=&draftId=&type=&activity=&purpose=&payer=&fundingSource=` | Công khai, kiểm tra Member | `draftId` tùy chọn: mở lại nháp của chính người dùng (không phải của họ hoặc đã mất thì báo và mở form trống). Các tham số còn lại (nút "Nộp giao dịch tiếp theo") điền sẵn form; `type` chỉ nhận `chi`/`thu`, `fundingSource` phải thuộc dự án, giá trị lạ bị bỏ; bị bỏ qua khi có `draftId`. |
| `SaveDraft` | POST | `/Expenses/SaveDraft` | Member đã đăng nhập, antiforgery | Form `projectId`, `draftId?`, `formJson`, `files[]` + `slots[]` (`transfer`/`invoice`), `pruneFiles?` + `keep[]` (tên file nháp còn dùng; file nháp cũ không nằm trong `keep` bị xóa khi `pruneFiles=true`). Tạo hoặc cập nhật nháp, trả `{ success, draftId, updatedAt, added[] }`. Lỗi: 400 (quá 10 nháp, quá 60 MB, file không phải ảnh/PDF), 404 `gone` (nháp không còn), 409 (dự án dừng nhận chứng từ), 401. |
| `GetDraft` | GET | `/Expenses/GetDraft?id=` | Member, chỉ chủ nháp | Trả `{ draftId, projectId, form, files[] }`; người khác hoặc không có: 404. |
| `DraftFile` | GET | `/Expenses/DraftFile?draftId=&name=` | Member, chỉ chủ nháp | Ảnh nháp từ `App_Data/drafts` (`private, no-store`); `name` phải khớp một file trong nháp, không nhận đường dẫn. |
| `DeleteDraft` | POST | `/Expenses/DeleteDraft/{id}` | Member, chỉ chủ nháp, antiforgery | Xóa nháp và thư mục ảnh, về `MyExpenses`. |
| `Edit` | GET | `/Expenses/Edit/{id}` | FinanceLead, Admin | Form sửa giao dịch kiểu cũ. Không có liên kết nào dẫn tới. Danh sách dự án ở ô chọn chỉ gồm dự án mà người dùng được duyệt (Trưởng dự án / Người duyệt). |
| `Edit` | POST | `/Expenses/Edit/{id}` | FinanceLead, Admin | Lưu dự án, số tiền, tiền tệ, mô tả, trạng thái (qua `ExpenseService`). Phải được duyệt cả dự án hiện tại lẫn dự án chuyển tới. |
| `Delete` | POST | `/Expenses/Delete/{id}` | FinanceLead, Admin | Xóa một giao dịch (qua `ExpenseService`); file chứng từ không còn dòng nào tham chiếu bị xóa khỏi `wwwroot/uploads` (`Services/UploadCleanup`), file mẫu `/uploads/demo/` luôn giữ. Không có GET tương ứng dù có `Views/Expenses/Delete.cshtml`. |
| `Review` | GET | `/Expenses/Review/{id}` | FinanceLead, Admin | Chuyển hướng sang `Details`. |
| `Review` | POST | `/Expenses/Review/{id}` | FinanceLead, Admin | Đặt trạng thái kiểu cũ (`NewStatus`) qua `ExpenseService`. |

`Edit`, `Delete` và `Review` (POST) là nhóm action thế hệ cũ, đi qua `ExpenseService` và không nằm trong luồng giao diện hiện tại; xem [Giới hạn hiện tại](cau-hinh-trien-khai.md#giới-hạn-hiện-tại).

## PortalController

Cả controller đặt `[AllowAnonymous]`. Phần lớn action chỉ trả giao dịch "Đã ghi nhận" của dự án đang công khai.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | GET | `/Portal?token=` | Công khai | Có `token` thì chuyển sang trang theo dõi; không thì chuyển đến trang tổ chức. |
| `Project` | GET | `/p/{token}` | Công khai | Cổng minh bạch của dự án theo mã ngẫu nhiên 32 ký tự (`Project.PublicToken`, 1w31). Chỉ khoản "Đã ghi nhận" và đang công khai (`Expense.IsPublic`); dòng "N khoản đã ghi sổ không công khai" ghi số khoản ẩn và tổng tiền; các mục bật/tắt theo `PortalHiddenSections`. Cổng tắt: người ngoài thấy trang Offline, thành viên dự án đăng nhập thấy bản xem trước. Mã sai thì 404. Link cũ `/p/{id}`, `/Portal/{id}` trả 404. |
| `Expense` | GET | `/p/{token}/e/{id}` | Công khai | Chi tiết một khoản công khai của dự án đó (kèm bảng hóa đơn; không hiện mã số thuế, VAT % của món, lý do sửa số tiền). Ảnh chứng từ chỉ là bản đã che. |
| `EvidenceImage` | GET | `/p/{token}/e/{id}/img/{rid}/{page}` | Công khai | Một trang ảnh đã che (`EvidenceRedaction` trạng thái Đã che / Không cần che). Không bao giờ trả file gốc. |
| `Ask` | GET | `/p/{token}/ask?q=` | Công khai | Chatbot tra cứu, chỉ trên khoản công khai, trả JSON. Mục "Hỏi WIGO" bị ẩn thì 404. |
| `ExportPdf` | GET | `/p/{token}/pdf` | Công khai | PDF sao kê các khoản công khai, có dòng số khoản ẩn. Mục "Tải báo cáo PDF" bị ẩn thì 404. |
| `Organization` | GET | `/org/{slug?}`, `/Portal/Org/{slug?}?year=&sponsor=` | Công khai | Trang tổng hợp "Cổng minh bạch WIGO": chỉ các dự án bật cổng VÀ bật "Hiện trên trang tổng hợp" (`ListedOnOrgPage`, 1w42), lọc theo năm và nguồn tài trợ; năm, nguồn và tổng số chỉ tính trên các dự án này. Không có dự án nào được liệt kê thì hiện thông báo trống. `slug` bị bỏ qua (giữ để link cũ không hỏng). |

## PublicController

Controller đặt `[AllowAnonymous]`.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Portal` | GET | `/Public/Portal?token=`, `/track/{token}` | Công khai | Trang theo dõi giao dịch bằng mã theo dõi, lưu mã vào cookie `wigo_tracks`. Mã sai thì hiện form nhập mã kèm thông báo. Thiếu mã thì chuyển sang `Track`. |
| `Track` | GET | `/Public/Track` | Công khai | Form nhập mã theo dõi. |
| `Track` | POST | `/Public/Track` | Công khai | Chuyển sang `Portal` với mã đã nhập. |

## ReportsController

Controller đặt `[Authorize(Roles = "FinanceLead,Admin")]`. Nhóm này là bảng kê kiểu cũ, không có watermark.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | GET | `/Reports?projectId=` | FinanceLead, Admin (và có quyền với dự án) | Trang "Báo cáo & xuất đối soát" với nút tải Excel và PDF. |
| `ExportExcel` | GET | `/Reports/ExportExcel?projectId=&status=&type=` | FinanceLead, Admin (có quyền với dự án; thiếu `projectId` chỉ Admin) | Bảng kê Excel; `status` là `ExpenseStatus` (1 đến 4), `type` là `thu` hoặc `chi`. |
| `ExportPdf` | GET | `/Reports/ExportPdf?projectId=` | FinanceLead, Admin (có quyền với dự án; thiếu `projectId` chỉ Admin) | Sao kê PDF của dự án, gồm mọi trạng thái. |

## GuideController (1w39)

Controller đặt `[Authorize]`: mọi tài khoản đã đăng nhập. Tour nào chạy được do `wigo-tour.js` quyết định theo ngữ cảnh; mỗi trang mà tour mở vẫn tự kiểm quyền. Xem [kien-truc.md](kien-truc.md#wigo-tourjs-và-tour-hướng-dẫn-1w39).

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Index` | GET | `/Guide` | Đã đăng nhập | Trang "Hướng dẫn": thẻ tour theo vai trò, nút "Xem lại tour chào mừng". Layout theo vai trò: quản lý dùng `_DashboardLayout`, thành viên / nhà tài trợ dùng `_Layout` với `_MemberHeader` / `_SponsorHeader`. |
| `Context` | GET | `/Guide/Context` | Đã đăng nhập | JSON `{ systemRoles, welcomeTour, projects[{ id, name, role, expenseId, refundExpenseId, guestToken }] }`: ngữ cảnh để engine chọn dự án và id mẫu khi tour bắt đầu ở trang khác (tự mở lần đầu). Chỉ dự án người dùng có vai trò. |
| `Seen` | POST | `/Guide/Seen` | Đã đăng nhập + antiforgery | Đặt `AspNetUsers.TourSeenAt` = hiện tại nếu đang null; trả `{ ok: true }`. Gọi khi xong hoặc bỏ qua tour chào mừng. |

## UsersController

Controller đặt `[Authorize(Roles = "Admin,SuperAdmin")]`; quy tắc chi tiết (Admin không thao tác lên Admin/SuperAdmin, không tự thao tác, luôn còn một SuperAdmin) ở `UserAdminService`, xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#quản-lý-người-dùng-users). Mọi POST kiểm token chống CSRF.

| Action | Method | Route | Quyền | Tác dụng |
|---|---|---|---|---|
| `Index` | GET | `/Users?q=&page=` | Admin, SuperAdmin | Danh sách tài khoản (tìm, phân trang), form tạo tài khoản, 50 dòng nhật ký gần nhất. |
| `Create` | POST | `/Users/Create` | Admin, SuperAdmin | Tạo tài khoản với mật khẩu tạm do quản trị viên nhập; `MustChangePassword = true`. |
| `SetLocked` | POST | `/Users/SetLocked` | Admin, SuperAdmin | `id`, `locked`: khóa hoặc mở khóa. |
| `SetPassword` | POST | `/Users/SetPassword` | Admin, SuperAdmin | `id`, `password`: đặt mật khẩu tạm mới, `MustChangePassword = true`. |
| `ChangeRole` | POST | `/Users/ChangeRole` | Admin, SuperAdmin | `id`, `role`: đổi role hệ thống. |
| `DemoUnlock` | POST | `/Users/DemoUnlock` | SuperAdmin | `id` (trống = mọi tài khoản demo): gỡ khóa đăng nhập và xóa số lần sai (1w36). |
| `DemoResetLimits` | POST | `/Users/DemoResetLimits` | SuperAdmin | `id` (trống = tất cả): xóa bộ đếm dùng hôm nay và bộ đếm theo phút của tài khoản demo (1w36). |

## OcrLabController

Controller đặt `[Authorize(Roles = "Admin")]`; FinanceLead không được truy cập.

| Action | Method | Route | Quyền | Tác dụng |
|---|---|---|---|---|
| `Index` | GET | `/OcrLab` | Admin | Xem danh mục OCR, trạng thái khóa API và model mặc định. |
| `SetDefault` | POST | `/OcrLab/SetDefault` | Admin | `modelKey` thuộc danh mục: lưu mặc định DB; rỗng: xóa mặc định, dùng cấu hình cũ. Có kiểm tra anti-forgery. |

## NotificationsController

Controller đặt `[Authorize(Roles = "FinanceLead,Admin")]`.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Read` | POST | `/Notifications/Read?id=` | FinanceLead, Admin | Đánh dấu đã đọc một thông báo (có `id`) hoặc tất cả thông báo của các dự án người dùng được mở. Trả JSON `{ ok: true }`. |

## ChatController

Controller dùng `[ApiController]` với `[Route("api/[controller]")]` và `[Authorize(Roles = "FinanceLead,Admin")]`.

| Action | Method | URL | Truy cập | Mục đích |
|---|---|---|---|---|
| `Ask` | POST | `/api/Chat` | FinanceLead, Admin, + có quyền với dự án | Body JSON `{ message, imageBase64, projectId }`. Không có ảnh: trả lời bằng `LedgerQuery` (`reply`, `groups`, `suggestions`). Có ảnh: chuyển sang AI. Dự án mặc định là `projectId` trong body, rồi cookie `wigo_project`, rồi dự án mặc định. Không có quyền với dự án thì 403. |

## View và route không có action

- `Views/Projects/Reports.cshtml` và `Views/Expenses/Review.cshtml` không được action nào trả về trong luồng bình thường (`Review.cshtml` chỉ hiện khi POST `Review` có lỗi validation).
- `Views/Account/ForgotPassword.cshtml`, `Views/Expenses/Delete.cshtml`: không có action GET tương ứng.
## Bộ thử OCR — chỉ Admin

| Phương thức | Route | Chức năng |
|---|---|---|
| POST | `/OcrLab/QuickTest` | Thử một ảnh hoặc PDF với nhiều model; JSON, giới hạn `ocrlab`, tối đa 10 MB |
| GET | `/OcrLab/Samples` | Quản lý mẫu và 20 lần chạy gần đây |
| POST | `/OcrLab/AddSample` | Lưu ảnh riêng tư và đáp án đúng (số tiền, giảm giá, tạm tính, các dòng điều chỉnh loại + số tiền có dấu, ngày, nơi mua, số hóa đơn, ghi chú, vùng nhạy cảm `{ kind, x, y, w, h }` hoặc tích "không có thông tin nhạy cảm") |
| GET | `/OcrLab/EditSample/{id}` | Form sửa mẫu: cùng các trường với form thêm (điền sẵn từ DB, dùng chung partial `_SampleFields`), ảnh hiện tại có khung đỏ các vùng nhạy cảm đã lưu; không thấy mẫu thì về `/OcrLab/Samples` |
| POST | `/OcrLab/EditSample/{id}` | Lưu sửa nhãn, loại, đáp án, vùng nhạy cảm (kiểm tra như `AddSample`); ảnh mới tùy chọn, thay ảnh cũ (cùng kiểm loại/dung lượng, tối đa 10 MB). Kết quả các lần chạy cũ là bản chụp nên không đổi |
| POST | `/OcrLab/ImportStandardSet` | Nhập bộ mẫu chuẩn từ `OcrSamples/standard` (51 mẫu): mẫu mới thêm cùng ảnh; mẫu đã có theo `StandardKey` được cập nhật đáp án từ `answers.json` (giữ ảnh; file ảnh đã mất thì chép lại từ bộ mẫu chuẩn). Thông báo "Đã thêm X mẫu, cập nhật đáp án Y mẫu"; `answers.json` có mục hoặc vùng nhạy cảm không hợp lệ thì không nhập gì |
| POST | `/OcrLab/DeleteSample/{id}` | Xóa mẫu, ảnh và kết quả liên quan |
| GET | `/OcrLab/SampleImage/{id}` | Ảnh hoặc PDF mẫu riêng tư (đúng `Content-Type` đã lưu), `private, no-store`, `nosniff` |
| GET | `/OcrLab/ConfirmRun` | Ước tính theo `modelKeys`, `sampleIds`, `mode`; chưa gọi AI. Không chọn mẫu nào thì báo lỗi "Chọn ít nhất một mẫu." (không tự dùng toàn bộ mẫu) |
| POST | `/OcrLab/CreateRun` | Tính lại chi phí và tạo lần chạy sau xác nhận |
| GET | `/OcrLab/Run/{id}` | Tiến độ, bảng xếp hạng và chi tiết chấm điểm |
| POST | `/OcrLab/RunStep` | Chạy một cặp `runId`, `sampleId`, `modelKey`; JSON, giới hạn `ocrlab` |
| POST | `/OcrLab/StopRun/{id}` | Ngừng phát thêm bước; cuộc gọi đã gửi vẫn hoàn tất |
| POST | `/OcrLab/ResumeRun/{id}` | Tiếp tục lần chạy đã dừng |
| POST | `/OcrLab/RetryApiErrors/{id}` | Xóa các kết quả lỗi gọi API để chạy lại (lần chạy chuyển sang đã dừng; bấm Tiếp tục) |

Mọi POST kiểm token chống CSRF. Bảng xếp hạng dùng lại `POST /OcrLab/SetDefault`. Không chọn sẵn model hoặc chế độ; phải xem số lần gọi và chi phí trước khi xác nhận. Chạy qua trình duyệt, cần giữ trang mở; tải lại để lấy các bước chưa có kết quả.

## GuestController và link nộp ngắn hạn (1w1 đợt E)

| Route | Quyền | Ghi chú |
|---|---|---|
| `GET /g/{token}` | ẩn danh, kiểm token | Form nộp của người ngoài (dùng lại `Views/Expenses/Create.cshtml` ở chế độ guest). Link sai/thu hồi/hết hạn/hết lượt/dự án đóng: `Views/Guest/Closed`, không lộ tên dự án |
| `POST /g/{token}` | ẩn danh, antiforgery, rate limit `guest` | Nộp; kiểm giới hạn của link ở server |
| `POST /g/{token}/ocr` | ẩn danh, antiforgery, `ocr` + trần 20 file/giờ cho mỗi (link, IP) | Chỉ link còn hiệu lực (403 nếu không) Kèm `preview_{i}` (ảnh JPEG trang 1 của PDF thứ i, tùy chọn); phản hồi thêm `checks[i]` = `{ kind, pOther, pEvidence, suspicious }` hoặc null (1w33). |
| `POST /g/{token}/qr` | ẩn danh, antiforgery, `guest` | Đọc ảnh QR VietQR, trả JSON để điền sẵn |
| `GET /g/done/{trackingToken}` | mã theo dõi của giao dịch người ngoài | Trang thành công + link `track/{token}` |
| `POST /Projects/CreateSubmitLink/{id}`, `POST /Projects/RevokeSubmitLink/{id}` | `CanApprove` | Tạo/thu hồi; audit `submit_link_created` / `submit_link_revoked` |
| `GET /Projects/PrintSubmitLink/{id}?linkId=` | `CanApprove` | Trang in: dự án, nhãn, QR, URL, hạn |
| `GET /Expenses/RefundQr/{id}` | `CanApprove` của dự án | Ảnh QR tài khoản nhận hoàn (người ngoài hoặc thành viên ứng trước) |
| `POST /Expenses/ReadRefundQr` | thành viên đăng nhập, antiforgery, `ocr` | 1w30: đọc ảnh QR VietQR của thành viên ứng trước, JSON giống `/g/{token}/qr`, không lưu ảnh |
| `POST /Expenses/{id}/Refunds` | `CanApprove` | 1w30: ghi nhận một lần hoàn (`amount`, `paidOn`, `proof` bắt buộc, `note`); audit `refund_recorded` |
| `POST /Expenses/Refunds/{rid}/Delete` | `CanApprove` | 1w30: xóa một lần hoàn và file chứng từ; audit `refund_deleted` |
| `GET /Expenses/Refunds/{rid}/Proof` | `CanApprove` | 1w30: chứng từ chuyển khoản hoàn tiền |
| `GET /track/{token}/refunds/{rid}` | mã theo dõi của giao dịch | 1w30: người nộp xem chứng từ hoàn của chính giao dịch đó |
| `GET`/`POST /track/{token}/bo-sung` | mã theo dõi của giao dịch (POST có antiforgery, rate limit `guest`, tối đa 60 MB) | 1w25: người ngoài nộp bổ sung chứng từ khi giao dịch "Cần bổ sung"; không ở trạng thái đó thì quay về trang theo dõi kèm thông báo |
| `GET /Projects/{id}/Refunds?filter=open\|hold\|notready\|done\|all` | `CanApprove` | 1w30: hàng chờ hoàn tiền; tab "Hoàn tiền" có huy hiệu số khoản chờ hoàn / hoàn một phần |
| `POST /Expenses/RequestJoin` | thành viên đăng nhập | Từ link dài hạn: yêu cầu vào dự án với vai trò Thành viên nộp |

Link dài hạn vẫn là `/Expenses/Create?projectId=N`: người chưa thuộc dự án thấy `Views/Expenses/JoinOffer` (gửi yêu cầu, chờ duyệt, bị chặn, dự án đóng).

## SponsorController: khu nhà tài trợ, chỉ đọc (1w32)

Mọi action cần đăng nhập và `RoleAsync(User, projectId) == sponsor` (thành viên đang hoạt động; bị vô hiệu hóa hoặc không phải nhà tài trợ của dự án đó thì 403). Quản trị / người quản lý không vào được qua các route này.

| Action | Method | Route | Ghi chú |
|---|---|---|---|
| `Index` | GET | `/Sponsor` | Danh sách dự án đang tài trợ, kèm tên các nguồn được gắn; chỉ có một dự án thì chuyển thẳng vào trang tổng hợp. |
| `Dashboard` | GET | `/Sponsor/{projectId}?mine=` | Tổng toàn dự án (tiền vào / ra / số dư, cùng công thức `WigoUiService.MapProject`), phần của mình theo nguồn (đã góp / đã chi / còn lại), dòng tiền (tối đa 200 khoản mới nhất, lọc `mine=true` = chỉ khoản có `FundingSourceName` thuộc nguồn của mình), quyền lợi, khoản đã chuyển, câu hỏi, thông báo riêng. |
| `Contribute` | POST | `/Sponsor/{projectId}/Contributions` | multipart + antiforgery: `sourceId` (phải là nguồn của mình), `amount`, `transferDate`, `note`, `proofs` (bắt buộc, ≤ 5 file, ≤ 10 MB mỗi file). |
| `Ask` | POST | `/Sponsor/{projectId}/Questions` | antiforgery: `expenseId` (khoản đã ghi sổ của dự án), `question` (≤ 1000 ký tự). |
| `Evidence` | GET | `/Sponsor/{projectId}/Evidence/{redactionId}/{page}` | Chỉ ảnh đã che (`EvidenceRedactions.Status` = Redacted hoặc NotNeeded) của khoản đã ghi sổ thuộc dự án, bất kể cổng công khai bật hay không; không bao giờ file gốc. |
| `BenefitFile` | GET | `/Sponsor/{projectId}/BenefitFile/{benefitId}/{index}` | Minh chứng quyền lợi của nguồn mình đại diện. |
| `ContributionFile` | GET | `/Sponsor/{projectId}/ContributionFile/{contributionId}/{index}` | Chứng từ chuyển khoản do chính mình gửi. |

## SponsorAdminController: tab "Nhà tài trợ" (1w32)

`[Authorize(Roles = "FinanceLead,Admin")]` + `WigoRoles.CanApprove` trong từng action (riêng `SetSources` cần `CanManage`: Trưởng dự án / admin).

| Action | Method | Route | Ghi chú |
|---|---|---|---|
| `Index` | GET | `/Projects/{id}/Sponsors` | Gắn nhà tài trợ ↔ nguồn, hàng chờ khoản góp, câu hỏi, quyền lợi. Huy hiệu trên tab = khoản góp chờ + câu hỏi chưa trả lời. |
| `SetSources` | POST | `/Projects/{id}/Sponsors/Sources` | `memberId`, `sourceIds[]`, `returnTo=share`: thay toàn bộ nguồn của một thành viên `sponsor`; audit `sponsor_sources`. Dùng ở trang Chia sẻ và tab Nhà tài trợ. |
| `SaveBenefit` | POST | `/Projects/{id}/Sponsors/Benefits` | multipart: `benefitId?`, `sourceId`, `title`, `description`, `dueDate`, `status` (`planned`/`done`), `proofLink` (http/https), `isPublic`, `proofs`. |
| `RemoveBenefitProof` / `DeleteBenefit` | POST | `/Projects/{id}/Sponsors/Benefits/{benefitId}/Proofs/{index}/Remove`, `.../Delete` | Xóa file khỏi đĩa. |
| `BenefitFile` / `ContributionFile` | GET | `/Projects/{id}/Sponsors/Benefits/{benefitId}/File/{index}`, `/Projects/{id}/Sponsors/Contributions/{contributionId}/File/{index}` | Phục vụ file có kiểm quyền. |
| `ConfirmContribution` / `RejectContribution` | POST | `/Projects/{id}/Sponsors/Contributions/{contributionId}/Confirm`, `.../Reject` | Confirm cộng `FundingSources.Amount` đúng một lần; Reject bắt buộc `reason`. |
| `AnswerQuestion` | POST | `/Projects/{id}/Sponsors/Questions/{questionId}/Answer` | `answer` (≤ 2000 ký tự), chỉ trả lời một lần. |

Cổng công khai (1w32): `GET /p/{token}/b/{benefitId}/{index}` (`PortalController.BenefitFile`) phục vụ minh chứng của quyền lợi công khai khi cổng bật và mục `benefits` bật. `Projects/ApproveJoin` nhận thêm `sponsorSourceIds[]` để gắn nguồn ngay khi duyệt một yêu cầu vai trò Nhà tài trợ.

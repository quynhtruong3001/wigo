# Bàn giao dự án WIGO

Tài liệu bàn giao cho dev tiếp nhận và AI trợ lý của họ. **Cập nhật 20/12/2026.** Bản công khai này không chứa thông tin host, tài khoản, mật khẩu hay khóa API. Phần đó nằm ở file riêng **ngoài repo**: `HANDOFF-PRIVATE.md` (thư mục cha của repo, cạnh `CLAUDE.md` riêng). Chủ dự án sẽ gửi file đó và các bí mật cho bạn qua kênh riêng.

## 1. Đọc gì trước (dành cho AI và người)

Đọc theo thứ tự này, dừng khi đủ ngữ cảnh cho việc đang làm:

1. [../CLAUDE.md](../CLAUDE.md): quy tắc làm việc cho AI (lệnh, kiến trúc tóm tắt, quy tắc commit và deploy, cách bắt đầu / kết thúc phiên).
2. Mục "Bàn giao" đầu [PROGRESS.md](PROGRESS.md) và 2–3 mục cuối [SESSION-LOG.md](SESSION-LOG.md): đang ở đâu, việc kế tiếp.
3. [BACKLOG.md](BACKLOG.md) khi lập kế hoạch.
4. [tinh-nang-va-kich-ban-demo.md](tinh-nang-va-kich-ban-demo.md): toàn bộ tính năng và kịch bản demo từng bước, tài khoản demo.
5. Tài liệu kỹ thuật theo nhu cầu: [kien-truc.md](kien-truc.md), [co-so-du-lieu.md](co-so-du-lieu.md), [luong-nghiep-vu.md](luong-nghiep-vu.md), [route.md](route.md), [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md), [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md).
6. Kiến thức nền về AI / OCR: [notes/README.md](notes/README.md) (mục lục kho ghi chú).

Lưu ý cho AI:
- Repo **public**: không bao giờ commit mật khẩu, khóa API, chuỗi kết nối, `appsettings*.json` thật, dữ liệu cá nhân, hay chi tiết lỗ hổng chưa sửa.
- Có một `CLAUDE.md` **riêng tư ở thư mục cha** của repo (không nằm trong git) chứa ghi chú host và tài khoản. Nếu dev nhận bàn giao không có file đó thì dùng `HANDOFF-PRIVATE.md`; nếu cả hai đều không có, hỏi chủ dự án, đừng đoán.
- Cuối mỗi phiên: cập nhật "Bàn giao" trong `PROGRESS.md`, thêm mục `SESSION-LOG.md`, việc phát sinh ghi vào `BACKLOG.md` (quy định chi tiết ở `CLAUDE.md`).
- Text giao diện, comment và tài liệu viết bằng tiếng Việt.

## 2. Sản phẩm và nghiệp vụ

**WIGO** ("Rõ chữ tin, trọn chữ tín") là ứng dụng web quản lý **Thu · Chi** và chứng từ cho dự án cộng đồng, thiện nguyện. Thành viên (hoặc người ngoài nhóm qua link) nộp hóa đơn / biên nhận; người phụ trách duyệt có hỗ trợ cảnh báo; số liệu đã duyệt được công bố trên **Cổng minh bạch** công khai; nhà tài trợ có trang theo dõi riêng. Mục đích hiện tại: **dự án demo để đăng ký dự thi**, chưa có người dùng thật và chưa có dữ liệu thật (mọi dữ liệu nghiệp vụ trên production là dữ liệu demo).

**Vai trò hệ thống:** `SuperAdmin`, `Admin`, `FinanceLead` (Trưởng tài chính), `Member` (thành viên nộp), `Sponsor` (nhà tài trợ).
**Vai trò theo dự án:** `owner` (Trưởng dự án), `approver` (Người duyệt), `viewer` (Người xem), `submitter` (người nộp), `sponsor`. Phân quyền hai tầng, action mới phải kiểm cả hai tầng: xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md).

**Gói Free / Pro / Business** (`Helpers/WigoPlan.cs`, khóa cấu hình `Wigo:Plan`): hiện chỉ khác nhau ở watermark báo cáo (Free luôn có watermark; Pro/Business tắt được). Production đang là Free, một gói cho cả site. Hướng gói theo từng chủ thể chưa chốt (BACKLOG 1w18).

**Luồng chính** (chi tiết: [luong-nghiep-vu.md](luong-nghiep-vu.md)):
- Nộp giao dịch: thành viên đăng nhập bằng SĐT hoặc email + mật khẩu, hoặc người ngoài qua link mời / link nộp; mỗi giao dịch có nhiều hóa đơn / chuyển khoản; AI đọc sẵn các trường (OCR), người nộp kiểm lại. Có mã theo dõi `/track/{mã}` xem trạng thái không cần tài khoản.
- Duyệt: Chờ duyệt → Đã ghi nhận / Cần bổ sung / Đã từ chối; cảnh báo bất thường bằng luật (trùng, vượt ngân sách, chia nhỏ sát ngưỡng, khoản lớn…) và cảnh báo "có thể không phải chứng từ" bằng AI.
- Hoàn tiền cho người tự ứng trước bằng VietQR (nhiều lần).
- Cổng minh bạch `/p/{token}`: mặc định tắt, bật từng mục; ảnh chứng từ đi qua quy trình **che thông tin cá nhân** (có gợi ý vùng che bằng AI) trước khi công khai; chatbot tra cứu sổ trả lời bằng luật.
- Nhà tài trợ: `/Sponsor/{id}` (đã góp, đã chi, còn lại, quyền lợi truyền thông, hỏi đáp).
- Báo cáo PDF (QuestPDF) và Excel (EPPlus) cho dự án và từng nhà tài trợ.
- Trang `/Guide` và tour tương tác theo vai trò.

## 3. Hiện trạng

- Nhánh `master` và `dev` đang **trùng nhau** ở commit `0a3eb8c` (kiểm 20/12/2026). Push `master` = deploy production.
- Production chạy toàn bộ tính năng của `dev` (deploy lớn ngày 19/12/2026; database được xóa sạch, app tự migrate + nạp demo). Không còn tính năng nào "chỉ local" so với production; ghi chú "CHỈ LOCAL" cũ trong PROGRESS/BACKLOG là lịch sử, kiểm lại với mốc commit trước khi tin.
- Những gì chạy được: toàn bộ luồng ở mục 2, OCR hóa đơn (nhập tay nếu AI lỗi), phòng thử OCR `/OcrLab` (Admin) với 51 mẫu chuẩn, trình xem ảnh toàn site, tài khoản demo và dữ liệu demo.
- **Sự kiện 20/12/2026 (quan trọng khi gặp lỗi liên quan):**
  - Chủ dự án xóa site trên host rồi tạo lại **cùng tên**, deploy lại `master` bằng GitHub Actions (`workflow_dispatch`), rồi chạy `dotnet run -- reset-demo` trỏ vào database production: 4 dự án, 29 giao dịch, 49 ảnh chứng từ; tài khoản người dùng giữ nguyên.
  - Database còn nguyên vì database trên host tách riêng khỏi site. Xóa site làm mất `wwwroot/uploads` và `App_Data/ocr-lab` (ảnh mẫu OCR); ảnh demo được chép lại mỗi lần app khởi động (`DemoManifest`).
  - Commit `0a3eb8c`: nút **"Nhập bộ mẫu chuẩn"** ở `/OcrLab/Samples` giờ chép lại ảnh còn thiếu cho các mẫu chuẩn đã có trong database. Bấm nút này sau mỗi lần site mất `App_Data`. **Trạng thái trên production: cần kiểm tra** (chủ dự án đang thực hiện ngày 20/12).
  - Địa chỉ tạm của host có chứa tên tài khoản và **không đổi tên được**; muốn bỏ chỉ có cách gắn **domain riêng** (chưa làm, BACKLOG 1w5).
- **Có chủ đích hoãn:** đăng nhập Google (nút chỉ hiện thông báo, 1w3); SMS OTP (đăng nhập SĐT chưa có OTP, code gửi SMS có nhưng chưa gọi, 1w4); nhập bằng giọng nói đang ẩn ([kien-truc.md](kien-truc.md#wigo-voicejs)); xóa cột hóa đơn cũ trên `Expenses` (1w24).
- Site production: https://khoans1502-001-site1.ktempurl.com/

## 4. Kiến trúc và bản đồ code

Một project ASP.NET Core MVC `net9.0` (`Wigo.csproj`), SQL Server qua EF Core 9 + Identity, Razor thuần, không có bước build front end (Tailwind v4 chạy trong trình duyệt). Chi tiết: [kien-truc.md](kien-truc.md).

| Cần làm gì | Xem ở đâu |
|---|---|
| Luồng request, DI, service | `Program.cs`; `Services/WigoUiService` là service chính của mọi màn hình |
| Màn hình / route | `Controllers/`, `Views/`, [route.md](route.md) |
| View model | `ViewModels/WigoViewModels.cs` |
| Bảng, migration, seed | `Models/`, `Data/WigoDbContext`, `Migrations/`, `Data/DbInitializer.cs`, [co-so-du-lieu.md](co-so-du-lieu.md) |
| Cảnh báo bất thường, chatbot tra cứu | `Services/Rules/AnomalyRules`, `Services/Rules/LedgerQuery` (luật thuần, không DB, không AI) |
| AI (OCR, che ảnh, phân loại chứng từ) | `Services/RouterAiService`, `Services/OcrLabService`, `OcrSamples/standard`, `tools/ocr-samples/` |
| Dữ liệu demo và reset | `Services/Demo/*`, `DemoAssets/`, `tools/demo-seed/` |
| Phân quyền theo dự án | `Services/ProjectAccessService`, `WigoRoles` (trong `ViewModels/WigoViewModels.cs`) |
| Báo cáo | `Services/ReportExportService` (QuestPDF, EPPlus) |
| File tải lên | `Helpers/UploadedFiles.cs` (action có kiểm quyền; **không thêm `UseStaticFiles()`**) |
| Gói Free/Pro/Business | `Helpers/WigoPlan.cs` |
| JS form nộp / tour | `wwwroot/js/wigo-submit.js`, `wigo-tour.js`, `wigo-tours.js` |

**Hai thế hệ code song song:** nhóm `Wigo*` là code đang dùng; `ExpenseService`, `ProjectService`, `PublicPortalService`, `MemberOtpService` và các `Expense*`/`Project*ViewModel` là code cũ, phần lớn không còn caller. Sửa tính năng thì sửa nhóm `Wigo*`; kiểm tra caller trước khi đụng code cũ.

## 5. Chạy local

Cần .NET SDK 9 và một SQL Server bạn được tạo database (repo đã dùng SQL Server trong Docker, database `WigoDev`).

1. Tạo `appsettings.Development.json` (bị `.gitignore`) theo mẫu ở [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#chạy-trên-máy): chuỗi kết nối, khóa `RouterAi:*`, `Seed:LeadPassword`, tùy chọn `Seed:Demo` / `Seed:DemoPassword`.
2. `dotnet build` rồi `dotnet run --launch-profile https` → `https://localhost:7050`.
3. Migration: `dotnet ef migrations add <Ten>` (cần `dotnet tool install --global dotnet-ef`). Không cần `database update` tay.

> **Cảnh báo:** mỗi lần khởi động app đều **migrate + seed** vào database của chuỗi kết nối đang có hiệu lực. Kiểm tra chuỗi kết nối trước khi chạy app hoặc `dotnet ef`, đặc biệt nếu máy bạn có sẵn cấu hình trỏ vào production.

Không có `Seed:LeadPassword` thì app không tạo tài khoản SuperAdmin `lead@wigo.vn`. Chưa có test tự động và chưa có linter: kiểm tra bằng build + chạy app.

## 6. Triển khai và hosting

- Host: **MyASP.NET**, gói trial (ASP.NET + SQL Server). Chi tiết tài khoản, server, database: xem file riêng.
- Push lên `master` **tự deploy** bằng GitHub Actions (`.github/workflows/deploy.yml`): checkout → dotnet 9 → ghi `appsettings.Production.json` từ secret → `dotnet publish` với profile `MyASP` (Web Deploy). Commit chỉ sửa `docs/**`, `*.md`, `.claude/**`, `tools/**` **không** kích hoạt deploy (`paths-ignore`). Có thể chạy tay bằng `workflow_dispatch`.
- Repo có 2 secret: mật khẩu Web Deploy (`MYASP_PASSWORD`) và nội dung cấu hình production (`APPSETTINGS_PRODUCTION`). **Quy tắc:** mỗi khi sửa cấu hình production phải cập nhật secret `APPSETTINGS_PRODUCTION`, nếu không lần deploy sau sẽ ghi đè bằng cấu hình cũ.
- Hỏi chủ dự án trước khi push code lên `master` (nó là deploy thật). Build được (`dotnet build`) trước khi push.
- Production tự migrate khi khởi động. Thư mục `wwwroot/uploads` (ảnh chứng từ do người dùng tải lên) và `App_Data/ocr-lab` (ảnh mẫu OCR) nằm trên **ổ đĩa của site**, không trong database và không có sao lưu tự động; xóa / tạo lại site là mất.
- Xử lý sự cố, giới hạn: [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#xử-lý-sự-cố).

## 7. AI provider

- Giao thức: API kiểu OpenAI `chat/completions`, một lớp `RouterAiService`, cấu hình ở nhóm khóa `RouterAi:*` ([cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#khóa-cấu-hình)). Cấu trúc: nhóm chung (`BaseUrl`, `ApiKey`, `VisionModel`, `ChatModel`, `JsonMode`), `Providers:{google|openrouter}` (mỗi nhà cung cấp có `BaseUrl`, `ApiKey`, `JsonMode`), `OcrModels` (danh sách model cho phòng thử và cho chọn mặc định, kèm đơn giá), cùng các khóa giới hạn / tùy chọn (`OcrPerMinute`, `RedactSuggestPerMinute`, `PdfInput`, `DataCollection`, `Zdr`, `DocumentCheck:Enabled`, `TimeoutSeconds`).
- **Lựa chọn hiện tại (chủ dự án chốt 19/12/2026):** `openai/gpt-6-luna` qua OpenRouter cho mọi lời gọi chung (`VisionModel`, `ChatModel`). Model OCR mặc định cho luồng nộp chứng từ nằm **trong database** (bảng `AppSettings`, khóa `Ocr:DefaultModel`), chọn ở `/OcrLab`; sau mỗi lần reset database phải chọn lại `gpt-6-luna`.
- Danh sách model so sánh: Gemini 3.8 Flash và Gemini 3.5 Flash Lite (gọi thẳng Google), Qwen3.8 Flash, Claude Haiku 5.5, GPT-6 Luna, DeepSeek V4.1 Flash (qua OpenRouter). Giá và lý do chọn: [notes/so-sanh-model-ocr.md](notes/so-sanh-model-ocr.md). Gemini 3.7 đã ngừng; giá Gemini 3.8 tăng gấp đôi từ 01/01/2027.
- Phân loại "có phải chứng từ không": model `typesafe/jev-1.16` qua OpenRouter Decisions API ([notes/jev-phan-loai-chung-tu.md](notes/jev-phan-loai-chung-tu.md)). Thiếu khóa OpenRouter thì bước này bị bỏ qua lặng lẽ.
- **Khóa trống / lỗi → OCR rơi về nhập tay**, app vẫn chạy.
- **Phòng thử OCR `/OcrLab`** (chỉ Admin): so sánh model trên bộ 51 mẫu chuẩn (`OcrSamples/standard`), chấm điểm, ước tính chi phí, có trần `OcrLab:MaxCostPerRunUsd` (0,50 USD mỗi lần chạy). Ước tính chạy 51 mẫu × 4 model: 0,17–0,47 USD. Ảnh mẫu chứa dữ liệu cá nhân nằm ở `App_Data/ocr-lab/`, không public. Việc kế tiếp của phòng thử: chấm "Gợi ý che" (BACKLOG 1w43).
- **Lưu và phân tích các lần chạy `/OcrLab`:** kết quả hai lần chạy 20/12/2026 và nhận định ở [notes/ket-qua-chay-ocr-2026-12-20.md](notes/ket-qua-chay-ocr-2026-12-20.md); sau mỗi lần chạy lớn xuất CSV và sinh báo cáo bằng `tools/ocr-runs/` (hướng dẫn ở `tools/ocr-runs/README.md`).
- **Quyền riêng tư:** ảnh chứng từ được gửi cho bên thứ ba. Đọc [notes/quyen-rieng-tu-ai-ocr.md](notes/quyen-rieng-tu-ai-ocr.md). Trước khi dùng dữ liệu thật cần: khóa Gemini của project có billing, kiểm tra endpoint OpenRouter với `data_collection=deny`, hồ sơ chuyển dữ liệu ra nước ngoài (BACKLOG 1w13).
- Khóa nằm trong cấu hình (secret), không trong repo. Ai giữ tài khoản AI nào: xem mục 10 và file riêng.

## 8. Demo

- Cấu hình: `Seed:Demo=true` → khi database chưa có dự án nào, app tự nạp bộ demo lúc khởi động. `Seed:DemoPassword` = mật khẩu chung của 8 tài khoản demo (phải khác `Seed:LeadPassword`). Khi cả hai bật, hộp "Tài khoản demo" ở trang chủ và trang đăng nhập hiện mật khẩu chung và danh sách tài khoản (không bao giờ hiện `lead@wigo.vn`).
- **Reset demo thủ công:** `dotnet run -- reset-demo` (trong thư mục project). Lệnh **xóa mọi dữ liệu nghiệp vụ** (dự án, giao dịch, ảnh…) rồi nạp lại bộ demo, rồi thoát (không chạy web). Giữ lại tài khoản người dùng. Có bước xác nhận: phải gõ đúng **tên database** đang trỏ tới; chạy trong một transaction, lỗi thì hoàn tác. Nó dùng database của chuỗi kết nối đang có hiệu lực, nên chạy cho production cần cấu hình production trên máy bạn; cân nhắc kỹ. Chi tiết: [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#lệnh-reset-demo).
- Bộ demo: 4 dự án (Giáng sinh ấm áp 2026, Đông ấm vùng cao, Sách cho em đợt 3, Trung thu cho em 2026), 29 giao dịch, 49 ảnh chứng từ tự vẽ (`DemoAssets/`, tạo lại bằng `tools/demo-seed/make_demo_assets.py`).
- Tài khoản demo (mật khẩu: giá trị `Seed:DemoPassword`):

| Tài khoản | Vai trò |
|---|---|
| `chu.du-an@demo.wigo.vn` | Trưởng dự án cả 4 dự án |
| `nguoi.duyet@demo.wigo.vn` | Người duyệt |
| `nguoi.xem@demo.wigo.vn` | Người xem |
| `thanh.vien@demo.wigo.vn` / `0901000001` | Thành viên nộp |
| `0901000002`, `0901000003`, `0901000004` | Thành viên nộp (đăng nhập bằng SĐT) |
| `tai.tro@demo.wigo.vn` | Nhà tài trợ |
| `lead@wigo.vn` | SuperAdmin, không phải tài khoản demo (mật khẩu `Seed:LeadPassword`) |

- Link demo không cần đăng nhập: cổng minh bạch `/p/c0ffee00c0ffee00c0ffee00c0ffee01` (… `02`, `03`, `04` cho các dự án còn lại); theo dõi giao dịch `/track/tk_DEMO0001`, `/track/tk_DEMOGUEST0001`; link mời `/Join/demo-moi-tinh-nguyen`, `/Join/demo-moi-nha-tai-tro`, `/Join/demo-moi-dong-am`; link nộp người ngoài `/g/demo-nop-ho-tro`. Ghép với địa chỉ site ở mục 3.
- Kịch bản từng bước cho từng tính năng và danh sách giao dịch đáng dùng: [tinh-nang-va-kich-ban-demo.md](tinh-nang-va-kich-ban-demo.md).
- Sau reset hoặc khi site mất `App_Data`: vào `/OcrLab/Samples` bấm "Nhập bộ mẫu chuẩn" và chọn lại model OCR mặc định.

## 9. Việc còn dở và rủi ro

Việc tiếp (đầy đủ ở [BACKLOG.md](BACKLOG.md); số mục là mã `1wNN`):
- **1w43** phòng thử OCR: chấm "Gợi ý che".
- **1w13** quyền riêng tư AI (ngoài code), **1w33** thêm khóa OpenRouter nếu thiếu: làm **trước khi dùng dữ liệu thật**.
- **1w18** chốt hướng gói Free/Pro/Business theo từng chủ thể (chưa quyết).
- **1w5** domain riêng + SSL; **1w3** đăng nhập Google; **1w4** SMS OTP (hai việc sau đã hoãn).
- **1w14** dọn nhỏ khi chạy local; **1w24** xóa cột hóa đơn cũ; **1w25–1w28** việc lẻ và giới hạn chờ quyết của form nhiều hóa đơn.
- Chạy 51 mẫu × 4 model của phòng thử OCR khi chủ dự án bảo (chia 2 lần vì trần 0,50 USD).

Rủi ro:
- **Trial hết hạn khoảng 12/02/2027** (xem ngày chính xác trong Control Panel). Từ cuối 01/2027 phải nâng cấp hoặc chuyển host, sao lưu database và `wwwroot/uploads`.
- **Ảnh tải lên và `App_Data/ocr-lab` không được sao lưu**; xóa site là mất (đã xảy ra 20/12).
- Production đang dùng dữ liệu demo; trước khi nhận dữ liệu thật phải hoàn tất 1w13 và rà lại các mục bảo mật trong file riêng.
- Địa chỉ site tạm lộ tên tài khoản host; chỉ domain riêng mới ẩn được.
- Giá model AI đổi thường xuyên (Gemini 3.8 tăng giá 01/01/2027); tra lại giá bằng công cụ trước khi chọn model.
- Chưa có test tự động; code cũ song song với code mới (xem mục 4).
- Mật khẩu demo và hộp "Tài khoản demo" công khai: chỉ phù hợp khi site chỉ chứa dữ liệu demo.

## 10. Bàn giao tài khoản

Chủ dự án **chưa quyết** dev tiếp nhận sẽ nhận lại tài khoản của chủ hay dùng tài khoản riêng. Hai đường, chọn một:

| Thứ cần bàn giao | Ai đang giữ | Ghi chú |
|---|---|---|
| Repo GitHub (nhánh `master`, `dev`) | Chủ dự án (tổ chức / tài khoản đứng tên repo) | Cần quyền ghi; secret Actions cần quyền admin repo |
| Secret Actions (mật khẩu Web Deploy, cấu hình production) | Chủ dự án | Tên secret ở mục 6; giá trị gửi riêng |
| Tài khoản host (MyASP.NET) + Control Panel | Chủ dự án | Có bật 2FA; trial hết hạn ~12/02/2027 |
| Database production (MSSQL trên host) | Chủ dự án | Sao lưu trước khi đổi gì |
| Khóa AI: Google AI Studio, OpenRouter | Chủ dự án | Nên đặt hạn mức chi tiêu |
| Tài khoản `lead@wigo.vn` (SuperAdmin) | Chủ dự án | Mật khẩu = `Seed:LeadPassword` |
| Domain (chưa có) | — | Quyết định khi gắn domain riêng |

**Đường A — tiếp quản tài khoản của chủ:** chủ chuyển quyền / mật khẩu / 2FA; dev đổi mật khẩu và khóa ngay sau khi nhận, cập nhật secret `APPSETTINGS_PRODUCTION` nếu đổi khóa. Nhanh, không đổi gì trên site; rủi ro là dùng chung danh tính của chủ.

**Đường B — chuyển sang tài khoản của dev:**
1. Fork hoặc chuyển repo sang tài khoản của dev; tạo lại 2 secret.
2. Tạo host mới (hoặc chuyển nhượng), sao lưu database cũ (`bacpac`) và `wwwroot/uploads`, khôi phục lên host mới; sửa `.github/workflows/deploy.yml` / publish profile `Properties/PublishProfiles/MyASP.pubxml` nếu đổi nhà cung cấp.
3. Tạo khóa AI mới (Google, OpenRouter), điền vào cấu hình production và secret.
4. Gắn domain nếu có và cập nhật redirect URI nếu sau này làm đăng nhập Google.
5. Thu hồi khóa AI cũ, đổi mật khẩu database và Web Deploy cũ, chạy lại workflow, chạy "Nhập bộ mẫu chuẩn" và `reset-demo` nếu cần.

Danh sách chi tiết theo từng đường nằm ở `HANDOFF-PRIVATE.md`.

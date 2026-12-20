# WIGO — Wigo-backend

WIGO ("Rõ chữ tin, trọn chữ tín") là ứng dụng web quản lý **Thu · Chi** và chứng từ cho các dự án cộng đồng, thiện nguyện. Thành viên nộp hóa đơn hoặc biên nhận, người phụ trách duyệt, và số liệu đã duyệt được công bố qua một **Cổng minh bạch** công khai. Đây là phần ASP.NET Core MVC: controller, view Razor và truy cập dữ liệu nằm chung một project.

## Tính năng chính

- **Nộp giao dịch**: thành viên đăng nhập bằng số điện thoại, tải ảnh chứng từ (có thể để AI đọc sẵn các trường, hoặc nhập bằng giọng nói), và nhận một mã theo dõi riêng để xem trạng thái mà không cần tài khoản.
- **Duyệt**: người duyệt xem chứng từ và cảnh báo, rồi ghi nhận, yêu cầu bổ sung hoặc từ chối. Giao dịch có trạng thái "Chờ duyệt", "Cần bổ sung", "Đã ghi nhận", "Đã từ chối".
- **Cảnh báo bất thường bằng luật** (không dùng AI): trùng giao dịch, vượt ngân sách hạng mục, chia nhỏ sát ngưỡng duyệt, khoản lớn bất thường và vài luật khác, kèm chuông thông báo cho người duyệt.
- **Quản lý dự án**: ngân sách theo hạng mục, nguồn tài trợ, đóng sổ và lưu trữ, phân quyền theo dự án (Trưởng dự án, Người duyệt, Người xem), nhật ký thao tác.
- **Cổng minh bạch công khai**: số liệu và chứng từ của các giao dịch đã ghi nhận, kèm chatbot tra cứu sổ trả lời bằng luật.
- **Thành viên và nhà tài trợ**: thành viên dự án có 5 vai trò, tham gia qua link mời có duyệt, nộp qua link dài hạn hoặc link ngắn hạn cho người ngoài (không cần tài khoản); đăng ký công khai chỉ nhận Trưởng tài chính / Thành viên / Nhà tài trợ, Admin tạo và quản lý tài khoản ở `/Users`. Nhà tài trợ có trang riêng theo dõi khoản góp và chứng từ đã che; thành viên ứng tiền được hoàn bằng VietQR.
- **Che thông tin nhạy cảm**: cổng công khai mặc định tắt, mỗi khoản công khai có hàng chờ che ảnh/PDF (gợi ý bằng AI, người duyệt xác nhận).
- **Phòng thử OCR** (`/OcrLab`, chỉ Admin): so sánh model đọc chứng từ trên 51 mẫu chuẩn; hướng dẫn theo vai trò ở `/Guide`.
- **Báo cáo**: PDF và Excel cho dự án, báo cáo riêng cho từng nhà tài trợ (logo, con dấu, chữ ký), có watermark tùy theo gói.

## Công nghệ

| Thành phần | Chi tiết |
|---|---|
| Nền tảng | ASP.NET Core MVC, `net9.0`, Razor |
| Dữ liệu | SQL Server, Entity Framework Core 9, migration chạy khi khởi động |
| Tài khoản | ASP.NET Core Identity (cookie) |
| Báo cáo | EPPlus 8 (Excel), QuestPDF (PDF) |
| Giao diện | Tailwind CSS v4 bản chạy trong trình duyệt, Lucide, `qrcode-generator`, `wigo-voice.js`, `wigo-ledger.js` |
| AI | API kiểu OpenAI `chat/completions` (OCR chứng từ và hỏi đáp có ảnh) |
| Deploy | GitHub Actions, Web Deploy |

## Chạy nhanh

Cần .NET SDK 9 và một SQL Server mà bạn được tạo database.

1. Tạo `appsettings.Development.json` (file bị `.gitignore`) với chuỗi kết nối `ConnectionStrings:DefaultConnection`. Mẫu đầy đủ ở [docs/cau-hinh-trien-khai.md](docs/cau-hinh-trien-khai.md#chạy-trên-máy).
2. Chạy:

   ```bash
   dotnet run --launch-profile https
   ```

3. Mở `https://localhost:7050`.

Khi khởi động, ứng dụng tự áp dụng migration và nạp dữ liệu demo nếu database chưa có hạng mục ngân sách nào. Hãy kiểm tra chuỗi kết nối trỏ đúng database trước khi chạy. Tài khoản quản trị đầu tiên `lead@wigo.vn` chỉ được tạo khi cấu hình có `Seed:LeadPassword`; đặt `Seed:Demo=true` (và `Seed:DemoPassword`) để nạp 4 dự án demo cùng 8 tài khoản demo. Làm lại demo: `dotnet run -- reset-demo`.

## Cấu trúc thư mục

```text
Controllers/     Nhận request, kiểm tra quyền, chọn view
Services/        Logic nghiệp vụ; WigoUiService là service chính
  Rules/         AnomalyRules (cảnh báo), LedgerQuery (chatbot tra cứu)
  Sms/           Gửi SMS (chưa dùng trong đăng nhập)
Data/            WigoDbContext, DbInitializer (migrate và seed), Sql/ (script mẫu chạy tay)
Migrations/      Migration EF Core
Models/          Entity, enum
ViewModels/      DTO cho view (WigoViewModels.cs là nhóm đang dùng)
Helpers/         Định dạng tiền và giờ, gói Free/Pro/Business, cookie, toast
ViewComponents/  Sidebar, chuông thông báo
Views/           Razor (layout, trang quản lý, trang công khai)
wwwroot/         js (wigo-voice.js, wigo-ledger.js), lib (Tailwind, Lucide, QR), brand
Properties/      launchSettings.json, publish profile
.github/         Workflow deploy
docs/            Tài liệu kỹ thuật
```

## Tài liệu

| File | Nội dung |
|---|---|
| [docs/kien-truc.md](docs/kien-truc.md) | Các lớp, luồng request, service trong DI, front end, tích hợp AI, sơ đồ thành phần |
| [docs/co-so-du-lieu.md](docs/co-so-du-lieu.md) | Sơ đồ ER, từng bảng và cột, enum, migration, seed |
| [docs/luong-nghiep-vu.md](docs/luong-nghiep-vu.md) | Nộp, duyệt, nộp bổ sung, vòng đời dự án, luật cảnh báo, chatbot, báo cáo theo gói |
| [docs/route.md](docs/route.md) | Mọi action: method, URL, quyền truy cập, mục đích |
| [docs/xac-thuc-phan-quyen.md](docs/xac-thuc-phan-quyen.md) | Identity, đăng nhập quản lý và số điện thoại, ma trận quyền, mã theo dõi, cookie |
| [docs/cau-hinh-trien-khai.md](docs/cau-hinh-trien-khai.md) | Khóa cấu hình, chạy trên máy, migration, GitHub Actions, xử lý sự cố, giới hạn hiện tại |
| [docs/HANDOFF.md](docs/HANDOFF.md) | Bàn giao cho dev mới và AI: sản phẩm, hiện trạng, hosting, AI provider, demo, rủi ro, bàn giao tài khoản |

## Lưu ý

- Cấu hình thật (`appsettings.json`, `appsettings.Production.json`) không nằm trong repo; production lấy từ secret của GitHub Actions. Không commit khóa API hay chuỗi kết nối.
- Repo chưa có test tự động. Một số phần của code (đăng nhập OTP, cổng công khai cũ, sửa giao dịch kiểu cũ) được giữ lại nhưng chưa dùng; xem [Giới hạn hiện tại](docs/cau-hinh-trien-khai.md#giới-hạn-hiện-tại).

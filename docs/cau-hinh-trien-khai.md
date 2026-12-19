# Cấu hình và triển khai

Dành cho người chạy thử trên máy và người triển khai. Kiến trúc xem [kien-truc.md](kien-truc.md), cơ sở dữ liệu xem [co-so-du-lieu.md](co-so-du-lieu.md).

## Khóa cấu hình

Mọi khóa được đọc qua `IConfiguration` (file `appsettings*.json`, biến môi trường, user-secrets). Bảng dưới liệt kê các khóa mà code thực sự đọc; "mặc định" là giá trị code dùng khi khóa vắng hoặc trống.

`.gitignore` bỏ qua `appsettings.json`, `appsettings.Development.json` và `appsettings.Production.json`, nên repo không chứa file cấu hình nào. Bạn phải tự tạo (xem [Chạy trên máy](#chạy-trên-máy)).

| Khóa | Đọc ở | Mặc định | Tác dụng |
|---|---|---|---|
| `ConnectionStrings:DefaultConnection` | `Program.cs` | Không có | Chuỗi kết nối SQL Server. Bắt buộc: thiếu thì không kết nối được database, và vì ứng dụng migrate lúc khởi động nên sẽ lỗi ngay lúc chạy. |
| `Wigo:Plan` | `Program.cs` → `WigoPlan.Configure` | `Free` | `Free`, `Pro` hoặc `Business` (không phân biệt hoa thường, giá trị khác là `Free`). Quyết định watermark báo cáo, xem [luong-nghiep-vu.md](luong-nghiep-vu.md#báo-cáo-và-watermark-theo-gói). Đọc một lần lúc khởi động; đổi giá trị cần khởi động lại. |
| `Wigo:ForceHttps` | `Program.cs` | `true` ở Development, `false` ở môi trường khác | Bật `UseHttpsRedirection`; ngoài Development bật thêm `UseHsts`. Comment trong code: để mặc định tắt vì host chưa có SSL, bật khi đã có chứng chỉ. |
| `Wigo:Organization` | `Program.cs` | `WIGO` | Tên tổ chức khai báo cho giấy phép EPPlus phi thương mại. Chỉ dùng khi `EPPlus:ExcelPackage:License` trống. |
| `EPPlus:ExcelPackage:License` | `Program.cs` | Trống | Trống: code chọn giấy phép phi thương mại (`SetNonCommercialOrganization`) để EPPlus 8 chịu tạo file Excel. Có giá trị: code không đặt giấy phép nào, để thư viện tự xử lý giá trị này. Chọn đúng loại giấy phép cho tổ chức của bạn. |
| `RouterAi:BaseUrl` | `RouterAiService`, `OcrModelCatalog` | `https://generativelanguage.googleapis.com/v1beta/openai` | Gốc URL API kiểu OpenAI của cấu hình cũ; gọi `{BaseUrl}/chat/completions` cho chat và OCR khi dùng legacy. Giá trị trống được coi như chưa đặt. |
| `RouterAi:ApiKey` | `RouterAiService`, `OcrModelCatalog` | Trống | Khóa API cấu hình cũ. Trống hoặc bằng `YOUR_ROUTER_AI_API_KEY` thì OCR legacy nhập thủ công, hỏi đáp có ảnh trả tóm tắt số liệu. Bỏ dấu nháy và tiền tố `Bearer ` nếu có. |
| `RouterAi:VisionModel` | `RouterAiService`, `OcrModelCatalog` | `gemini-3.8-flash` | Model OCR legacy và hỏi đáp có ảnh; mặc định OCR trong DB không đổi model chat. |
| `RouterAi:ChatModel` | `RouterAiService` | `gemini-3.8-flash` | Model cho hỏi đáp không ảnh trong `AskWigoAsync`. Hiện không có đường gọi nào dùng nhánh này (câu hỏi chữ do `LedgerQuery` trả lời), nên khóa chưa có tác dụng. |
| `RouterAi:TimeoutSeconds` | `Program.cs` | `60` | Thời gian chờ tối đa cho mỗi lệnh gọi AI (HttpClient tên `RouterAi`). Quá hạn thì OCR chuyển sang nhập thủ công và ghi cảnh báo vào log. |
| `RouterAi:JsonMode` | `RouterAiService` | `true` | Thêm `response_format: json_object` vào yêu cầu OCR. Đặt `false` nếu nhà cung cấp không hỗ trợ tham số này. |
| `RouterAi:OcrPerMinute` | `Program.cs` | `10` | Số lần gọi `ExtractOcr` / `ExtractOcrBatch` tối đa mỗi phút cho mỗi tài khoản (cửa sổ cố định 1 phút); vượt quá trả HTTP 429. |
| `RouterAi:RedactSuggestPerMinute` | `Program.cs` | `40` | Số lần gọi `RedactionSuggest` (gợi ý vùng che bằng AI, mỗi trang một lần) tối đa mỗi phút cho mỗi tài khoản (1w31). |
| `RouterAi:DocumentCheck:Enabled` | `DocumentCheckService` | `true` | Bật kiểm tra "có phải chứng từ" khi đọc OCR ở form nộp (1w33). Cần nhà cung cấp có khóa; thiếu thì bỏ qua lặng lẽ. |
| `RouterAi:DocumentCheck:Model` / `:Provider` | `DocumentCheckService` | `typesafe/jev-1.16` / `openrouter` | Model "decisions" và tên nhà cung cấp trong `RouterAi:Providers` (gọi `{BaseUrl}/decisions`, luôn gửi `provider: { zdr: true, data_collection: "deny" }`). |
| `RouterAi:DocumentCheck:OtherThreshold` / `:EvidenceThreshold` | `DocumentCheckService` | `0.5` / `0.2` | Cảnh báo khi loại là `other`, hoặc xác suất "ảnh khác" ≥ ngưỡng 1, hoặc xác suất "bằng chứng thanh toán" < ngưỡng 2. |
| `RouterAi:Providers:<tên>:BaseUrl` | `OcrModelCatalog` | Bắt buộc cho provider | URL API tương thích OpenAI, bỏ khoảng trắng và dấu `/` cuối. Tên provider không phân biệt hoa thường. |
| `RouterAi:Providers:<tên>:ApiKey` | `OcrModelCatalog` | Trống | Chuẩn hóa giống khóa cũ; trống hoặc `YOUR_ROUTER_AI_API_KEY` thì chuyển sang nhập thủ công. |
| `RouterAi:Providers:<tên>:JsonMode` | `OcrModelCatalog` | `true` | Mặc định gửi `response_format: json_object` cho model thuộc provider. |
| `RouterAi:PdfInput`, `RouterAi:Providers:<tên>:PdfInput`, `RouterAi:OcrModels[].PdfInput` | `OcrCatalogSettings` | Theo BaseUrl: `openrouter.ai` → `file`, `googleapis.com` → `image_url`, nhà cung cấp khác → `none` | Cách gửi PDF cho model: `file` (phần `file` kiểu OpenRouter), `image_url` (data URL PDF trong phần `image_url`), `none` (PDF luôn nhập tay). Cấp model ghi đè cấp nhà cung cấp; `RouterAi:PdfInput` áp dụng cho cấu hình cũ. Thiếu hoặc giá trị lạ thì dùng mặc định. Giới hạn: PDF ≤ 10 MB, mỗi file OCR ≤ 10 MB, mỗi request quét OCR ≤ 40 MB, tối đa 20 file (hằng số trong code, không cấu hình được). |
| `RouterAi:DataCollection`, `RouterAi:Providers:<tên>:DataCollection` | `OcrCatalogSettings` | `deny` cho OpenRouter; không gửi cho nhà cung cấp khác | Chính sách dữ liệu gửi kèm yêu cầu: thêm `"provider": {"data_collection": "deny"}` vào body `chat/completions` (OCR và hỏi đáp có ảnh) khi BaseUrl chứa `openrouter.ai`. `allow` bỏ giới hạn (không khuyến nghị với dữ liệu thật). Google và nhà cung cấp khác không nhận trường này dù cấu hình. Model không có endpoint phù hợp (OpenRouter trả 404) hiện lý do rõ trong phòng thử OCR. |
| `RouterAi:Zdr`, `RouterAi:Providers:<tên>:Zdr` | `OcrCatalogSettings` | `false` | `true` thêm `"zdr": true` vào `provider` (chỉ endpoint Zero Data Retention; ít model đạt hơn). Chỉ có tác dụng với OpenRouter. Thiếu khóa nào thì dùng mặc định, cấu hình cũ chạy nguyên. |
| `RouterAi:OcrModels` | `OcrModelCatalog` | Danh sách rỗng | Mỗi phần tử gồm `Key` duy nhất (không phân biệt hoa thường), `Name` (mặc định Key), `Provider`, `ModelId`, `InputPricePerMillion` / `OutputPricePerMillion` (USD/1 triệu token, mặc định 0), `ReasoningEffort` (tùy chọn), `JsonMode` (null: theo provider; false: không gửi response_format). Thiếu Key/ModelId, provider không hợp lệ hoặc trùng Key sẽ bị bỏ qua và ghi cảnh báo. |
| `Sms:Provider` | `Program.cs` | `Log` | `Esms`, `Twilio` hoặc `Log` (không phân biệt hoa thường; giá trị khác là `Log`). Chọn `ISmsSender`. |
| `Sms:OtpTemplate` | `MemberOtpService` | `Ma xac thuc WIGO cua ban la {code}. Ma co hieu luc trong 5 phut. Khong chia se ma nay cho bat ky ai.` | Nội dung SMS, `{code}` được thay bằng mã. |
| `Sms:ShowCodeOnScreen` | `MemberOtpService` | `false` | Với provider `Log`, hiện mã trên trang đăng nhập (luôn hiện ở Development). |
| `Sms:Esms:ApiKey`, `Sms:Esms:SecretKey` | `EsmsSmsSender` | Trống | Thông tin tài khoản eSMS. |
| `Sms:Esms:SmsType` | `EsmsSmsSender` | `2` | `2`: tin có Brandname; `8`: số cố định. |
| `Sms:Esms:Brandname` | `EsmsSmsSender` | Trống | Chỉ gửi khi `SmsType` là `2`. |
| `Sms:Esms:Sandbox` | `EsmsSmsSender` | `0` | `1` để gửi thử. |
| `Sms:Twilio:AccountSid`, `Sms:Twilio:AuthToken` | `TwilioSmsSender` | Trống | Thông tin tài khoản Twilio. |
| `Sms:Twilio:MessagingServiceSid`, `Sms:Twilio:From` | `TwilioSmsSender` | Trống | Dùng `MessagingServiceSid` nếu có, ngược lại dùng số gửi `From`. |

Toàn bộ nhóm `Sms:*` hiện không có hiệu lực vì đăng nhập bằng số điện thoại chưa có bước OTP (xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#đăng-nhập-thành-viên-số-điện-thoại-hoặc-email--mật-khẩu)).

OCR chọn model được chỉ định cho lần gọi nếu có; luồng nộp chứng từ dùng khóa `Ocr:DefaultModel` trong bảng `AppSettings`. Khóa DB hợp lệ → model trong danh mục; không có hoặc khóa cũ không còn hợp lệ → `RouterAi:VisionModel` và provider cấu hình cũ. Khóa chỉ định tường minh không hợp lệ trả kết quả nhập thủ công. Admin đổi mặc định tại `/OcrLab` không cần triển khai lại; provider thiếu khóa API vẫn được chọn nhưng OCR chuyển sang nhập thủ công. Chat giữ nguyên cấu hình cũ. Đổi khóa API trên production vẫn phải cập nhật secret `APPSETTINGS_PRODUCTION` và triển khai cấu hình.

Các khóa có thể có mặt trong file cấu hình thật nhưng code ứng dụng không đọc:

| Khóa | Ghi chú |
|---|---|
| `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | `Program.cs` không đăng ký provider Google nên không dùng đến. |
| `Logging` | Do framework đọc (mức log). |
| `AllowedHosts` | Do framework đọc (lọc Host header). |

Biến môi trường `ASPNETCORE_ENVIRONMENT` quyết định môi trường. `Properties/launchSettings.json` đặt `Development` cho cả hai profile `http` (`http://localhost:5294`) và `https` (`https://localhost:7050` và `http://localhost:5294`). Khi chạy ngoài launch profile, mặc định là `Production`. Khóa cấu hình ghi bằng biến môi trường dùng dấu hai gạch dưới thay cho dấu hai chấm (ví dụ `ConnectionStrings__DefaultConnection`). Project có `UserSecretsId`, nên ở Development có thể giữ khóa bí mật bằng `dotnet user-secrets` thay vì file.

## Chạy trên máy

Yêu cầu: .NET SDK 9 (project nhắm `net9.0`) và một instance SQL Server mà bạn được phép tạo database (LocalDB, Express hoặc bản đầy đủ). Không cần Node, không có bước build front end.

1. Tạo `appsettings.Development.json` cạnh `Program.cs`, dựa trên mẫu dưới đây. Mọi giá trị là chỗ giữ chỗ; hãy thay bằng giá trị của bạn.
2. Dùng một database dành riêng cho phát triển, có thể chưa tồn tại: ứng dụng sẽ tạo schema.
3. Chạy `dotnet run --launch-profile https` trong thư mục project.
4. Mở `https://localhost:7050`. Đăng nhập quản lý bằng tài khoản `FinanceLead` mặc định, khai báo trong `Data/DbInitializer.cs`.

Lần chạy đầu trên database trống, ứng dụng áp dụng toàn bộ migration, tạo role và tài khoản `lead@wigo.vn` (nếu có `Seed:LeadPassword`). Bộ dữ liệu demo chỉ được nạp khi cấu hình `Seed:Demo` = `true` và chưa có dự án nào (database mới tạo từ migration luôn trống nghiệp vụ nên tự nạp demo; các migration cũ đã được gỡ dữ liệu mẫu ở 1w41, an toàn với database đã chạy vì EF chỉ theo dõi id migration), xem [co-so-du-lieu.md](co-so-du-lieu.md#seed-lúc-khởi-động-và-script-sql-mẫu). Vì việc này diễn ra mỗi lần khởi động, hãy chắc rằng chuỗi kết nối trỏ đúng database bạn muốn trước khi chạy.

Mẫu `appsettings.Development.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=WigoDev;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "RouterAi": {
    "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai",
    "ApiKey": "",
    "VisionModel": "gemini-3.8-flash",
    "ChatModel": "gemini-3.8-flash",
    "JsonMode": true,
    "Providers": {
      "google": { "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai", "ApiKey": "", "JsonMode": true, "PdfInput": "image_url" },
      "openrouter": { "BaseUrl": "https://openrouter.ai/api/v1", "ApiKey": "", "JsonMode": true, "PdfInput": "file", "DataCollection": "deny", "Zdr": false }
    },
    "OcrModels": [
      { "Key": "gemini-3.8-flash", "Name": "Gemini 3.8 Flash", "Provider": "google", "ModelId": "gemini-3.8-flash", "InputPricePerMillion": 0.75, "OutputPricePerMillion": 3.75, "ReasoningEffort": "low", "JsonMode": null }
    ]
  },
  "Wigo": {
    "Plan": "Free",
    "ForceHttps": false,
    "Organization": "WIGO"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

Để `ApiKey` là `YOUR_ROUTER_AI_API_KEY` (hoặc để trống) thì OCR chạy chế độ nhập thủ công, đủ để thử toàn bộ luồng còn lại. Đăng nhập Google và SMS chưa được nối vào luồng đăng nhập nên không cần cấu hình gì thêm để chạy thử.

Khi nộp thử chứng từ, file được ghi vào `wwwroot/uploads/` (thư mục tự tạo). Thư mục này không nằm trong git.

## Cấu hình demo và lệnh reset-demo (1w36)

Khóa cấu hình (đặt trong `appsettings.*.json` hoặc biến môi trường dạng `Demo__Limits__AiPerDay`):

| Khóa | Mặc định | Ý nghĩa |
|---|---|---|
| `Seed:Demo` | `false` | `true`: khi khởi động, nếu database chưa có dự án nào thì nạp bộ demo. |
| `Seed:DemoPassword` | (trống) | Mật khẩu chung của tài khoản demo. Trống: không tạo tài khoản demo (dữ liệu vẫn nạp). **Hiển thị công khai** trong hộp "Tài khoản demo" ở trang chủ và hai trang đăng nhập khi `Seed:Demo` bật, nên phải khác `Seed:LeadPassword` và không được dùng cho tài khoản thật. Không ghi giá trị thật vào repo. |
| `Demo:Limits:AiPerDay` | 20 | Số lần gọi model AI mỗi tài khoản demo mỗi ngày (đọc chứng từ OCR, gợi ý che, kiểm file); mỗi ảnh thật sự gửi đi tính một lần, ảnh trúng đệm không tính. |
| `Demo:Limits:SubmissionsPerDay` | 20 | Số giao dịch nộp mỗi ngày. |
| `Demo:Limits:FilesPerDay` | 30 | Số file tải lên mỗi ngày (không tính file gửi để đọc OCR / QR / gợi ý che / lưu nháp). |
| `Demo:Limits:UploadMbPerDay` | 50 | Tổng dung lượng tải lên mỗi ngày (MB). |
| `Demo:Limits:PostsPerMinute` | 60 | Số request POST mỗi phút của một tài khoản demo. |
| `Demo:LockoutMinutes` | 5 | Thời gian khóa khi nhập sai mật khẩu 5 lần (tối đa 5). Chỉ tài khoản demo bị khóa ở trang đăng nhập quản lý. |

Vượt mức: HTTP 429 kèm thông báo tiếng Việt (JSON cho XHR, trang HTML ngắn cho điều hướng), ghi `AuditLogs` (`demo_limit`).

### Lệnh reset-demo

```
dotnet run -- reset-demo
```

Xóa MỌI dữ liệu nghiệp vụ (danh sách bảng ở [co-so-du-lieu.md](co-so-du-lieu.md#seed-lúc-khởi-động-và-script-sql-mẫu)) trong MỘT transaction rồi nạp lại bộ demo, không khởi động web. Lệnh in môi trường, máy chủ và tên database, rồi bắt gõ lại đúng tên database (sai tên: thoát với mã khác 0, không xóa gì); từ chối chạy nếu còn migration chưa áp dụng (chạy app một lần hoặc `dotnet ef database update` trước). Không xóa file trên đĩa (file mồ côi ở `wwwroot/uploads` giữ nguyên). Tài khoản người dùng không bị xóa.

- Máy dev: `echo WigoDev | dotnet run -- reset-demo` hoặc gõ tên khi được hỏi. Cần `Seed:DemoPassword` trong `appsettings.Development.json` nếu muốn có tài khoản demo.
- Production: lệnh đọc cấu hình của môi trường hiện hành, nên đặt `ASPNETCORE_ENVIRONMENT=Production` để dùng `appsettings.Production.json` (chuỗi kết nối thật). Chỉ làm khi chắc chắn, và nhớ rằng thêm `Seed:Demo` / `Seed:DemoPassword` / `Demo:*` vào `appsettings.Production.json` thì phải cập nhật secret `APPSETTINGS_PRODUCTION` (xem mục triển khai), nếu không lần deploy sau ghi đè cấu hình.

## Migration

Migration áp dụng tự động khi ứng dụng khởi động (`Database.MigrateAsync()` trong `DbInitializer`). Muốn tạo hoặc áp dụng thủ công, dùng EF Core CLI (cần cài `dotnet-ef`; repo không có tool manifest):

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add TenMigration
dotnet ef database update
```

`dotnet ef` đọc cấu hình theo `ASPNETCORE_ENVIRONMENT` hiện tại. Kiểm tra chuỗi kết nối đang có hiệu lực trước khi chạy `database update`, đặc biệt khi máy có biến môi trường trỏ sang database dùng chung. Danh sách migration hiện có ở [co-so-du-lieu.md](co-so-du-lieu.md#migration).

Script `Data/Sql/seed-trung-thu-demo.sql` chạy tay bằng SSMS hoặc `sqlcmd` sau khi migration `AddTraceAccessAlerts` đã áp dụng; nó không phải một phần của luồng khởi động.

## Triển khai bằng GitHub Actions

Workflow `.github/workflows/deploy.yml`:

- Kích hoạt khi push lên nhánh `master`, hoặc chạy tay (`workflow_dispatch`). Nhóm `concurrency: deploy-myasp` không hủy lần chạy đang diễn ra mà xếp hàng.
- Chạy trên `windows-latest`, cài .NET `9.0.x`, và cài Web Deploy bằng Chocolatey nếu runner chưa có `msdeploy.exe`.
- Bước "Write production settings" ghi nội dung secret `APPSETTINGS_PRODUCTION` thành `appsettings.Production.json` (UTF-8 không BOM) trong thư mục project. Secret trống thì job dừng với lỗi.
- Bước cuối chạy `dotnet publish Wigo.csproj -c Release -p:PublishProfile=MyASP "-p:Password=..."` với mật khẩu lấy từ secret `MYASP_PASSWORD`.

Hai secret cần đặt trong GitHub repository:

| Secret | Nội dung |
|---|---|
| `APPSETTINGS_PRODUCTION` | Toàn bộ nội dung file `appsettings.Production.json` (JSON, cùng cấu trúc với mẫu ở trên, gồm chuỗi kết nối, `RouterAi`, `Wigo`, ...). |
| `MYASP_PASSWORD` | Mật khẩu publish của profile `MyASP`. |

Profile `Properties/PublishProfiles/MyASP.pubxml` dùng Web Deploy (MSDeploy, qua WMSVC), cấu hình `Release`, `net9.0`, không self-contained. Profile không lưu mật khẩu (`_SavePWD = false`), và đặt `SkipExtraFilesOnServer`, tức là bản publish không xóa các file có sẵn trên server mà gói không chứa. Nhờ đó thư mục `wwwroot/uploads` do ứng dụng tạo lúc chạy thường không bị dọn mỗi lần deploy.

Điều cần nhớ khi triển khai:

- Workflow không chạy migration riêng, không build kiểm thử và không có test: migration chạy khi ứng dụng khởi động trên host, nên tài khoản trong chuỗi kết nối production phải đủ quyền tạo và sửa schema.
- Cấu hình production chỉ đến từ secret. Thêm hoặc đổi khóa cấu hình nghĩa là cập nhật `APPSETTINGS_PRODUCTION` rồi deploy lại.
- Đổi tài khoản `FinanceLead` mặc định ngay sau lần chạy đầu tiên. Bộ dữ liệu demo chỉ được nạp khi `Seed:Demo` = `true` (mặc định tắt); xem [co-so-du-lieu.md](co-so-du-lieu.md#seed-lúc-khởi-động-và-script-sql-mẫu).
- Đặt `Wigo:ForceHttps` thành `true` khi host đã có chứng chỉ SSL.
- Sao lưu cả database và `wwwroot/uploads`: file chứng từ chỉ nằm trên đĩa của host, database chỉ lưu đường dẫn.
- Gói (`Wigo:Plan`) đọc lúc khởi động; đổi gói nghĩa là sửa secret và deploy lại (hoặc khởi động lại ứng dụng).

## Xử lý sự cố

| Triệu chứng | Nguyên nhân thường gặp |
|---|---|
| Ứng dụng báo lỗi ngay khi khởi động | Chuỗi kết nối sai hoặc thiếu, SQL Server không truy cập được, hoặc tài khoản không đủ quyền chạy migration. `DbInitializer` chạy trước khi nhận request nên lỗi database làm ứng dụng không lên được. |
| Trang hiện nhưng mất định dạng hoặc icon | Kiểm tra `wwwroot/lib/tailwindcss-browser`, `wwwroot/lib/lucide`, `wwwroot/lib/qrcode-generator` có trong bản publish. Font Be Vietnam Pro tải từ Google Fonts nên cần internet. |
| Ảnh chứng từ hoặc logo trên trang quản lý, báo cáo nhà tài trợ không hiện (404) | Xem [Giới hạn hiện tại](#giới-hạn-hiện-tại), mục file tải lên. Cổng công khai không bị ảnh hưởng vì `Portal/Evidence` tự đọc file. |
| OCR luôn báo "Chế độ nhập thủ công" | `RouterAi:ApiKey` trống hoặc là giá trị mẫu; file không phải ảnh (PDF luôn nhập thủ công); hoặc API trả lỗi (thông báo ghi mã HTTP). Lý do cụ thể (mã HTTP, hết thời gian chờ, JSON không hợp lệ) nằm trong log ứng dụng. |
| Hỏi WIGO kèm ảnh báo "Không kết nối được dịch vụ AI" | Kiểm tra khóa API và `RouterAi:BaseUrl`. Mã HTTP và nội dung lỗi (cắt ngắn) được ghi trong log ứng dụng, không hiện cho người dùng. |
| "Bạn không có quyền với dự án này" | Dự án đã có dòng phân quyền (`ProjectMembers`) và email tài khoản không nằm trong đó. Nhờ Trưởng dự án cấp quyền ở tab Chia sẻ. |
| Vào `/Expenses/Create` bị chuyển sang trang số điện thoại | Bình thường: trang nộp yêu cầu đăng nhập bằng số điện thoại (role `Member`), kể cả khi đã đăng nhập quản lý. |
| Số điện thoại bị từ chối | Chỉ nhận số di động Việt Nam đầu 03, 05, 07, 08, 09. |
| Chuyển hướng HTTPS không hoạt động hoặc lặp | Xem `Wigo:ForceHttps` ở trên; chỉ bật khi host có HTTPS. |
| Giờ hiển thị lệch | Giờ lưu UTC, hiển thị theo múi giờ `Asia/Ho_Chi_Minh` hoặc `SE Asia Standard Time`; nếu host không có cả hai, `WigoUi` dùng múi giờ cố định UTC+7. |
| Lỗi tạo file Excel liên quan giấy phép EPPlus | Đặt `EPPlus:ExcelPackage:License` hoặc để trống để dùng giấy phép phi thương mại mặc định của code. |
| Thấy dự án và giao dịch mẫu trên database mới | Do `Seed:Demo` = `true` (hoặc bạn vừa chạy `reset-demo`), xem [co-so-du-lieu.md](co-so-du-lieu.md#seed-lúc-khởi-động-và-script-sql-mẫu). |

## Giới hạn hiện tại

Danh sách các điểm đã xác nhận trong code và cần biết khi dùng hoặc triển khai.

**File tải lên và static file.** `Program.cs` gọi `MapStaticAssets()` mà không có `UseStaticFiles()`. Trong một ứng dụng tối giản thử riêng với cùng cách cấu hình, một file thêm vào `wwwroot/uploads` sau khi publish trả 404 ở cả môi trường Production và Development. Chưa kiểm tra bằng `dotnet run` hay trên chính ứng dụng này, nên chưa kết luận được. Cần biết vì ảnh chứng từ trên trang quản lý (`Views/Shared/_EvidenceCard.cshtml`) và logo, con dấu trong báo cáo nhà tài trợ (`Views/Projects/SponsorReport.cshtml`) dùng trực tiếp URL `/uploads/...`. Riêng cổng công khai không phụ thuộc điều này vì `Portal/Evidence/{id}/{index}` tự đọc và trả file.

**Đăng nhập thành viên bằng mật khẩu; bước đặt mật khẩu cho thành viên cũ chưa có OTP.** Xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#đăng-nhập-thành-viên-số-điện-thoại-hoặc-email--mật-khẩu). `MemberOtpService`, `PublicPortalService` và các `ISmsSender` được đăng ký nhưng không có caller, nên `Sms:*` không có tác dụng. Đăng nhập Google chưa được nối: các nút chỉ hiện thông báo và `Authentication:Google:*` không được đọc.

**Sửa giao dịch kiểu cũ.** `ExpenseEditViewModel.Amount` có `[Range(0.01, ...)]` trong khi khoản chi lưu số âm, và `UpdateExpenseAsync` lưu đúng giá trị nhập. Hệ quả: form `Expenses/Edit` mở một khoản chi sẽ hiện số âm và không qua được validation; muốn lưu phải nhập số dương, và khi đó giao dịch trở thành khoản thu. Hiện không view nào có liên kết tới `Expenses/Edit`, `Expenses/Delete` hay `Expenses/Review`, nên chỉ truy cập được bằng cách gõ URL. `Review` và `Edit` còn đặt trạng thái trực tiếp, không ghi `AuditLog` và không điền người duyệt. Luồng duyệt chính thức là `Expenses/Decide`.

**Mã theo dõi.** `TrackingToken.ExpiresAt` được đặt bằng một năm sau lúc nộp nhưng không có code nào kiểm tra khi tra cứu (trong khi thông báo lỗi nhắc "đã hết hạn"). Các cột `UsedAt`, `IpAddress`, `UserAgent` không được ghi.

**Trạng thái chỉ được ràng buộc ở giao diện.** `DecideAsync` không kiểm tra trạng thái hiện tại của giao dịch; chỉ giao diện giới hạn quyết định ở "Chờ duyệt"/"Cần bổ sung". `ResubmitAsync` thì đã chặn: chỉ chạy khi giao dịch đang "Cần bổ sung" (đã ghi sổ hoặc bị từ chối không kéo về "Chờ duyệt" được).

**Trạng thái dự án.** Dự án tạo mới ở "Chuẩn bị" và không có thao tác nào chuyển sang "Đang chạy" ngoài việc lưu trữ rồi mở lại (`ToggleArchive`). Dự án "Chuẩn bị" vẫn nhận giao dịch và công khai nếu hai cờ tương ứng được bật.

**Nộp giao dịch lỗi giữa chừng.** `SubmitAsync` lưu file trước khi kiểm tra tổng tiền. Nếu tổng tiền không hợp lệ, file vẫn nằm trên đĩa và lần gửi lại cùng file bị từ chối vì "trùng hoàn toàn". Tên file được ghép vào `ReceiptUrl` (nvarchar(200)): tên file gốc dài hơn khoảng 117 ký tự làm việc lưu thất bại.

**Báo cáo.** `/Reports` ghi "Chỉ bao gồm giao dịch đã ghi nhận" nhưng bảng kê Excel và PDF kiểu cũ (`Reports/ExportExcel`, `Reports/ExportPdf`) gồm mọi trạng thái; các export này, cùng PDF của cổng công khai, không có watermark. Báo cáo dự án (`Projects/ExportPdf`, `Projects/ExportExcel`) mới là bản chỉ gồm giao dịch đã ghi nhận và áp dụng watermark theo gói.

**Chatbot.** Từ khóa được so khớp sau khi bỏ dấu, nên "chờ" và "cho" trùng nhau; một câu như "Đã chi bao nhiêu cho từng hạng mục?" ở khung quản lý có thể bị hiểu là hỏi giao dịch chờ duyệt. `RouterAi:ChatModel` chưa có đường gọi nào dùng.

**Tổ chức và dữ liệu thừa.** Hệ thống chỉ có một `OrganizationProfile` dùng chung cho mọi dự án, và tham số `slug` của `/org/{slug?}` không chọn tổ chức nào. Bảng `Reports`, cột `Expense.OcrData`, enum `UserRole`, role `Sponsor`, lớp `Money` tồn tại nhưng không có code dùng. Xóa dự án không xóa file chứng từ trong `wwwroot/uploads`.

**Môi trường nhiều instance.** Mỗi instance đều chạy migration và seed khi khởi động. Phần OTP lưu trạng thái trong `IMemoryCache` của từng instance (hiện chưa được dùng).

**Không có test tự động** trong repo, và không có solution (`.sln`).
## Cấu hình phòng thử OCR

Đọc bằng `IConfiguration`; mặc định trong mã, không cần thêm vào tệp cấu hình:

| Khóa | Mặc định | Ý nghĩa |
|---|---|---|
| `OcrLab:MaxCostPerRunUsd` | `0.50` | Trần ước tính khi thử nhanh/tạo lần chạy và kiểm tra trước từng bước |
| `OcrLab:EstimatedInputTokensPerImage` | `1500` | Token đầu vào ước tính mỗi ảnh |
| `OcrLab:EstimatedOutputTokensPerCall` | `500` | Token đầu ra ước tính mỗi lần gọi |
| `OcrLab:RequestsPerMinute` | `60` | Chính sách `ocrlab` riêng, theo người dùng/IP, cho thử nhanh và từng bước |
| `OcrLab:MaxParallel` | `4` | Số bước tối đa phát đồng thời từ trình duyệt ở chế độ song song |

Chi phí một lần = `(token vào × giá vào/triệu + token ra × giá ra/triệu) / 1.000.000`. Hai giá bằng 0 hiển thị “chưa có giá”. Trước mỗi bước, cộng chi phí đã biết (thiếu thì dùng ước tính) và các cuộc gọi đang chờ; ngừng phát mới nếu vượt trần. Chi phí thực tế của cuộc gọi đã gửi có thể vượt dự toán theo số token trả về.

Ảnh mẫu chứa dữ liệu cá nhân nằm tại `App_Data/ocr-lab/` dưới thư mục gốc ứng dụng, ngoài `wwwroot`, được gitignore; chỉ action Admin phục vụ, không cache. Sao lưu thư mục cùng cơ sở dữ liệu, giới hạn quyền truy cập trên máy chủ. Không ghi nhãn, đáp án, giá trị OCR hoặc dữ liệu ảnh vào log. Khóa đồng thời và đặt chỗ chi phí trong bộ nhớ dùng cho một tiến trình ứng dụng; cần cơ chế khóa dùng chung trước khi triển khai nhiều tiến trình phục vụ cùng bộ thử.

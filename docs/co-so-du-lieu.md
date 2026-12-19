# Cơ sở dữ liệu

## Cài đặt lúc chạy: AppSettings

Migration `20261216140352_AddAppSettings` tạo riêng bảng `AppSettings`:

| Cột | Kiểu SQL Server | Ý nghĩa |
|---|---|---|
| `Key` | `nvarchar(100)` NOT NULL, khóa chính | Khóa cài đặt, hiện dùng `Ocr:DefaultModel`. |
| `Value` | `nvarchar(500)` NULL | Key model OCR trong cấu hình `RouterAi:OcrModels`. |
| `UpdatedAt` | `datetime2` NOT NULL | Thời điểm đổi theo UTC. |
| `UpdatedByUserId` | `nvarchar(450)` NULL | Id người đổi; không có khóa ngoại. |

Không seed mặc định: khi thiếu dòng hoặc giá trị không còn trong danh mục, OCR dùng cấu hình cũ `RouterAi:VisionModel`. Admin chọn cấu hình cũ sẽ xóa dòng; chọn model hợp lệ sẽ thêm/cập nhật dòng. Việc đổi cấu hình không cần triển khai lại ứng dụng.

Database là SQL Server, truy cập bằng Entity Framework Core 9 qua `Data/WigoDbContext.cs` (kế thừa `IdentityDbContext<User>`, nên có thêm các bảng `AspNet*` của Identity). Schema được quản lý bằng migration trong `Migrations/`; ứng dụng tự áp dụng migration mỗi lần khởi động (xem [Seed lúc khởi động](#seed-lúc-khởi-động-và-script-sql-mẫu)).

Quy ước chung:

- `Expense.Amount` có dấu: số âm là khoản chi, số dương là khoản thu. Màn hình chuyển sang giá trị tuyệt đối kèm cờ `IsIncome`.
- Mọi mốc thời gian lưu là UTC (`CreatedDate`, `ReviewedAt`, `CreatedAt`, `ExpiresAt`, ...) và được đổi sang giờ Việt Nam khi hiển thị (`WigoUi.ToLocal`).
- Ngoại lệ là `Expense.TransactionDate` (ngày giờ in trên chứng từ), lưu thẳng theo giờ Việt Nam. `StartDate`/`EndDate` của dự án chỉ là ngày.
- `Expense.Category` và `Expense.FundingSourceName` tham chiếu `BudgetCategory.Name` và `FundingSource.Name` bằng chuỗi, không có khóa ngoại. Các số "đã chi" của hạng mục và nguồn tài trợ được tính lại từ giao dịch đã ghi nhận mỗi lần hiển thị (`WigoUiService.MapProject`), không lưu cột `Spent`.

## Sơ đồ quan hệ

```mermaid
erDiagram
    AspNetUser ||--o{ Project : "CreatedByUserId"
    AspNetUser ||--o{ Expense : "CreatedByUserId"
    AspNetUser ||--o{ TrackingToken : "UserId"
    AspNetUser ||--o{ Report : "GeneratedByUserId"
    Project ||--o{ Expense : "ProjectId"
    Project ||--o{ BudgetCategory : "ProjectId"
    Project ||--o{ FundingSource : "ProjectId"
    Project ||--o{ ProjectMember : "ProjectId"
    Expense ||--o{ TrackingToken : "ExpenseId"
    Expense ||--o{ ExpenseInvoice : "ExpenseId"
    Expense ||--o{ ExpenseTransfer : "ExpenseId"
    Project ||..o{ AuditLog : "ProjectId, không có FK"
    Expense ||..o{ AuditLog : "ExpenseId, không có FK"
    Project ||..o{ LeadNotification : "ProjectId, không có FK"
    Expense ||..o{ LeadNotification : "ExpenseId, không có FK"
    OrganizationProfile {
        int Id
    }
```

Đường nét liền là khóa ngoại thật, nét đứt là cột chỉ lưu id mà không có ràng buộc. `ProjectMember.UserId` là khóa ngoại tới `AspNetUsers` (ON DELETE SET NULL, null khi cấp trước theo email); `ProjectMember.Email` vẫn khớp với email của tài khoản bằng chuỗi. `OrganizationProfile` đứng riêng (một dòng cho cả hệ thống).

## Enum

Lưu dưới dạng `int`.

| Enum | Giá trị | Nhãn trên giao diện (`Helpers/WigoUi.cs`) |
|---|---|---|
| `ExpenseStatus` | `Pending = 1` | Chờ duyệt |
| | `NeedsMore = 2` | Cần bổ sung |
| | `Recorded = 3` | Đã ghi nhận |
| | `Rejected = 4` | Đã từ chối |
| `ProjectStatus` | `Active = 1` | Đang chạy |
| | `Preparing = 2` | Chuẩn bị |
| | `Closed = 3` | Đã lưu trữ |
| `ReportFormat` | `Pdf = 1`, `Excel = 2`, `Csv = 3` | Chỉ dùng cho entity `Report`, hiện không được ghi |
| `UserRole` | `FinanceLead = 1`, `Admin = 2`, `Member = 3`, `Sponsor = 4`, `Public = 5` | Không nơi nào dùng. Vai trò thật là các role của Identity, xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md) |

Ngoài enum, một số cột chuỗi nhận tập giá trị cố định (ghi trong comment của entity và theo code ghi dữ liệu):

| Cột | Giá trị |
|---|---|
| `ProjectMember.Role` | `owner` (Trưởng dự án), `approver` (Người duyệt), `viewer` (Người xem), `submitter` (Thành viên nộp), `sponsor` (Nhà tài trợ) |
| `LeadNotification.Severity` | `high`, `medium`, `info`. Code chỉ tạo thông báo với `high` hoặc `medium` |
| `LeadNotification.Kind` | Code chỉ ghi `anomaly` (comment còn nhắc `submitted`, `resubmitted`) |
| `Expense.Risk` | `none`, `duplicate`, `budget`, `category`, `missing`, hoặc mã luật cắt còn 20 ký tự (xem `AnomalyRules.RiskCode`) |
| `Expense.EvidenceKinds` | Danh sách phân cách dấu phẩy: `transfer`, `invoice`, `ecommerce`, `invoice_pdf` (code nộp chứng từ chỉ tạo `transfer`, `invoice`, `invoice_pdf`) |
| `AuditLog.ActorRole` | Code ghi `member`, `lead`, `system` |
| `AuditLog.Action` | Xem [luong-nghiep-vu.md](luong-nghiep-vu.md#nhật-ký-thao-tác-và-thông-báo) |

## Các bảng

Kiểu cột là kiểu SQL Server theo model và `Migrations/WigoDbContextModelSnapshot.cs`. Cột "Null" ghi `có` nếu cho phép NULL.

### Projects (`Project`)

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `Name` | nvarchar(200) | | Tên dự án. |
| `Description` | nvarchar(500) | có | Mô tả ngắn. |
| `Budget` | decimal(18,2) | | Ngân sách mục tiêu. |
| `Status` | int | | `ProjectStatus`. |
| `CreatedDate` | datetime2 | | UTC. |
| `CreatedByUserId` | nvarchar(450) | có | Người tạo, FK tới `AspNetUsers`. |
| `IsArchived` | bit | | Đã đóng sổ và lưu trữ. |
| `ArchivedAt` | datetime2 | có | Thời điểm lưu trữ. |
| `Organization` | nvarchar(200) | | Tên tổ chức, mặc định `Nhóm Nắng Ấm`. |
| `StartDate`, `EndDate` | datetime2 | có | Thời gian chương trình; luật `out_of_period` dùng hai cột này. |
| `ListedOnOrgPage` | bit | | Dự án (kèm link cổng `/p/{token}`) được liệt kê trên trang công khai tổng hợp `/org` (mặc định `false`; chỉ có tác dụng khi `PublicEnabled`; migration `OrgPageOptIn1w42`). |
| `PublicEnabled` | bit | | Cổng minh bạch công khai đang bật (mặc định `false`; migration `PortalRedaction1w31` tắt cổng của mọi dự án cũ). |
| `PublicToken` | nvarchar(32) | null, duy nhất | Mã ngẫu nhiên của link `/p/{token}`; tạo lại thì link cũ ngừng. |
| `PortalHiddenSections` | nvarchar(200) | null | Khóa các mục bị ẩn trên cổng, cách nhau bằng dấu phẩy (`Helpers/PortalSections.cs`); null = hiện tất cả. |
| `SubmissionsOpen` | bit | | Link nộp chứng từ đang nhận giao dịch (mặc định `true`). |
| `Location` | nvarchar(200) | có | Địa điểm. |
| `ImpactNote` | nvarchar(500) | có | Dòng "Tác động do ban tổ chức nhập" trong báo cáo. |
| `ImpactItems` | nvarchar(500) | có | Các ô "Kết quả hoạt động" của cổng công khai, định dạng `icon\|giá trị\|nhãn;icon\|giá trị\|nhãn`. |
| `ApprovalThreshold` | decimal(18,2) | | Ngưỡng duyệt, mặc định 5.000.000. Dùng cho luật `over_threshold` và `near_threshold`. |

Dự án tạo từ giao diện có `Status = Preparing`, `PublicEnabled = false`, `SubmissionsOpen = false` (`WigoUiService.CreateProjectAsync`).

### Expenses (`Expense`)

Mỗi dòng là một giao dịch Thu hoặc Chi (hiển thị là "khoản thu"/"khoản chi", mã `UII-0001`).

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | Mã giao dịch; hiển thị `UII-{Id:D4}`. |
| `ProjectId` | int | | FK tới `Projects`. |
| `Amount` | decimal(18,2) | | Có dấu: âm = chi, dương = thu. |
| `Currency` | nchar(3) | | Mặc định `VNĐ`. |
| `Description` | nvarchar(500) | có | Nội dung giao dịch (trường "Mục đích" khi nộp). |
| `ReceiptUrl` | nvarchar(200) | có | Đường dẫn file chứng từ đầu tiên. |
| `DocumentType` | nvarchar(100) | có | `Phiếu thu` cho khoản thu, `Hóa đơn / Chứng từ` cho khoản chi khi nộp từ giao diện. |
| `Subtotal` | decimal(18,2) | có | Tạm tính / tiền hàng trước giảm giá (dương). Null: hóa đơn không có hoặc giao dịch cũ. |
| `DiscountAmount` | decimal(18,2) | có | Số tiền giảm giá / khuyến mãi (dương). `Amount` luôn là số cuối cùng đã trả sau giảm. |
| `DiscountNote` | nvarchar(200) | có | Mô tả giảm giá, ví dụ "Giảm 10%". |
| `OcrData` | nvarchar(max) | có | JSON đối chiếu AI đọc / người nộp ghi (xem dưới bảng). Từ 1w23 đợt 3 chỉ ghi cho giao dịch KHÔNG có hàng hóa đơn (ví dụ chỉ ảnh chuyển khoản); giao dịch có hóa đơn để null và đối chiếu nằm ở `ExpenseInvoices.OcrData`. |
| `Status` | int | | `ExpenseStatus`. |
| `CreatedDate` | datetime2 | | Lúc nộp, UTC. |
| `CreatedByUserId` | nvarchar(450) | có | Tài khoản nộp, FK tới `AspNetUsers`. |
| `SubmitterName` | nvarchar(100) | có | Tên người nộp. |
| `PayerName` | nvarchar(100) | có | Người thanh toán. |
| `Vendor` | nvarchar(200) | có | Đơn vị bán hàng hoặc nguồn thu. |
| `InvoiceNumber` | nvarchar(100) | có | Số hóa đơn; chỉ còn là dự phòng khi giao dịch không có hàng hóa đơn (luật `duplicate` đọc `ExpenseInvoices`). |
| `Category` | nvarchar(100) | có | Tên hạng mục (khớp `BudgetCategory.Name`) hoặc nhãn nguồn thu. |
| `FundingSourceName` | nvarchar(150) | có | Tên nguồn tài trợ (khớp `FundingSource.Name`). |
| `Activity` | nvarchar(200) | có | Hoạt động; được lưu nhưng các màn hình hiện tại không hiển thị. |
| `TransactionDate` | datetime2 | có | Ngày giờ trên chứng từ, giờ Việt Nam. |
| `EvidenceKinds` | nvarchar(100) | có | Loại chứng từ, xem bảng giá trị ở trên. |
| `EvidenceUrls` | nvarchar(max) | có | Mọi file đã nộp, ngăn cách bằng `\|`. |
| `ItemsJson` | nvarchar(max) | có | Mảng JSON `{ name, quantity, unitPrice }`. |
| `ReviewNote` | nvarchar(500) | có | Ghi chú của người duyệt, hiển thị cho người nộp. |
| `Risk` | nvarchar(20) | có | Mã rủi ro cũ (luật đầu tiên bị cảnh báo), cập nhật lúc nộp và nộp bổ sung. |
| `NoEvidence` | bit | | Nộp qua "Không có minh chứng" (nhập tay hoặc giọng nói). |
| `NoEvidenceReason` | nvarchar(500) | có | Lý do không có chứng từ. |
| `RecipientName` | nvarchar(150) | có | Ai nhận tiền (khoản chi) hoặc người nhận khoản thu. |
| `ReviewedByName` | nvarchar(150) | có | Người xử lý gần nhất. |
| `ReviewedByUserId` | nvarchar(450) | có | Id tài khoản người xử lý, không có FK. |
| `ReviewedAt` | datetime2 | có | Lúc xử lý, UTC. |
| `SubmitterIp` | nvarchar(45) | có | IP lúc nộp. |
| `DateFrom` | datetime2 | có | 1w23: ngày hóa đơn sớm nhất của giao dịch (giờ Việt Nam). Ngày chuyển khoản không tính. |
| `DateTo` | datetime2 | có | 1w23: ngày hóa đơn muộn nhất ("ngày cuối"), dùng để sắp xếp và lọc; màn hình hiển thị `TransactionDate = DateTo ?? TransactionDate ?? ngày nộp`. |

**Cột hóa đơn cũ trên `Expenses` (1w23 đợt 3).** Một giao dịch có 1..n hóa đơn (`ExpenseInvoices`) và 0..n ảnh chuyển khoản (`ExpenseTransfers`); tối đa 20 hóa đơn và 20 ảnh chuyển khoản mỗi giao dịch. Các cột `Vendor`, `InvoiceNumber`, `ItemsJson`, `Subtotal`, `DiscountAmount`, `DiscountNote`, `OcrData` trên `Expenses` **không còn được đọc và không còn được ghi khi giao dịch có hàng hóa đơn** (form nộp để null); luật cảnh báo, báo cáo, cổng công khai và chatbot đọc `ExpenseInvoices` qua `WigoExpense.EffectiveInvoices`. Chúng chỉ còn dùng làm DỰ PHÒNG cho giao dịch KHÔNG có hàng hóa đơn nào (khoản thu, nhập tay có ghi nơi mua, dữ liệu cũ chưa chuyển): `EffectiveInvoices` dựng một hóa đơn tổng hợp từ các cột đó, và `OcrData` cấp giao dịch vẫn được ghi cho giao dịch chỉ có ảnh chuyển khoản. Các cột này dự kiến sẽ bị xóa ở một đợt sau (cần migration `DropColumn`). `TransactionDate` vẫn được ghi; mọi người đọc dùng `DateTo ?? TransactionDate`.

**Dạng JSON của `Expense.OcrData`** (camelCase, `Services/Rules/OcrComparison.cs`): server tự băm SHA-256 từng file chứng từ rồi tra `OcrCacheEntries` (bản MỚI NHẤT, bất kể model), không bao giờ lấy số liệu AI từ trình duyệt.

```json
{ "version": 3, "capturedAt": "2026-12-16T03:00:00Z",
  "files": [ { "sha256": "...", "kind": "invoice|transfer", "fileName": "...", "modelKey": "...", "found": true,
               "amount": 307000, "date": "2026-12-01", "vendor": "...", "invoiceNumber": "...", "confidence": 85,
               "subtotal": 341000, "discountAmount": 34000, "discountNote": "Giảm 10%", "adjustmentsTotal": -34000 } ],
  "ai": { "amount": 307000, "date": "2026-12-01", "vendor": "...", "invoiceNumber": "...", "subtotal": 341000, "discountAmount": 34000, "adjustmentsTotal": -34000 },
  "comparison": [ { "field": "amount|date|vendor|invoiceNumber|discount|subtotal|adjustmentsTotal", "ai": "307000", "submitted": "307000", "match": true } ],
  "userEditedFields": [ "amount" ] }
```

- `found=false`: không có kết quả trong bộ đệm (OCR lỗi, ảnh/PDF chưa quét); khi đó `ai` rỗng và `comparison` rỗng. Không có file nào thì cột là null.
- `confidence` là độ tin cậy của số tiền. `ai.*` là giá trị không rỗng đầu tiên theo thứ tự file hóa đơn trước, file chuyển khoản sau.
- `match`: `true`/`false`/`null` (null = thiếu dữ liệu một phía). Quy tắc ở [luong-nghiep-vu.md](luong-nghiep-vu.md#đối-chiếu-với-ai).
- `version` 2 (1w21) thêm `subtotal`, `discountAmount`, `discountNote` ở mỗi file, `ai.subtotal`, `ai.discountAmount` và dòng so sánh `discount`; bản 1 vẫn đọc được (các trường mới rỗng, không có dòng `discount`).
- `version` 3 (1w29) thêm `adjustmentsTotal` ở mỗi file và ở `ai` (tổng có dấu các dòng điều chỉnh AI đọc, trừ VAT đã gồm trong giá) cùng hai dòng so sánh `subtotal` (tạm tính in trên hóa đơn, thiếu thì tổng thành tiền các món) và `adjustmentsTotal` (so đúng với tổng các dòng điều chỉnh người nộp ghi); bản 1, 2 vẫn đọc được. `discount` vẫn được giữ cho dữ liệu cũ.
- `userEditedFields`: trường AI đã điền mà người nộp sửa lại (do JS ở form gửi lên), chỉ để hiển thị, không tạo cảnh báo.

### ExpenseInvoices (`ExpenseInvoice`)

Hóa đơn của một giao dịch (1w23). FK `ExpenseId` tới `Expenses` (cascade), index `(ExpenseId, SortOrder)`.

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `ExpenseId` | int | | FK tới `Expenses`. |
| `SortOrder` | int | | Thứ tự hiển thị, từ 0. |
| `FileUrl` | nvarchar(200) | có | `/uploads/receipts/...` của tệp hóa đơn này (cũng nằm trong `Expenses.EvidenceUrls`). Null với dòng chuyển từ dữ liệu cũ. |
| `FileSha256` | nvarchar(64) | có | SHA-256 do server tính. |
| `FileName` | nvarchar(260) | có | Tên tệp gốc. |
| `Vendor` | nvarchar(200) | có | Đơn vị bán. |
| `TaxCode` | nvarchar(20) | có | Mã số thuế bên bán. |
| `InvoiceSymbol` | nvarchar(20) | có | Ký hiệu hóa đơn. |
| `InvoiceNumber` | nvarchar(100) | có | Số hóa đơn. |
| `InvoiceDate` | datetime2 | có | Ngày trên hóa đơn, giờ Việt Nam. |
| `ItemsJson` | nvarchar(max) | có | Cùng dạng `Expenses.ItemsJson`; từ 1w29 mỗi món có thêm `discounts`, `vatRate`, `lineTotal` (xem dưới bảng). |
| `Subtotal` | decimal(18,2) | có | "Tạm tính in trên hóa đơn" (dương): số AI đọc từ ảnh, KHÔNG phải tổng các món; luật `InvoiceMath.Check` so nó với Σ thành tiền các món. |
| `AdjustmentsJson` | nvarchar(max) | có | 1w29: các dòng điều chỉnh tổng tiền (voucher, phí, VAT cộng thêm, làm tròn…), JSON mảng có thứ tự (xem dưới bảng). |
| `AmountEditReason` | nvarchar(300) | có | 1w29: lý do người nộp ghi khi số tiền nộp khác số tiền AI đọc (form điền ở đợt sau); luật `ocr_mismatch` đưa lý do này vào cảnh báo. |
| `Amount` | decimal(18,2) | | Tổng tiền đã trả của hóa đơn (dương). |
| `OcrData` | nvarchar(max) | có | JSON đối chiếu cùng dạng `Expenses.OcrData`, chỉ dựng từ tệp của hóa đơn này. |

**Dạng JSON hóa đơn tổng quát (1w29)** (camelCase, `Services/Rules/InvoiceMath.cs`, kiểu `Models/InvoiceAdjustment.cs`):

```json
// ItemsJson: mảng món; discounts / vatRate / lineTotal đều tùy chọn (JSON cũ chỉ { name, quantity, unitPrice } vẫn hợp lệ)
[ { "name": "Áo", "quantity": 2, "unitPrice": 100000,
    "discounts": [ { "label": "Giảm 10.000", "amount": 10000 } ], "vatRate": 8, "lineTotal": 190000 } ]
// AdjustmentsJson: mảng có thứ tự
[ { "kind": "discount", "label": "Voucher của shop", "amount": -30000 },
  { "kind": "fee",      "label": "Phí dịch vụ 5%",    "amount": 50000, "rate": 5 },
  { "kind": "tax",      "label": "VAT 8%",            "amount": 84000, "rate": 8, "included": false },
  { "kind": "other",    "label": "Làm tròn",          "amount": -200 } ]
```

- Món: `discounts[].amount` là độ lớn DƯƠNG, trừ khỏi món. `lineTotal` là thành tiền in trên hóa đơn sau giảm giá của món; thiếu thì tự tính = số lượng × đơn giá − Σ giảm giá. `vatRate` (phần trăm) chỉ để thông tin.
- `kind` lưu chữ thường: `discount` | `fee` | `tax` | `other` (loại lạ → `other`). `amount` CÓ DẤU theo ảnh hưởng lên tổng: giảm giá ≤ 0, phí ≥ 0, thuế ≥ 0, `other` tùy ý; server KHÔNG tự đổi dấu mà để luật `items_mismatch` báo sai dấu. `rate` là phần trăm in trên dòng (5 = 5%).
- `included` chỉ có nghĩa với `tax`: `true` = VAT đã nằm trong giá, dòng chỉ để thông tin và KHÔNG cộng vào tổng; `false` = VAT in riêng và được cộng thêm. Thiếu coi là `true` (mặc định: giá đã gồm VAT trừ khi hóa đơn ghi VAT cộng thêm).
- Công thức: tổng dự kiến = Σ thành tiền các món + Σ `amount` các dòng (trừ `tax` có `included` ≠ false). Server làm sạch dòng nhận vào (`InvoiceMath.Sanitize`): nhãn cắt 100 ký tự, số tiền làm tròn đồng, bỏ dòng 0 (trừ thuế đã gồm), tối đa 30 dòng.
- Tương thích: hai cột `DiscountAmount`/`DiscountNote` của `ExpenseInvoices` đã bị xóa (migration `DropInvoiceDiscountColumns`); thẻ hóa đơn từ client cũ vẫn gửi `DiscountAmount`/`DiscountNote` thì server quy đổi thành MỘT dòng `discount` trong `AdjustmentsJson`, không ghi vào cột nào. Cột giảm giá của `Expenses` (giao dịch cũ chưa có hóa đơn) giữ nguyên, do mục 1w24 xử lý.

### ExpenseTransfers (`ExpenseTransfer`)

Ảnh chuyển khoản của một giao dịch (1w23). FK `ExpenseId` (cascade), index `(ExpenseId, SortOrder)`. Cột: `Id`, `ExpenseId`, `SortOrder`, `FileUrl` (nvarchar(200), bắt buộc), `FileSha256` (64), `FileName` (260), `Amount` (decimal(18,2), số tiền AI đọc từ bộ đệm OCR, null nếu chưa có), `TransferDate` (datetime2, ngày chuyển khoản AI đọc), `OcrModelKey` (100), `DocKind` (20), `DocOther`, `DocEvidence` (float), `DocSuspicious` (bit): kết quả phân loại "có phải chứng từ" (1w33) chép từ `DocumentChecks` lúc nộp, null nếu chưa kiểm. Không gọi AI lúc nộp: chỉ tra `OcrCacheEntries`. Thêm ở migration `TransferParties1w25`: `SenderName` (200), `SenderAccount` (50), `SenderBank` (100), `ReceiverName` (200), `ReceiverAccount` (50), `ReceiverBank` (100), đều nullable: người chuyển/người nhận do AI đọc (hoặc người nộp sửa trong form); luật `transfer_party_mismatch` (mức info) báo khi người nhận khác người bán.

### BudgetCategories (`BudgetCategory`)

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `ProjectId` | int | | FK tới `Projects`. |
| `Name` | nvarchar(100) | | Tên hạng mục. |
| `Total` | decimal(18,2) | | Ngân sách của hạng mục. |
| `Color` | nvarchar(9) | | Màu hiển thị, mặc định `#5f31a8`. |
| `SortOrder` | int | | Thứ tự hiển thị. |

### FundingSources (`FundingSource`)

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `ProjectId` | int | | FK tới `Projects`. |
| `Name` | nvarchar(150) | | Tên nhà tài trợ hoặc quỹ. |
| `Amount` | decimal(18,2) | | Số tiền cam kết. |

### ProjectMembers (`ProjectMember`)

Phân quyền theo dự án, xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#role-hệ-thống-và-vai-trò-theo-dự-án).

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `ProjectId` | int | | FK tới `Projects`. |
| `UserId` | nvarchar(450) | có | FK tới `AspNetUsers` (SET NULL, index). Null = dòng cấp trước theo email kiểu cũ: từ đợt D KHÔNG còn hiệu lực (chỉ còn nút gỡ trên trang Chia sẻ). |
| `Email` | nvarchar(256) | có | Email, lưu chữ thường. Null khi tài khoản chỉ có số điện thoại. |
| `DisplayName` | nvarchar(150) | có | Tên hiển thị (lấy từ tài khoản cùng email nếu có). |
| `Role` | nvarchar(20) | | `owner`, `approver`, `viewer`, `submitter`, `sponsor`. `owner`/`approver`/`viewer` chỉ có hiệu lực với tài khoản `FinanceLead`/`Admin`/`SuperAdmin`. |
| `CreatedAt` | datetime2 | | UTC. |
| `AddedBy` | nvarchar(150) | có | Tên người cấp quyền. |
| `Status` | nvarchar(10) | | `active` (mặc định) hoặc `disabled` (1w1 đợt D). Dòng vô hiệu hóa không cho vai trò nào. |
| `DisabledReason` | nvarchar(10) | có | `fraud`, `left`, `other`. |
| `DisabledNote` | nvarchar(500) | có | Ghi chú (bắt buộc khi `other`). |
| `DisabledAt` | datetime2 | có | UTC. |
| `DisabledByName` | nvarchar(150) | có | Người vô hiệu hóa. |

### ProjectInvites (`ProjectInvite`) và ProjectJoinRequests (`ProjectJoinRequest`)

Link mời tham gia và yêu cầu tham gia (1w1 đợt D), xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#link-mời-tham-gia-và-yêu-cầu-tham-gia-1w1-đợt-d).

`ProjectInvites`: `Id` PK; `ProjectId` (FK `Projects`, CASCADE); `Token` nvarchar(64), unique (32 ký tự an toàn cho URL); `Role` nvarchar(20) (vai trò link mời); `Label` nvarchar(100) null; `ExpiresAt` datetime2 null (UTC; null = không hết hạn); `MaxUses` int null; `UseCount` int (số yêu cầu đã tạo qua link); `RevokedAt` datetime2 null; `CreatedAt`; `CreatedByName` nvarchar(150) null.

`ProjectJoinRequests`: `Id` PK; `ProjectId` (FK `Projects`, CASCADE); `UserId` (FK `AspNetUsers`, CASCADE); `InviteId` int null (FK `ProjectInvites`, NO ACTION: SET NULL/CASCADE tạo hai đường cascade từ `Projects`, SQL Server từ chối); `RequestedRole` nvarchar(20); `Message` nvarchar(300) null; `Status` nvarchar(10) (`pending|approved|rejected`); `DecisionNote` nvarchar(300) null; `CreatedAt`; `DecidedAt` null; `DecidedByName` nvarchar(150) null. Index duy nhất có lọc `(ProjectId, UserId) WHERE [Status] = 'pending'`; index `(ProjectId, Status)` và `UserId`.

### TrackingTokens (`TrackingToken`)

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `Token` | nvarchar(128) | | Mã theo dõi, dạng `tk_` cộng 8 ký tự hex. |
| `UserId` | nvarchar(450) | có | Tài khoản nộp, FK tới `AspNetUsers`. |
| `ExpenseId` | int | có | Giao dịch tương ứng, FK tới `Expenses`. |
| `ExpiresAt` | datetime2 | | Lúc nộp cộng một năm. Không có code nào kiểm tra cột này khi tra cứu. |
| `UsedAt` | datetime2 | có | Không có code nào ghi. |
| `IpAddress` | nvarchar(45) | có | Không có code nào ghi. |
| `UserAgent` | nvarchar(500) | có | Không có code nào ghi. |

### AuditLogs (`AuditLog`)

Nhật ký thao tác, chỉ thêm, không sửa.

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | bigint, PK | | |
| `ProjectId` | int | có | Dự án liên quan (không FK). Thao tác lưu logo/con dấu và các thao tác tài khoản của trang Người dùng (`Action` bắt đầu bằng `account_`) ghi `null`. |
| `ExpenseId` | int | có | Giao dịch liên quan (không FK). |
| `Action` | nvarchar(40) | | Mã hành động. |
| `ActorName` | nvarchar(150) | có | Tên người thực hiện. |
| `ActorUserId` | nvarchar(450) | có | Id tài khoản (không FK). |
| `ActorRole` | nvarchar(20) | có | `member`, `lead`, `system`. |
| `Detail` | nvarchar(1000) | có | Mô tả chi tiết. |
| `IpAddress` | nvarchar(45) | có | IP. |
| `CreatedAt` | datetime2 | | UTC. |

### LeadNotifications (`LeadNotification`)

Chuông cảnh báo trên header khu quản lý.

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | bigint, PK | | |
| `ProjectId` | int | | Dự án (không FK). |
| `ExpenseId` | int | có | Giao dịch (không FK). |
| `Kind` | nvarchar(30) | | Mặc định `anomaly`. |
| `Title` | nvarchar(200) | | Ví dụ `UII-0012 · Nghi trùng giao dịch (+1)`. |
| `Message` | nvarchar(2000) | có | Mỗi luật vi phạm một dòng `Tiêu đề: lý do`. |
| `UploaderName` | nvarchar(150) | có | Người nộp. |
| `UploadedAt` | datetime2 | | UTC. |
| `UploaderIp` | nvarchar(45) | có | IP người nộp. |
| `Severity` | nvarchar(10) | | `high` hoặc `medium`. |
| `CreatedAt` | datetime2 | | UTC. |
| `ReadAt` | datetime2 | có | Lúc được đánh dấu đã đọc. |

### OrganizationProfiles (`OrganizationProfile`)

Một dòng duy nhất cho thương hiệu trên báo cáo nhà tài trợ.

| Cột | Kiểu | Null | Ý nghĩa |
|---|---|---|---|
| `Id` | int, PK | | |
| `Name` | nvarchar(200) | | Tên tổ chức, mặc định `Nhóm Nắng Ấm`. |
| `LogoUrl` | nvarchar(300) | có | Đường dẫn logo. |
| `StampUrl` | nvarchar(300) | có | Đường dẫn con dấu. |
| `SignerName` | nvarchar(150) | có | Người ký. |
| `SignerTitle` | nvarchar(150) | có | Chức danh người ký. |
| `ReportWatermark` | bit | | Bật watermark (chỉ có hiệu lực ở gói Pro/Business, xem [luong-nghiep-vu.md](luong-nghiep-vu.md#báo-cáo-và-watermark-theo-gói)). |
| `UpdatedAt` | datetime2 | | UTC. |

### Reports (`Report`)

Bảng có trong schema (`Name`, `Format`, `GeneratedDate`, `GeneratedByUserId`, `FilePath`, `Parameters`) nhưng không có code nào đọc hoặc ghi. Báo cáo được tạo tức thời và trả về file, không lưu lịch sử.

### AspNetUsers (`User`)

`User` kế thừa `IdentityUser` và thêm `FullName` (nvarchar(100), có thể null) và `MustChangePassword` (bit, mặc định 0; bật khi quản trị viên tạo tài khoản hoặc đặt mật khẩu tạm, tắt sau khi người dùng đổi mật khẩu) và `LoginCount` (int, mặc định 0; tăng sau mỗi lần đăng nhập thành công, đăng ký tính là 1; từ lần 2 mà `Email` trống thì bắt buộc bổ sung email). Các cột `UserName`, `Email`, `NormalizedUserName`, `NormalizedEmail` được khai báo `[Required]` (nvarchar(256), không null). `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp` cho phép null từ migration `AddFullNameAndDocumentType`; tài khoản thành viên tạo bằng số điện thoại trước batch 1w1 B không có mật khẩu (bước đặt mật khẩu ở lần đăng nhập kế tiếp), từ batch B có mật khẩu; email có thể rỗng cho tới lần đăng nhập thứ 2. Các bảng `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens`, `AspNetRoleClaims` là bảng chuẩn của Identity.

### ExpenseDrafts (`ExpenseDraft`)

Giao dịch đang nhập dở của thành viên (xem [luong-nghiep-vu.md](luong-nghiep-vu.md#nháp-giao-dịch-trên-server)). Bảng riêng, không phải trạng thái của `Expenses`.

| Cột | Kiểu | Ghi chú |
|---|---|---|
| `Id` | uniqueidentifier | Khóa chính, do server cấp; cũng là tên thư mục ảnh `App_Data/drafts/{Id:N}` |
| `ProjectId` | int | FK tới `Projects`, `Cascade` |
| `UserId` | nvarchar(450) | NameIdentifier của chủ nháp; không có FK tới `AspNetUsers` |
| `FormJson` | nvarchar(max) | Trạng thái form: trường, kết quả OCR, mục đã xác nhận, bước đang mở |
| `FilesJson` | nvarchar(max) | Danh sách file nháp: tên lưu (GUID + đuôi), tên gốc, kích thước, loại nội dung, ô (`transfer`/`invoice`) |
| `CreatedAt`, `UpdatedAt` | datetime2 | UTC |

Giới hạn: 10 nháp mỗi người, 60 MB ảnh mỗi nháp, xóa sau 60 ngày kể từ `UpdatedAt` (hằng số ở `ExpenseDraftService`). Xóa dự án xóa dòng nháp; thư mục ảnh mồ côi được dọn ở lần `CleanupAsync` sau.

### DocumentChecks (`DocumentCheck`)

Kết quả phân loại "có phải chứng từ" của file tải lên form nộp (1w33), theo SHA-256 của FILE GỐC (PDF: phân loại ảnh trang 1 do trình duyệt gửi). Cột: `Id`, `FileSha256` (64), `ModelId` (100, vd `typesafe/jev-1.16`), `Kind` (20: `receipt` / `bank_transfer` / `other`), `POther`, `PEvidence` (float), `Suspicious` (bit, theo ngưỡng lúc kiểm), `CreatedAt`. Index duy nhất `(FileSha256, ModelId)`; đọc lại thì tính lại `Suspicious` theo ngưỡng hiện hành. Lúc nộp, kết quả được chép vào `OcrData.files[].doc*` (hóa đơn) và cột `Doc*` của `ExpenseTransfers`.

### OcrCacheEntries (`OcrCacheEntry`)

Bộ nhớ đệm kết quả OCR thành công cho form nộp giao dịch (xem [kien-truc.md](kien-truc.md#tích-hợp-ai)): `Id`, `ImageSha256` (64), `ModelKey` (100), `ResultJson` (nvarchar(max), `OcrExtractionResult` dạng JSON), `CreatedAt` (UTC). Không có FK. Phòng thử OCR không dùng bảng này.

## Hành vi khi xóa và index

| Quan hệ | Khi xóa bản ghi cha |
|---|---|
| `Expense` thuộc `Project` | Cascade: xóa dự án xóa mọi giao dịch của nó |
| `ExpenseInvoice`, `ExpenseTransfer` thuộc `Expense` | Cascade |
| `BudgetCategory`, `FundingSource`, `ProjectMember`, `ExpenseDraft` thuộc `Project` | Cascade |
| `Project.CreatedByUserId`, `Expense.CreatedByUserId`, `TrackingToken.UserId`, `Report.GeneratedByUserId` tới `AspNetUsers` | SetNull |
| `TrackingToken.ExpenseId` tới `Expenses` | SetNull (nhưng `DeleteProjectAsync` xóa luôn token của dự án trước) |
| `AuditLog`, `LeadNotification` | Không có FK: khi xóa dự án hoặc giao dịch, các dòng này còn lại và không còn trỏ tới bản ghi nào |

Xóa dự án (`WigoUiService.DeleteProjectAsync`) là xóa thật. File chứng từ trong `wwwroot/uploads` không bị xóa theo.

Index khai báo trong `WigoDbContext` (ngoài index FK mặc định của EF):

| Bảng | Index |
|---|---|
| `TrackingTokens` | `Token` (unique) |
| `ProjectInvites` | `Token` (unique), `ProjectId` |
| `ProjectJoinRequests` | `(ProjectId, UserId)` (unique, lọc `Status = 'pending'`), `(ProjectId, Status)`, `UserId`, `InviteId` |
| `ProjectMembers` | `(ProjectId, Email)` (unique, lọc `Email IS NOT NULL`), `(ProjectId, UserId)` (unique, lọc `UserId IS NOT NULL`), `UserId` |
| `ExpenseDrafts` | `(UserId, UpdatedAt)` |
| `OcrCacheEntries` | `(ImageSha256, ModelKey)` (unique) |
| `DocumentChecks` | `(FileSha256, ModelId)` (unique) |
| `Expenses` | `(ProjectId, DateTo)` (thay index `ProjectId` mặc định của EF) |
| `ExpenseInvoices`, `ExpenseTransfers` | `(ExpenseId, SortOrder)` |
| `AuditLogs` | `(ProjectId, CreatedAt)`, `ExpenseId` |
| `LeadNotifications` | `(ProjectId, ReadAt)` |

Cấu hình khác: `Projects.Organization` có default `Nhóm Nắng Ấm`, `Projects.ApprovalThreshold` có default 5.000.000.

## Migration

| Migration | Nội dung |
|---|---|
| `20261104091706_InitialCreate` | Bảng Identity, `Projects`, `Reports`, `Expenses`, `TrackingTokens`; (1w41: các lệnh `InsertData` cũ — dự án Id 1, giao dịch Id 1, token Id 1 — đã bị gỡ khỏi file migration). |
| `20261110102812_AddFullNameAndDocumentType` | Thêm `Expenses.DocumentType`, `AspNetUsers.FullName`; cho phép null ở `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`. |
| `20261115142557_AddProjectArchiving` | Thêm `Projects.IsArchived`, `Projects.ArchivedAt`. |
| `20261117180306_AddWigoUiFields` | Các cột của giao diện WIGO trên `Projects` và `Expenses`; tạo `BudgetCategories`, `FundingSources`. |
| `20261117184928_AddTraceAccessAlerts` | `Projects.ApprovalThreshold`, các cột truy vết trên `Expenses` (`NoEvidence`, `RecipientName`, `ReviewedAt`, `SubmitterIp`, ...); tạo `AuditLogs`, `LeadNotifications`, `OrganizationProfiles`, `ProjectMembers`. |
| `20261216181403_AddExpenseInvoices` | 1w23: tạo `ExpenseInvoices`, `ExpenseTransfers`; thêm `Expenses.DateFrom/DateTo` và index `(ProjectId, DateTo)`. Chuyển dữ liệu: mỗi giao dịch KHÔNG thuộc dạng (`NoEvidence`=1 và không có `EvidenceUrls`) thành đúng một hóa đơn `SortOrder` 0 chép từ cột cũ (`Amount` = giá trị tuyệt đối, `InvoiceDate` = `TransactionDate`, `FileUrl` null vì không biết tệp cũ thuộc hóa đơn nào; tệp cũ vẫn ở `EvidenceUrls` và hiện ở mục "Chứng từ gốc"); không tạo dòng chuyển khoản; `DateFrom` = `DateTo` = `TransactionDate`, thiếu thì ngày nộp cộng 7 giờ. `Down` xóa bảng/cột/index mới, cột cũ còn nguyên nên không mất dữ liệu. |
| `20261218115300_GeneralInvoiceAdjustments` | 1w29: thêm `ExpenseInvoices.AdjustmentsJson` (nvarchar(max)) và `AmountEditReason` (nvarchar(300)), cả hai cho phép null. Chuyển dữ liệu: mỗi hóa đơn có `DiscountAmount` > 0 và `AdjustmentsJson` null được ghi một dòng `discount` (nhãn = `DiscountNote` đã cắt khoảng trắng hoặc "Giảm giá", `STRING_ESCAPE` cho JSON, số tiền âm). Các cột giảm giá cũ giữ nguyên. `Down` xóa hai cột mới. |
| `20261218130424_DropInvoiceDiscountColumns` | 1w29 đợt 3: xóa `ExpenseInvoices.DiscountAmount` và `DiscountNote`. Trước khi xóa, hóa đơn có `DiscountAmount` > 0 mà `AdjustmentsJson` null/rỗng được ghi một dòng `discount` (nhãn = `DiscountNote` hoặc "Giảm giá", `STRING_ESCAPE` cho JSON, số tiền âm). `Subtotal` giữ nguyên (tạm tính in trên hóa đơn). `Down` thêm lại hai cột (null, không chuyển ngược dữ liệu). |
| `20261218142509_AccountAdmin1w1A` | 1w1 batch A: thêm `AspNetUsers.MustChangePassword`; SQL chuyển đổi gán owner (người tạo, nếu không có thì `lead@wigo.vn`, `AddedBy = "Chuyển đổi 1w1"`) cho dự án chưa có dòng `ProjectMembers` nào. |
| `20261218143700_MemberPassword1w1B` | 1w1 batch B: thêm `AspNetUsers.LoginCount` (int, mặc định 0). |
| `20261218183359_ProjectInvites1w1D` | 1w1 đợt D: bảng `ProjectInvites`, `ProjectJoinRequests`; cột `Status`, `DisabledReason`, `DisabledNote`, `DisabledAt`, `DisabledByName` trên `ProjectMembers`. Backfill lần cuối: gắn `UserId` theo email cho người đã đăng ký từ sau đợt C (không tạo trùng `(ProjectId, UserId)`); dòng còn `UserId` null ở lại nhưng không còn hiệu lực. |
| `20261218231343_PortalRedaction1w31` | 1w31: `Projects.PublicToken` (unique có lọc), `Projects.PortalHiddenSections`, `Expenses.IsPublic`; bảng `EvidenceRedactions`. Chuyển dữ liệu: TẮT cổng mọi dự án (`PublicEnabled = 0`), sinh `PublicToken` ngẫu nhiên cho mọi dự án, khoản đã ghi nhận (`Status = 3`) thành `IsPublic = 1`. |
| `20261218181348_ProjectMembers1w1C` | 1w1 batch C: `ProjectMembers.UserId` (FK `AspNetUsers`, SET NULL) + hai unique index có lọc, `Email` thành nullable. Backfill: gắn `UserId` theo email; thêm dòng `submitter` (`AddedBy = "Tự động (1w1 đợt C)"`) cho mỗi cặp (dự án, tài khoản `Member`) đã có giao dịch (`Expenses.CreatedByUserId`). `Down` xóa các dòng backfill và dòng không có email. |
| `20261219025744_Sponsors1w32` | 1w32: `LeadNotifications.TargetUserId` (+ index); bảng `SponsorSourceLinks`, `SponsorBenefits`, `SponsorContributions`, `SponsorQuestions`. Không có chuyển dữ liệu. |
| `20261219052346_TransferParties1w25` | 1w25: thêm 6 cột nullable vào `ExpenseTransfers` (`SenderName/Account/Bank`, `ReceiverName/Account/Bank`). |
| `20261219060002_GuideTour1w39` | 1w39: thêm `AspNetUsers.TourSeenAt` (datetime2, cho phép null): lúc người dùng xem xong hoặc bỏ qua tour chào mừng; null = tour tự mở ở trang làm việc kế tiếp. Không có chuyển dữ liệu (mọi tài khoản hiện có sẽ thấy tour chào mừng một lần). `reset-demo` đặt lại về null cho tài khoản demo. |
| `OrgPageOptIn1w42` | 1w42: thêm `Projects.ListedOnOrgPage` (bit, mặc định 0). Không chuyển dữ liệu: mọi dự án hiện có thôi hiện trên `/org` cho tới khi Trưởng dự án bật công tắc. |
| `20261219040836_DemoSeed1w36` | 1w36: thêm `AspNetUsers.IsDemo` (bool, mặc định 0); tạo `DemoUsageCounters` (`Id`, `UserId` (450), `Date` (date, ngày giờ Việt Nam), `AiCalls`, `Submissions`, `Files`, `Bytes` (bigint); unique `(UserId, Date)`): bộ đếm dùng trong ngày của tài khoản demo. Bỏ dữ liệu `HasData` khỏi model (dự án Id 1, giao dịch Id 1, token Id 1): migration CỐ Ý không có lệnh `DeleteData` / `InsertData`, nên database đã chạy (production) giữ nguyên ba dòng đó. Từ 1w41 các migration cũ không còn chèn / sửa hàng mẫu nữa (xem mục 1 dưới). |

Thêm migration mới và lệnh áp dụng thủ công xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#migration).

## Seed lúc khởi động và script SQL mẫu

Có bốn nguồn dữ liệu có sẵn, hoạt động khác nhau.

### 1. `HasData` trong migration (đã bỏ từ 1w36; gỡ khỏi file migration ở 1w41)

Migration `InitialCreate` từng chèn một dự án (Id 1, "ttce-2026"), một giao dịch chờ duyệt (Id 1, "Sample pending expense") và một token theo dõi (`tk_7R2K9M`); các migration sau đó có thêm `UpdateData` cho đúng ba dòng này. Từ 1w36 model không còn `HasData`; từ 1w41 mọi lệnh `InsertData` / `UpdateData` của dữ liệu mẫu đã được gỡ khỏi file migration (mỗi chỗ gỡ có comment `1w41`; các file `.Designer.cs` và snapshot không đổi vì chỉ mô tả model). Kết quả: database mới tạo từ đầu không còn hàng nghiệp vụ nào, nên khi `Seed:Demo` = `true` app tự nạp bộ demo (đã kiểm: database trống → 27 migration → 4 dự án, 29 giao dịch, 8 tài khoản demo + `lead@wigo.vn`). Cách này an toàn với database đã có (production, `WigoDev`) vì EF Core chỉ ghi nhận id migration đã chạy trong `__EFMigrationsHistory` và không chạy lại nội dung file cũ; ba dòng mẫu cũ nếu còn trong database cũ thì vẫn còn (xóa bằng `reset-demo`). Các lệnh SQL chuyển dữ liệu tổng quát trong migration (chép cột hóa đơn sang `ExpenseInvoices`, tạo `ProjectMembers` từ chủ dự án...) được giữ vì chạy trên bất kỳ hàng nào đang có, kể cả không có hàng.

### 2. `DbInitializer.SeedAsync` (mỗi lần khởi động)

Gọi từ `Program.cs` trước khi nhận request, theo thứ tự:

1. `Database.MigrateAsync()` áp dụng mọi migration còn thiếu.
2. Tạo các role Identity `FinanceLead`, `Member`, `Admin`, `Sponsor`, `SuperAdmin` nếu chưa có.
3. Tạo tài khoản `lead@wigo.vn` nếu chưa tồn tại, mật khẩu lấy từ cấu hình `Seed:LeadPassword` (thiếu thì không tạo).
4. `EnsureSuperAdminAsync` (đảm bảo có một SuperAdmin) và `EnsureProjectOwnersAsync` (dự án chưa có chủ thì gán owner).
5. Chỉ khi `Seed:Demo` = `true` VÀ database chưa có dự án nào: `DemoSeeder` (mục 3). Database đã có dự án thì bỏ qua, ghi log.

### 3. `DemoSeeder` và lệnh `reset-demo` (1w36)

Bộ demo gồm 4 dự án tiếng Việt ("Giáng sinh ấm áp 2026", "Đông ấm vùng cao", "Sách cho em — đợt 3", "Trung thu cho em 2026" đã đóng), khoảng 29 giao dịch đủ trạng thái, mỗi giao dịch có hóa đơn (+ món, + dòng điều chỉnh) và chứng từ chuyển khoản lấy từ ảnh tự vẽ trong `DemoAssets/` (49 ảnh PNG + 16 bản đã che JPG + `manifest.json`, sinh bằng `python tools/demo-seed/make_demo_assets.py`; số liệu khớp các kiểm tra 1w29). Cờ cảnh báo bất thường do `AnomalyRules` thật tạo ra (qua `CheckAndNotifyAsync` theo thứ tự thời gian). Ngoài ra: thành viên đủ 5 vai trò dự án + một người bị vô hiệu hóa, link mời `/Join/{token}` + một yêu cầu tham gia chờ duyệt, link nộp cho người ngoài `/g/demo-nop-ho-tro` + một giao dịch của người ngoài, hoàn tiền (đủ, một phần, chưa hoàn), nhà tài trợ gắn nguồn tiền, quyền lợi truyền thông có minh chứng, khoản góp đã xác nhận, câu hỏi (đã / chưa trả lời), chứng từ đã che cho cổng minh bạch (bật ở 3 dự án, token cố định `c0ffee00c0ffee00c0ffee00c0ffee01..04`), thông báo và nhật ký. Ngày tháng tính tương đối theo thời điểm nạp (khoảng 60-120 ngày gần nhất); ngày IN TRÊN ảnh cố định theo mốc 2026-12-19 nên nạp muộn thì lệch dần với ngày trong giao dịch.

Ảnh được chép (chỉ file còn thiếu) từ `DemoAssets/` vào `wwwroot/uploads/demo/` mỗi lần nạp; đường dẫn trong database là `/uploads/demo/...` và chỉ mở được qua các action có kiểm quyền như mọi file tải lên.

Tài khoản demo (cờ `IsDemo`, mật khẩu chung `Seed:DemoPassword`; thiếu cấu hình thì KHÔNG tạo tài khoản, dữ liệu vẫn nạp và `lead@wigo.vn` là owner): `chu.du-an@demo.wigo.vn` (chủ dự án), `nguoi.duyet@demo.wigo.vn` (người duyệt), `nguoi.xem@demo.wigo.vn` (người xem), `thanh.vien@demo.wigo.vn` / `0901000001` (thành viên nộp), `0901000002`, `0901000003`, `0901000004` (thành viên nộp), `tai.tro@demo.wigo.vn` (nhà tài trợ). Cả 8 tài khoản có vai trò dự án trong cả 4 dự án demo (nhà tài trợ gắn ít nhất một nguồn mỗi dự án); hộp "Tài khoản demo" (`Views/Shared/_DemoAccounts.cshtml`) đọc danh sách từ `DemoSeeder.Accounts`. Mỗi lần nạp đặt lại mật khẩu về `Seed:DemoPassword`, bỏ ép đổi mật khẩu và mở khóa. `lead@wigo.vn` (nếu có) cũng là owner cả 4 dự án.

`dotnet run -- reset-demo` (xem [cau-hinh-trien-khai.md](cau-hinh-trien-khai.md#lệnh-reset-demo)) xóa MỌI dữ liệu nghiệp vụ rồi nạp lại bộ này. Bảng bị xóa: `Sponsor*`, `EvidenceRedactions`, `ExpenseRefunds`, `ExpenseInvoices`, `ExpenseTransfers`, `TrackingTokens`, `LeadNotifications`, `AuditLogs`, `ExpenseDrafts`, `ProjectJoinRequests`, `ProjectInvites`, `Expenses`, `ProjectSubmitLinks`, `ProjectMembers`, `BudgetCategories`, `FundingSources`, `Reports`, `Projects`, `DemoUsageCounters`. Giữ nguyên: bảng Identity (kể cả tài khoản demo cũ, được dùng lại), `AppSettings`, `OrganizationProfiles`, `OcrTest*`, đệm `OcrCacheEntries` / `DocumentChecks`. File trên đĩa không bị xóa.

### 4. `Data/Sql/seed-trung-thu-demo.sql` (chạy tay)

Script T-SQL độc lập, không được ứng dụng gọi. Nó dành cho việc nạp một bộ dữ liệu chi tiết hơn cho dự án "Trung thu cho em" trên database đã chạy xong migration `AddTraceAccessAlerts`:

- Tìm dự án theo tên `Trung thu cho em%`; nếu chưa có thì tạo; cập nhật thời gian, ngưỡng duyệt 5.000.000, bật công khai và nhận chứng từ.
- Chỉ thêm hạng mục và nguồn tài trợ nếu dự án chưa có.
- Thêm 24 giao dịch mẫu (đủ bốn trạng thái, cố ý có các tình huống kích hoạt luật cảnh báo: chia nhỏ sát ngưỡng, nhà cung cấp lặp lại số tròn, ngoài thời gian dự án, khoản lớn bất thường, trùng số hóa đơn, không có chứng từ), cùng dòng nhật ký truy vết cho từng giao dịch và vài thao tác cấp dự án.
- Chạy lại được: mọi dòng mẫu được đánh dấu `SubmitterIp = 'seed-demo'` (giao dịch) hoặc `IpAddress = 'seed-demo'` (nhật ký) và bị xóa trước khi chèn lại. Script không tạo token theo dõi và không tạo `LeadNotifications`.

Lưu ý `.gitignore` có dòng `*.sql` nhưng file này đã được commit từ trước, nên nó vẫn được theo dõi. File `.sql` mới thêm vào sẽ bị bỏ qua nếu không dùng `git add -f`.
## Tour hướng dẫn (1w39)

- `AspNetUsers.TourSeenAt` (datetime2, null): thời điểm người dùng xem xong hoặc bỏ qua tour chào mừng. Null thì `Views/Shared/_Tour.cshtml` tự mở tour chào mừng ở trang làm việc kế tiếp. Chỉ `POST /Guide/Seen` ghi cột này (đặt khi đang null); `DemoSeeder.EnsureAccountsAsync` đặt lại về null cho tài khoản demo mỗi lần `reset-demo`. Trạng thái tour đang chạy không lưu ở database mà ở `sessionStorage` của trình duyệt.

## Giới hạn tài khoản demo (1w36)

- `AspNetUsers.IsDemo` (bool): tài khoản thuộc bộ demo, chịu các giới hạn ở [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#tài-khoản-demo-1w36).
- `DemoUsageCounters`: `Id`, `UserId` (450), `Date` (date, theo giờ Việt Nam), `AiCalls`, `Submissions`, `Files`, `Bytes` (bigint). Unique `(UserId, Date)`; mỗi tài khoản một dòng mỗi ngày, tăng bằng một câu `UPDATE ... WHERE đếm + n <= mức` nên hai request song song không cùng vượt mức. Nút "Đặt lại giới hạn" xóa dòng của hôm nay.

## Bộ thử OCR (chỉ Admin)

- `OcrTestSamples`: `Id`, `Label` (100), `Kind` (20: `in`, `viet-tay`, `chuyen-khoan`), `ExpectedAmount` (decimal(18,0)), `ExpectedDiscount` (decimal(18,0), 0 = hóa đơn không giảm giá), `ExpectedSubtotal` (decimal(18,0), null = không chấm), `ExpectedAdjustmentsJson` (nvarchar(max), mảng `{ kind, amount }` có dấu; null = không chấm, `[]` = không có điều chỉnh), `ExpectedItemsJson` (nvarchar(max), mảng `{ quantity, lineTotal }`; chỉ bộ mẫu chuẩn có), `ExpectedRedactionsJson` (nvarchar(max), mảng `{ kind, x, y, w, h }` các vùng thông tin nhạy cảm đúng, chuẩn hóa 0..1 theo cả ảnh, gốc trên trái, `kind` thuộc 8 loại của `RedactionSuggestService`; null = không chấm, `[]` = ảnh không có thông tin nhạy cảm; migration `OcrLabRedactionSamples`), `StandardKey` (100, khóa trong `answers.json`; null với mẫu thêm tay), `ExpectedDate` (date), `ExpectedMerchant` (200), `ExpectedInvoiceNumber` (100), `Note` (500), `StoredFileName` (100, tên ngẫu nhiên), `ContentType` (50), `CreatedAt` (UTC), `CreatedByUserId` (450). Các đáp án có thể null; ít nhất một đáp án khi tạo.
- `OcrTestRuns`: `Id`, `Mode` (20: `parallel`/`sequential`), `Status` (20: `running`/`stopped`/`completed`/`cap-reached`), `ModelKeys` (1000, ngăn bằng dấu phẩy), `SampleIds` (4000, ngăn bằng dấu phẩy), `TotalCalls`, `EstimatedCostUsd` và `CostCapUsd` (decimal(18,6)), `CreatedAt`, `FinishedAt` (nullable), `CreatedByUserId` (450). Thời gian UTC.
- `OcrTestResults`: `Id`, `RunId`, `SampleId`, `ModelKey` (100), `ModelId` (200), `IsFallback`, `Message` (500), `Merchant` (200), `TransactionDate` (20), `Amount` (decimal(18,2)), `InvoiceNumber` (100), `Subtotal` và `DiscountAmount` (decimal(18,2), nullable), `DiscountNote` (200), `ItemsJson` (nvarchar(max), mảng `{ name, quantity, unitPrice }` model đọc được; null với kết quả cũ), `ErrorKind` (20, null; `api`/`parse`/`config`, `api` = lỗi gọi dịch vụ, không tính đúng/sai); bốn cột độ tin cậy `AmountConfidence`, `DateConfidence`, `MerchantConfidence`, `InvoiceConfidence`; năm cột bool nullable `AmountCorrect`, `DateCorrect`, `MerchantCorrect`, `InvoiceCorrect`, `DiscountCorrect` (null = thiếu đáp án); `AdjustmentsJson` (nvarchar(max), các dòng điều chỉnh model đọc được); `SubtotalCorrect`; bộ ba `AdjustmentsMatched`/`AdjustmentsExpected`/`AdjustmentsExtra` và `AdjustmentsCorrect` (khớp theo loại + số tiền có dấu, sai số 1 đồng, không chấm nhãn); bộ ba `ItemsMatched`/`ItemsExpected`/`ItemsExtra` và `ItemsCorrect` (khớp theo số lượng + thành tiền, không chấm tên), tất cả nullable; `ElapsedMs` (bigint), `InputTokens`, `OutputTokens` (nullable), `CostUsd` (decimal(18,6), nullable), `CreatedAt` (UTC).
- Chỉ mục duy nhất `OcrTestResults(RunId, SampleId, ModelKey)` ngăn lưu trùng. Hai khóa ngoại tới lần chạy và mẫu đều `Cascade`: xóa mẫu hoặc lần chạy sẽ xóa kết quả tương ứng. Không nạp sẵn mẫu thật; ảnh lưu riêng trên đĩa, ngoài `wwwroot`. Bộ mẫu chuẩn tổng hợp (không dữ liệu cá nhân) nằm ở `OcrSamples/standard/` và chỉ vào bảng khi Admin bấm "Nhập bộ mẫu chuẩn".

## Link nộp ngắn hạn cho người ngoài (1w1 đợt E, migration `SubmitLinks1w1E`)

`ProjectSubmitLinks`: `Id`, `ProjectId` (FK cascade), `Token` (unique, 32 ký tự an toàn cho URL từ `RandomNumberGenerator`), `Label` (bắt buộc, 100), `ExpiresAt` (UTC, bắt buộc, tối đa 30 ngày), `MaxSubmissions?`, `MaxPerPhone?`, `MaxAmount?` (decimal(18,2), như `Expense.Amount`), `AllowedCategoryIdsJson?` (mảng Id `BudgetCategories`; null = tất cả), `UseCount` (tăng bằng `ExecuteUpdate` có điều kiện), `RevokedAt?`, `CreatedAt`, `CreatedByName`.

`Expenses` thêm: `SubmitLinkId?` (FK tới link, **NoAction**: Project → Expense và Project → Link cùng cascade nên SQL Server không cho SetNull; link chỉ mất khi cả dự án bị xóa), `SubmitterPhone`, `RefundBankBin`, `RefundBankName`, `RefundAccountNumber`, `RefundAccountName`, `RefundQrUrl`. Giao dịch của người ngoài có `CreatedByUserId = null`, `SubmitterName` là họ tên khai. Index `(SubmitLinkId, SubmitterPhone)` cho giới hạn theo số điện thoại. Ảnh QR lưu ở `wwwroot/uploads/refund-qr/{guid}.{ext}`, chỉ phục vụ qua `Expenses/RefundQr/{id}`.

Số tài khoản và số điện thoại là dữ liệu cá nhân: không có trong cổng công khai, báo cáo Excel/PDF, URL, nhật ký (nhật ký chỉ ghi 4 số cuối).

## Hoàn tiền cho người ứng trước (1w30, migration `Refunds1w30`)

`Expenses.NeedsRefund` (bit): người nộp tự trả, quỹ phải hoàn lại. Luôn `true` với giao dịch người ngoài (migration đặt `1` cho mọi dòng có `SubmitLinkId`); thành viên chọn "Tôi ứng trước, cần hoàn" ở form nộp (chỉ khoản chi) và khai tài khoản vào chính các cột `Refund*` ở trên, cho riêng giao dịch đó (không lưu hồ sơ).

`ExpenseRefunds`: `Id`, `ExpenseId` (FK cascade, index), `Amount` (decimal(18,2), dương), `PaidOn` (ngày chuyển khoản, giờ địa phương), `ProofUrl` (bắt buộc, `/uploads/refunds/{guid}.{ext}`, ảnh JPG/PNG/WEBP hoặc PDF ≤ 10 MB, kiểm chữ ký file), `Note` (300), `CreatedByUserId`, `CreatedByName`, `CreatedAt` (UTC). Một giao dịch hoàn được nhiều lần; tổng không vượt `|Expense.Amount|` (khoản chi lưu `Amount` âm).

Trạng thái hoàn không lưu, tính bằng `Helpers/RefundRules.Status`: `none` (chi bằng quỹ), `not_ready` (chưa duyệt), `rejected`, `waiting`, `partial`, `done`, `on_hold` (người nộp bị vô hiệu hóa trong dự án). Xóa giao dịch thì các dòng hoàn bị xóa theo nhưng file chứng từ hoàn còn lại trên đĩa (như file chứng từ gốc).

## Cổng minh bạch và che chứng từ (1w31, migration `PortalRedaction1w31`)

`Expenses.IsPublic` (bit): khoản đã ghi nhận có hiện trên cổng không; tự bật khi duyệt (`DecideAsync`), người duyệt bỏ tick ở trang chi tiết giao dịch.

`EvidenceRedactions`: `Id`, `ExpenseId` (FK cascade), `SourceUrl` (một phần tử của `Expenses.EvidenceUrls`; unique cùng `ExpenseId`), `Status` (`RedactionStatus`: 0 chờ che, 1 đã che, 2 không cần che, 3 không công khai; có index), `RedactedUrls` ('|', mỗi trang một ảnh `/uploads/redacted/*.jpg`), `PageCount`, `UpdatedByUserId`, `UpdatedByName`, `UpdatedAt`, `CreatedAt`. Dòng được tạo khi mở hàng chờ (`RedactionService.SyncProjectAsync`) cho mọi file của khoản đã ghi nhận + công khai. Cổng chỉ phục vụ `RedactedUrls` của dòng trạng thái 1 hoặc 2; ảnh được ImageSharp giải mã lại và xóa EXIF/XMP/ICC/IPTC trước khi lưu.

## Tài khoản nhà tài trợ (1w32, migration `Sponsors1w32`)

- `SponsorSourceLinks`: `Id`, `ProjectMemberId` (FK `ProjectMembers`, **cascade**), `FundingSourceId` (FK `FundingSources`, **NoAction**: Project → Source và Project → Member → Link cùng cascade nên SQL Server từ chối nhiều đường; hiện không có chức năng xóa nguồn, nếu thêm phải xóa liên kết trước), `CreatedAt`. Unique `(ProjectMemberId, FundingSourceId)`.
- `SponsorBenefits`: `ProjectId` (cascade), `FundingSourceId` (NoAction), `Title` (200), `Description` (2000), `DueDate`, `Status` (`planned` / `done`), `ProofUrls` ('|', `/uploads/sponsor-benefits/{guid}.{ext}`), `ProofLink` (500, http/https), `IsPublic`, `CreatedByName`, `CreatedAt`, `UpdatedAt`. Index `(ProjectId, FundingSourceId)`.
- `SponsorContributions`: `ProjectId` (cascade), `FundingSourceId` (NoAction), `SubmittedByUserId` / `SubmittedByName` (không có FK), `Amount` (decimal(18,2) > 0), `TransferDate`, `ProofUrls` (`/uploads/sponsor-contributions/…`), `Note` (1000), `Status` (`pending` / `confirmed` / `rejected`), `ReviewedByUserId`, `ReviewedByName`, `ReviewedAt`, `RejectReason` (500), `CreatedAt`. Index `(ProjectId, Status)`.
- `SponsorQuestions`: `ProjectId` (cascade), `ExpenseId` (FK `Expenses`, NoAction), `AskerUserId` / `AskerName`, `Question` (1000), `Answer` (2000), `AnsweredByUserId` / `AnsweredByName`, `AskedAt`, `AnsweredAt`. Index `(ProjectId, AnsweredAt)`.
- `LeadNotifications.TargetUserId` (nullable): khác null = thông báo riêng cho một nhà tài trợ; chuông của người quản lý chỉ lấy dòng `TargetUserId IS NULL`. Giá trị `Kind` thêm: `sponsor_contribution`, `sponsor_question`, `sponsor_contribution_confirmed`, `sponsor_contribution_rejected`, `sponsor_question_answered`.
- `DeleteProjectAsync` xóa tường minh các bảng NoAction ở trên (và thông báo riêng) trước khi cascade, rồi xóa file minh chứng trên đĩa.

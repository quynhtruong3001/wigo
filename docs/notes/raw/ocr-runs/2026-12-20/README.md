# Dữ liệu hai lần chạy `/OcrLab` ngày 20/12/2026

Hai lần chạy 51 mẫu chuẩn × 4 model trên production (204 lời gọi mỗi lần). Phân tích: [ket-qua-chay-ocr-2026-12-20.md](../../../ket-qua-chay-ocr-2026-12-20.md). Công cụ xuất và phân tích: `tools/ocr-runs/` ở gốc repo.

| File | Nội dung |
|---|---|
| `run1-results.csv` | Bảng `OcrTestResults`, `RunId = 1` (204 dòng): lần chạy đầu, **trước** khi sửa code / prompt / đáp án. |
| `run2-results.csv` | `RunId = 2` (204 dòng): chạy lại **sau** commit `0b0d333`. |
| `run1-samples.csv` | Bảng `OcrTestSamples` (51 mẫu chuẩn) với đáp án **như lúc chạy lần #1**. |
| `run2-samples.csv` | Cùng bảng với đáp án **như lúc chạy lần #2**: khác lần #1 ở 3 mẫu (#9 tip `other` → `fee`; #13 người bán `Cửa hàng Thực phẩm Chế biến Phước Lộc` → `Thực phẩm Phước Lộc`; #29 `Burger Corner Quận 1` → `Burger Corner Q.1`). |
| `runs.csv` | Hai dòng `OcrTestRuns` của lần #1 và #2 (chế độ `parallel`, 4 model, 51 mẫu, trạng thái `completed`, ước tính 0,0803 USD, trần 0,50 USD; giờ UTC). Xuất bằng `tools/ocr-runs/export.ps1`. |

Đã bỏ khỏi mọi file: `CreatedByUserId` (id người tạo) và `StoredFileName` (tên file lưu trên host). Ảnh và đáp án mẫu chuẩn đã public ở `OcrSamples/standard`. Mã hóa UTF-8; giờ `CreatedAt`/`FinishedAt` theo định dạng SQL Server `M/D/YYYY h:mm:ss AM`.

## Cột chính

**`*-results.csv`** (mỗi dòng một lời gọi = một mẫu × một model): `SampleId`, `ModelKey` / `ModelId`, `IsFallback`, `Message` (thông báo app trả cho người dùng, ví dụ độ tin cậy hoặc "Lỗi đọc chứng từ tự động"), giá trị model trả (`Merchant`, `TransactionDate`, `Amount`, `InvoiceNumber`, `Subtotal`, `DiscountAmount`, `DiscountNote`, `ItemsJson`, `AdjustmentsJson`) và `*Confidence` tương ứng (0–100); cờ chấm điểm `AmountCorrect`, `DateCorrect`, `MerchantCorrect`, `InvoiceCorrect`, `DiscountCorrect`, `SubtotalCorrect`, `AdjustmentsCorrect`, `ItemsCorrect` (`True` / `False`, rỗng = mẫu không có đáp án cho trường đó nên không chấm); `AdjustmentsExpected/Matched/Extra`, `ItemsExpected/Matched/Extra` (số dòng đáp án, số dòng khớp, số dòng model trả thừa); `ElapsedMs`, `InputTokens`, `OutputTokens`, `CostUsd`; `ErrorKind` (rỗng = gọi thành công; `parse` = JSON không đọc được; `api` = lỗi gọi API / quá thời gian chờ) .

**`*-samples.csv`**: `Id`, `Label`, `Kind` (`in`, `chuyen-khoan`, `viet-tay`), `StandardKey`, `Note`, đáp án `ExpectedAmount`, `ExpectedDate`, `ExpectedMerchant`, `ExpectedInvoiceNumber`, `ExpectedDiscount`, `ExpectedSubtotal`, `ExpectedAdjustmentsJson`, `ExpectedItemsJson`, `ExpectedRedactionsJson`, `ContentType`, `CreatedAt`.

## Lưu ý

- Các cờ `*Correct` là **ảnh chụp lúc chạy**, do app tính (`Services/Rules/OcrScoring.cs`, `Services/OcrLabService.cs`). Đổi luật chấm sau này không đổi số liệu cũ trong file.
- Lần #1 chạy trước commit `0b0d333` nên số liệu của nó phản ánh code / prompt cũ (xem trang phân tích).
- Cách tạo: `tools/ocr-runs/export.ps1` (đọc database bằng chuỗi kết nối từ biến môi trường, chỉ SELECT) rồi bỏ hai cột riêng tư. Hai lần này được xuất bằng script tạm có cùng logic.

# Công cụ lưu và phân tích các lần chạy `/OcrLab`

Sau mỗi lần chạy lớn của phòng thử OCR (`/OcrLab`, Admin), lưu kết quả vào repo và sinh báo cáo bằng hai script ở thư mục này. Báo cáo mẫu đã sinh: [docs/notes/ket-qua-chay-ocr-2026-12-20.md](../../docs/notes/ket-qua-chay-ocr-2026-12-20.md); dữ liệu: [docs/notes/raw/ocr-runs/2026-12-20/](../../docs/notes/raw/ocr-runs/2026-12-20/README.md).

## Quy trình

1. **Chạy xong, xuất NGAY (trước khi sửa đáp án mẫu).** Bảng `OcrTestSamples` chỉ giữ đáp án hiện tại; xuất sau khi sửa đáp án thì mất đáp án như lúc chấm. Nếu đã sửa đáp án giữa hai lần chạy, xuất **từng lần riêng** (mỗi lần một lệnh, thư mục đích giống nhau, file `run<ID>-samples.csv` của lần nào ghi đúng đáp án lúc đó).
2. **Xuất** (Windows PowerShell, chỉ SELECT; chuỗi kết nối nằm trong biến môi trường, không ghi vào file nào):

   ```powershell
   $env:CS = '<chuỗi kết nối SQL Server, lấy từ nơi giữ secret>'
   powershell -File tools/ocr-runs/export.ps1 -RunId 3 -OutDir docs/notes/raw/ocr-runs/2027-01-05
   ```

   Ra `run3-results.csv`, `run3-samples.csv`, `runs.csv`. Script tự bỏ cột `CreatedByUserId` và `StoredFileName`. Nhớ xóa `$env:CS` sau khi dùng.
3. **Phân tích** (Python 3, chỉ thư viện chuẩn; trên Windows đặt `PYTHONIOENCODING=utf-8` khi chuyển hướng ra file):

   ```bash
   # một lần chạy
   python tools/ocr-runs/analyze.py --results D/run3-results.csv --samples D/run3-samples.csv > bao-cao.md
   # so hai lần chạy (cải thiện / hồi quy từng trường theo model)
   python tools/ocr-runs/analyze.py --results D/run1-results.csv --samples D/run1-samples.csv \
       --results2 D/run2-results.csv --samples2 D/run2-samples.csv --label1 "Lần #1" --label2 "Lần #2"
   ```

   `--no-details` bỏ danh sách từng trường sai (bảng dài khi lần chạy có nhiều lỗi).
4. **Viết trang phân tích** `docs/notes/ket-qua-chay-ocr-<ngày>.md` (dán bảng đã sinh + nhận định), thêm dòng mục lục ở `docs/notes/README.md` và mục `docs/notes/log.md`.

## Script xuất gì

`analyze.py` in Markdown gồm: bảng theo model (số lỗi theo `ErrorKind`, đúng/chấm của từng trường Amount, Date, Merchant, Invoice, Discount, Subtotal, Adjustments, Items, số mẫu đúng toàn bộ, độ trễ p50/p90/lớn nhất, token vào/ra, chi phí); danh sách lời gọi lỗi; các mẫu mà từ 2 model trở lên cùng sai một trường (nghi đáp án / cách chấm / prompt); từng trường sai kèm đáp án và giá trị model trả; khi có hai lần chạy thì thêm bảng cải thiện / hồi quy.

Lưu ý khi đọc:
- Các cột `*Correct` là **ảnh chụp lúc chạy** do app chấm (`Services/Rules/OcrScoring.cs`, `Services/OcrLabService.cs`); script không chấm lại. Đổi luật chấm sau này thì số liệu cũ vẫn là số của luật lúc đó.
- Lời gọi lỗi (`ErrorKind` khác rỗng) không có giá trị để chấm nên bị loại khỏi "đúng/chấm" của từng trường và tính là chưa đúng toàn bộ.
- Một lần chạy chỉ là một mẫu ngẫu nhiên của model: hồi quy giữa hai lần có thể là dao động ngẫu nhiên.

## Quyền riêng tư (repo public)

- Chỉ lưu kết quả của **bộ mẫu chuẩn** (`OcrSamples/standard`, ảnh và đáp án đã public). **Không bao giờ** lưu kết quả của chứng từ thật của người dùng, ảnh chứng từ, hay chuỗi kết nối.
- Không đưa id người dùng, tên file lưu trên host, tên host, mật khẩu vào CSV hoặc trang phân tích. Script xuất đã bỏ hai cột riêng tư; vẫn nên `grep` thử UUID trước khi commit.
- Nếu một ngày phòng thử chạy trên mẫu không phải mẫu chuẩn (mẫu tự tải lên), **không** xuất lên repo.

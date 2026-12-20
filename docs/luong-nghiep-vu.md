# Luồng nghiệp vụ

Tài liệu này mô tả cách một giao dịch Thu · Chi đi từ lúc nộp đến lúc ghi nhận, vòng đời dự án, các luật cảnh báo, chatbot tra cứu, báo cáo theo gói và nhật ký. Cấu trúc bảng và cột xem [co-so-du-lieu.md](co-so-du-lieu.md), danh sách URL xem [route.md](route.md), phân quyền xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md).

Thuật ngữ dùng xuyên suốt:

- Giao dịch: một dòng `Expense`. Giao dịch âm là **khoản chi**, dương là **khoản thu**. Mã hiển thị là `UII-0001`.
- **Thành viên**: người nộp chứng từ, đăng nhập bằng số điện thoại hoặc email kèm mật khẩu (role `Member`).
- **Trưởng dự án**, **Người duyệt**, **Người xem**: vai trò theo từng dự án (`owner`, `approver`, `viewer`).
- **Cổng minh bạch**: trang công khai của dự án, chỉ hiện giao dịch đã ghi nhận.
- **Mã theo dõi**: chuỗi `tk_...` để người nộp xem trạng thái giao dịch mà không cần tài khoản.

## Nộp giao dịch

Người nộp vào link của dự án (`/Expenses/Create?projectId=...`, thường qua mã QR trong tab "Chia sẻ"). Chưa đăng nhập bằng số điện thoại thì được chuyển sang `/Account/MemberLogin`.

Các bước phía trình duyệt: chọn loại (chi hoặc thu), tải ảnh chuyển khoản và/hoặc hóa đơn, để hệ thống đọc tự động bằng OCR (tùy chọn, xem [kien-truc.md](kien-truc.md#tích-hợp-ai); ảnh đã đọc thành công được nhớ theo mã SHA-256 nên quét lại không tốn thêm lần gọi AI), kiểm tra và sửa các trường, rồi gửi. Từ khi quét xong (hoặc chọn "Không có minh chứng"), trang tự lưu [nháp trên server](#nháp-giao-dịch-trên-server). Nhập bằng giọng nói đang tạm ẩn (xem [kien-truc.md](kien-truc.md#wigo-voicejs)). Nếu không có chứng từ, người nộp chọn "Không có minh chứng", ghi lý do và tích cam kết.

**Nhiều hóa đơn trong một giao dịch (1w23).** Mỗi file hóa đơn là một thẻ riêng trong bước kiểm tra, có kết quả OCR và ô riêng (người bán, mã số thuế, ký hiệu, số hóa đơn, ngày, tổng tiền; phần chi tiết gập có bảng món gồm tên, SL, đơn giá, giảm giá món (nhiều dòng), VAT %, thành tiền tự tính, và danh sách "Điều chỉnh" theo thứ tự in trên hóa đơn: giảm giá/voucher, phí, thuế kèm tỉ lệ và "đã gồm trong giá", khác +/−; tối đa 30 dòng; dưới thẻ có tóm tắt tạm tính + điều chỉnh = tổng theo hóa đơn, cảnh báo khi lệch tổng tiền đã nhập; ô AI đã điền mà người nộp sửa thì hiện dòng vàng "Khác số đọc từ ảnh" kèm nút "Dùng lại"; sửa tổng tiền khác số AI đọc thì hiện ô "Lý do sửa số tiền", chỉ cảnh báo, không bắt buộc). OCR chạy ngay khi chọn file và chỉ điền đúng thẻ của file đó (không gộp). Ảnh chuyển khoản chỉ đọc số tiền và ngày, hiện trên ảnh thu nhỏ, không góp món hay thông tin hóa đơn. Tổng tiền giao dịch là tổng các thẻ (chỉ đọc), kèm khoảng ngày hóa đơn và dòng so khớp chuyển khoản (`Chuyển khoản: a + b = c ✓`, lệch thì `✗` kèm số lệch, ảnh chưa đọc được tiền hiện `?` và không kết luận). Hai thẻ cùng số hóa đơn (và cùng mã số thuế + ký hiệu khi cả hai thẻ có) bị cảnh báo kèm nút xóa thẻ thứ hai. Thẻ có thể xem ảnh lớn, đổi ảnh (giữ vị trí, đọc lại), xóa (có "Hoàn tác" 5 giây), đọc lại. Không có thẻ hóa đơn (chỉ ảnh chuyển khoản, hoặc nhập tay) thì form giữ các ô cấp giao dịch cũ (một số tiền, một ngày). Sau khi gửi, trang "Đã gửi" có nút "Nộp giao dịch tiếp theo": mở form mới điền sẵn loại, hoạt động, mục đích, người thanh toán, nguồn tài trợ (giá trị lạ bị bỏ; nguồn tài trợ phải thuộc dự án).

Lần gửi nhiều hóa đơn kèm `InvoicesJson` (mảng, mỗi phần tử một thẻ: `sha256`, `vendor`, `taxCode`, `invoiceSymbol`, `invoiceNumber`, `invoiceDate` (yyyy-MM-dd), `amount`, `subtotal`, `discountAmount`, `discountNote`, `items`, `editedFields`) và `TransferHashes`. Server ghép từng phần tử với đúng một file hóa đơn theo SHA-256 do server tự tính (không khớp, trùng file, thừa hoặc thiếu thì từ chối, không tạo giao dịch; thứ tự thẻ là thứ tự hóa đơn), mỗi hóa đơn phải có tổng tiền lớn hơn 0 và ngày không ở tương lai (cùng luật ngày mai theo giờ Việt Nam), tối đa 20 hóa đơn và 20 ảnh chuyển khoản. `Expense.Amount` là tổng các hóa đơn do server tính (bỏ qua tổng do trình duyệt gửi), `DateFrom`/`DateTo` là ngày hóa đơn sớm nhất / muộn nhất, `TransactionDate` = ngày muộn nhất. `OcrData` của từng `ExpenseInvoice` dựng ở server từ bộ đệm OCR theo hash file đó (không tin kết quả OCR do trình duyệt gửi). Các cột hóa đơn cũ trên `Expense` vẫn được ghi cho quy tắc và báo cáo đang đọc chúng (cầu nối đến khi chuyển quy tắc sang cấp hóa đơn): `Vendor`/`InvoiceNumber` lấy hóa đơn đầu; `ItemsJson` là món của mọi hóa đơn gộp lại chỉ khi MỌI hóa đơn đều có món (nếu không để trống, tránh cảnh báo "Tổng món không khớp" giả); `Subtotal` cộng các hóa đơn chỉ khi mọi hóa đơn đều có; `DiscountAmount` cộng các hóa đơn có giảm giá; `DiscountNote` lấy ghi chú không rỗng đầu tiên; `Expense.OcrData` dựng như trước khi chỉ có đúng một hóa đơn (kèm ảnh chuyển khoản) và để trống khi có từ hai hóa đơn trở lên (không báo lệch giả `ocr_mismatch` / `evidence_amount_mismatch`).

`WigoUiService.SubmitAsync` xử lý lần gửi và dừng ở lỗi đầu tiên gặp phải:

1. Dự án phải tồn tại; dự án đã lưu trữ hoặc có `SubmissionsOpen = false` thì từ chối ("Dự án đã dừng nhận chứng từ").
2. Phải có ít nhất một file (ảnh chuyển khoản hoặc hóa đơn), hoặc chọn "không có minh chứng" kèm lý do và cam kết.
3. Kiểm tra cứng (trước khi lưu file, nên lần lỗi không để lại file mồ côi; trình duyệt cũng kiểm trước khi gửi nhưng server quyết định): tổng tiền phải lớn hơn 0 (chỉ đọc chữ số trong chuỗi nhập, chuỗi rỗng hoặc không có chữ số thành 0) và ngày giao dịch không được muộn hơn ngày mai theo giờ Việt Nam (cho lệch 1 ngày vì múi giờ). Vi phạm thì trả lỗi "Số tiền phải lớn hơn 0." / "Ngày giao dịch không được ở tương lai."; trang gửi hiện lại với nháp còn nguyên.
4. Gom file: file tải kèm form cộng ảnh của nháp (nếu form có `DraftId`, xem [nháp](#nháp-giao-dịch-trên-server)), rồi lưu vào `wwwroot/uploads/receipts/` với tên `{sha256}_{tên gốc}`. File trùng nội dung với file đã nộp **không bị từ chối**: file đã có thì dùng lại, giao dịch mới trỏ tới cùng file, và người duyệt thấy cờ "Chứng từ trùng file" (xem [Cảnh báo bất thường](#cảnh-báo-bất-thường)).
5. Loại `thu` lưu số dương, mọi loại khác lưu số âm.
6. Ngày giao dịch đọc theo `dd/MM/yyyy`, `d/M/yyyy` hoặc `yyyy-MM-dd`, mặc định là hôm nay theo giờ Việt Nam; giờ ghép thêm nếu có.
7. Tạo `Expense` với `Status = Pending`, ghi IP người nộp, thêm dòng nhật ký `submitted`.
8. Chạy luật cảnh báo cho giao dịch mới (xem [Cảnh báo bất thường](#cảnh-báo-bất-thường)), tạo thông báo nếu có.
9. Tạo `TrackingToken` có giá trị `tk_` cộng 8 ký tự hex ngẫu nhiên, hạn ghi một năm, rồi chuyển sang `/Expenses/Submitted?token=...`. Token cũng được nhớ trong cookie `wigo_tracks` để trang "Giao dịch của tôi" hoạt động.

```mermaid
sequenceDiagram
    actor TV as Thành viên
    participant UI as Trình duyệt
    participant EC as ExpensesController
    participant AI as RouterAiService
    participant WS as WigoUiService
    participant DB as SQL Server
    participant FS as wwwroot/uploads
    participant DR as ExpenseDraftService

    TV->>UI: Chọn ảnh hoặc PDF chứng từ (ảnh lớn được nén ở trình duyệt, tối đa 20 file)
    UI->>EC: POST /Expenses/ExtractOcrBatch
    EC->>AI: CachedOcrService (bỏ qua AI nếu ảnh đã có trong đệm)
    AI-->>UI: Gợi ý trường, hoặc IsFallback để nhập tay
    UI->>EC: POST /Expenses/SaveDraft (tự lưu nháp)
    EC->>DR: SaveAsync (ảnh vào App_Data/drafts)
    TV->>UI: Kiểm tra, sửa, gửi
    UI->>EC: POST /Expenses/Create
    EC->>EC: RequireMember
    EC->>WS: SubmitAsync
    WS->>DB: Kiểm tra dự án, SubmissionsOpen
    WS->>DR: Mở ảnh nháp (nếu có DraftId)
    WS->>FS: Lưu file, dùng lại file đã có cùng mã băm
    WS->>DB: Thêm Expense Pending, AuditLog submitted
    WS->>WS: CheckAndNotifyAsync, AnomalyRules
    WS->>DB: Cập nhật Risk, thêm LeadNotification và AuditLog flagged nếu có cảnh báo
    WS->>DB: Thêm TrackingToken
    WS->>DR: Xóa nháp và thư mục ảnh
    WS-->>EC: ExpenseId
    EC-->>UI: Redirect /Expenses/Submitted?token=tk_...
```

Một số hành vi cần biết:

- `Category` và `FundingSource` nhập tự do, hệ thống không bắt phải khớp hạng mục hay nguồn tài trợ của dự án. Giao dịch có hạng mục lạ vẫn nhận, và bị luật `category_unknown` cảnh báo.
- Giao dịch nộp từ giao diện luôn bắt đầu ở "Chờ duyệt", kể cả khoản thu.
- Trang nộp không còn tự chặn file trùng. Bộ nhớ trình duyệt (`localStorage`) không còn lưu mã băm; trong cùng một lần nộp, file giống hệt nhau chỉ được giữ một bản.

### Nháp giao dịch trên server

Trước khi bấm "Gửi", trạng thái form được lưu vào bảng `ExpenseDrafts` (xem [co-so-du-lieu.md](co-so-du-lieu.md#expensedrafts-expensedraft)), để tắt trình duyệt hoặc đổi máy không mất dữ liệu. Nháp **không phải** `Expense`, nên không lọt vào sổ, báo cáo, cảnh báo hay cổng công khai.

- **Tự lưu**: ngay khi quét xong (hoặc vào chế độ nhập tay), rồi 1,5 giây sau mỗi lần sửa trường (debounce). Lần đầu tạo nháp, URL đổi thành `/Expenses/Create?projectId=..&draftId=..`. Mỗi lần lưu gửi trạng thái form (trường, từng thẻ hóa đơn với ô, món, mục đã xác nhận và trạng thái OCR của nó, từng ảnh chuyển khoản) và chỉ tải lên những ảnh chưa có trên server; kèm danh sách `keep` (tên file nháp còn dùng) với `pruneFiles=true` nên ảnh của thẻ / ảnh chuyển khoản đã xóa hoặc đã đổi bị xóa khỏi nháp và khỏi đĩa. Khi mở lại, mỗi file được ghép với thẻ theo SHA-256, file không thẻ nào dùng nữa (mồ côi) bị bỏ qua. Nháp cũ (một bộ ô gộp) mở lại thành các thẻ chưa có ô và đọc lại bằng bộ đệm. Trang hiện "Đang lưu nháp…" / "Đã lưu nháp lúc HH:mm" / thông báo lỗi.
- **Ảnh nháp** nằm ở `App_Data/drafts/{draftId}`, ngoài `wwwroot`, tên file là GUID; chỉ chủ nháp xem được qua `GET /Expenses/DraftFile`. Chỉ nhận ảnh hoặc PDF.
- **Mở lại**: "Giao dịch của tôi" có mục "Đang nhập dở" (mọi dự án của người dùng) với "Tiếp tục" và "Xóa nháp". Mở nháp khôi phục trường, kết quả OCR, mục xác nhận và ảnh, không gọi lại AI.
- **Giới hạn** (hằng số ở `ExpenseDraftService`): tối đa 10 nháp mỗi người (tạo nháp thứ 11 báo lỗi, yêu cầu xóa nháp cũ), tối đa 60 MB ảnh mỗi nháp, giữ 60 ngày kể từ lần cập nhật cuối.
- **Nộp thành công**: `SubmitAsync` nhận `DraftId`, ghép ảnh nháp vào danh sách file như vừa tải lên (qua `SaveFilesAsync`), rồi xóa nháp và thư mục ảnh (ảnh nháp mà thẻ / `TransferHashes` của form không còn nhắc tới bị bỏ, file đã gửi kèm form được ưu tiên). Nộp ở chế độ "Không có minh chứng" bỏ qua ảnh còn trong nháp. Nộp lỗi thì quay lại form với nháp còn nguyên.
- **Dọn nháp**: `ExpenseDraftService.CleanupAsync` xóa nháp quá hạn và thư mục mồ côi, chạy cơ hội khi lưu nháp hoặc mở "Giao dịch của tôi", tối đa mỗi giờ một lần mỗi tiến trình (mốc thời gian lưu trong biến tĩnh).

## Duyệt giao dịch

Người có quyền duyệt (Trưởng dự án, Người duyệt, hoặc quản trị) mở `/Expenses/Details/{id}`, xem chứng từ, cảnh báo của luật và nhật ký truy vết, rồi chọn một trong ba quyết định qua `POST /Expenses/Decide/{id}` (tham số `decision`):

| `decision` | Trạng thái mới | Ghi chú mặc định nếu để trống |
|---|---|---|
| `approve` | Đã ghi nhận (`Recorded`) | "Người phụ trách đã kiểm tra và chấp nhận khoản chi" (hoặc "khoản thu") |
| `more` | Cần bổ sung (`NeedsMore`) | "Vui lòng bổ sung ảnh rõ hơn để người phụ trách kiểm tra." |
| `reject` | Đã từ chối (`Rejected`) | "Giao dịch không thuộc phạm vi dự án." |

`DecideAsync` lưu `ReviewNote`, `ReviewedByName`, `ReviewedByUserId`, `ReviewedAt` và ghi nhật ký `approved`, `needs_more` hoặc `rejected`. Người xem (`viewer`) không có quyền: action chuyển lại trang chi tiết kèm thông báo.

Chỉ giao dịch **Đã ghi nhận** được tính vào số "đã chi", "đã thu", ngân sách hạng mục, báo cáo, cổng công khai và chatbot công khai. Giao dịch chờ duyệt và cần bổ sung hiện trong hàng chờ; giao dịch bị từ chối không tính vào sổ.

Màn hình chi tiết chỉ hiện bảng quyết định khi giao dịch còn ở "Chờ duyệt" hoặc "Cần bổ sung". Phía server `DecideAsync` không kiểm tra trạng thái hiện tại, nên ràng buộc này nằm ở giao diện.

## Nộp bổ sung

Khi giao dịch ở "Cần bổ sung", người nộp thấy ghi chú của người duyệt và nút "Gửi lại ảnh" trong `/Expenses/MyExpenses`. Từ đó vào `/Expenses/Resubmit/{id}` để chọn thêm file; mỗi file chọn là hóa đơn hay chuyển khoản. Nhận ảnh (JPG, PNG, WebP…) và PDF (PDF chỉ là hóa đơn, mỗi file tối đa 20 MB; không OCR PDF ở bước này, chỉ lưu và hiển thị như PDF của form nộp chính); `EvidenceKinds` của giao dịch được cập nhật như lúc nộp (có `transfer` khi thêm ảnh chuyển khoản, `invoice` / `invoice_pdf` khi thêm hóa đơn). Người ngoài (không đăng nhập) nộp bổ sung ở `/track/{token}/bo-sung` từ trang theo dõi.

`WigoUiService.ResubmitAsync`:

- Chỉ chạy khi `Status = NeedsMore`; trạng thái khác bị từ chối.
- Lưu file mới (cùng `SaveFilesDetailedAsync`: file trùng nội dung dùng lại file đã có), bỏ file trùng sha với hóa đơn, chuyển khoản hoặc `EvidenceUrls` sẵn có, nối vào `EvidenceUrls`; file cũ được giữ để người duyệt đối chiếu.
- Mỗi file mới tạo một dòng `ExpenseInvoice` hoặc `ExpenseTransfer` (theo lựa chọn `kinds`), điền từ bộ đệm OCR nếu có (không gọi AI lúc nộp bổ sung): người bán, số hóa đơn, ngày, số tiền; chuyển khoản thêm người chuyển/người nhận và kết quả kiểm chứng từ.
- Đặt lại `Status = Pending` và bỏ cờ `NoEvidence` nếu có.
- Ghi nhật ký `resubmitted` và chạy lại luật cảnh báo (`CheckAndNotifyAsync`) với kiểu `resubmitted`.

Người được phép nộp bổ sung là: tài khoản đã tạo giao dịch, trình duyệt giữ mã theo dõi của giao dịch trong cookie `wigo_tracks`, hoặc người quản lý có quyền duyệt (`CanApprove`) ở đúng dự án của giao dịch, hoặc `Admin`; ở `/Expenses/Resubmit` vẫn phải đăng nhập bằng số điện thoại để có role `Member`. Người giữ mã theo dõi dùng thẳng `/track/{token}/bo-sung`, không cần đăng nhập. Ghi chú duyệt cũ (`ReviewNote`) không bị xóa khi nộp bổ sung.

## Trạng thái giao dịch

```mermaid
stateDiagram-v2
    state "Chờ duyệt (Pending)" as Pending
    state "Cần bổ sung (NeedsMore)" as NeedsMore
    state "Đã ghi nhận (Recorded)" as Recorded
    state "Đã từ chối (Rejected)" as Rejected

    [*] --> Pending : Thành viên nộp (SubmitAsync)
    Pending --> Recorded : Decide approve
    Pending --> NeedsMore : Decide more
    Pending --> Rejected : Decide reject
    NeedsMore --> Pending : Resubmit
    NeedsMore --> Recorded : Decide approve
    NeedsMore --> Rejected : Decide reject
    Recorded --> [*]
    Rejected --> [*]
```

Sơ đồ là luồng mà giao diện cho phép. Về mặt code, `ResubmitAsync` đã kiểm tra trạng thái nguồn (chỉ `NeedsMore`), còn `DecideAsync` không kiểm tra trạng thái nguồn, và nhóm action cũ `Edit`/`Review` của `ExpensesController` có thể đặt bất kỳ trạng thái nào (xem [Giới hạn hiện tại](cau-hinh-trien-khai.md#giới-hạn-hiện-tại)).

## Vòng đời dự án

| Bước | Thao tác | Kết quả |
|---|---|---|
| Tạo | `POST /Projects/Create` | Dự án có `Status = Preparing` ("Chuẩn bị"), `PublicEnabled = false`, `SubmissionsOpen = false`, ngân sách `Budget` theo form, ngưỡng duyệt mặc định 5.000.000. Người tạo được thêm làm Trưởng dự án (`ProjectMember` `owner`, nếu tài khoản có email). Ghi nhật ký `project_created`. |
| Thiết lập | `AddCategory`, `AddFundingSource`, `Edit` | Thêm hạng mục ngân sách, nguồn tài trợ; đổi tên nguồn tài trợ (`RenameFundingSource`, nút bút chì ở tab Ngân sách: khoản chi lưu TÊN nguồn nên mọi khoản chi của dự án mang tên cũ đổi theo trong cùng lần lưu; tên trùng nguồn khác của dự án bị từ chối); sửa tên, thời gian, ngưỡng duyệt. Nhật ký `category_added`, `funding_added`, `funding_renamed`, `project_updated`. |
| Mở nhận chứng từ | `POST /Projects/SetSubmissions` | Bật/tắt `SubmissionsOpen` (link nộp và mã QR). Nhật ký `submissions_on`/`submissions_off`. |
| Công khai | `POST /Projects/SetPublic`, `RegeneratePublicLink`, `SetPortalSections`, `SetListedOnOrgPage` | Bật/tắt `PublicEnabled` (mặc định tắt). Công tắc riêng "Hiện trên trang tổng hợp" (`ListedOnOrgPage`, mặc định tắt, 1w42) quyết định dự án và link `/p/…` có xuất hiện trên trang công khai `/org` hay không; chỉ có tác dụng khi cổng bật. Link cổng là `/p/{token}` (mã ngẫu nhiên, tạo lại được, link cũ ngừng). Khi tắt, người ngoài thấy trang "Offline", thành viên dự án đăng nhập thấy bản xem trước. Bật/tắt từng mục: hạng mục, khung dữ liệu công khai, sổ thu chi, kết quả hoạt động, Hỏi WIGO, tải PDF. Nhật ký `public_on`/`public_off`, `portal_link_regenerated`, `portal_sections`, `org_listed_on`/`org_listed_off`. |
| Che chứng từ (1w31) | `GET /Projects/{id}/Redactions`, trình che `/Projects/Redactions/{rid}` | Khoản duyệt xong tự công khai (`IsPublic`), người duyệt ẩn được ở trang chi tiết (cổng ghi "N khoản không công khai, tổng X"). Mỗi file của khoản công khai vào hàng "Chờ che"; Trưởng dự án / Người duyệt kéo ô che (PDF tách trang bằng pdf.js) rồi xác nhận, hoặc chọn "Không cần che" (vẫn xuất lại ảnh sạch metadata; ở bộ lọc "Chờ che" có ô tick và nút "Đánh dấu Không cần che" cho nhiều dòng một lúc: server tự đọc file gốc và chạy cùng luồng lưu, dòng PDF phải mở từng dòng vì chỉ trình duyệt tách được trang) / "Không công khai file này". Nút "Gợi ý bằng AI" (chỉ hiện khi model OCR mặc định có khóa) gửi ảnh từng trang cho AI, thêm ô che viền vàng nét đứt để người duyệt sửa rồi tự xác nhận; hiện chi phí ước tính, không tự lưu. Xóa giao dịch / dự án thì xóa luôn ảnh đã che ở `/uploads/redacted/`. Cổng chỉ hiện ảnh đã xuất lại; file chưa xử lý thì khoản vẫn hiện số tiền, ảnh ghi "đang được che". Nhật ký `redacted`, `redaction_not_needed`, `redaction_not_public`, `redaction_reset`, `redaction_ai_suggest`, `expense_public`/`expense_hidden`. |
| Phân quyền | `AddMember`, `ChangeMemberRole`, `RemoveMember` | Quản lý `ProjectMember` (5 vai trò: Trưởng dự án, Người duyệt, Người xem, Thành viên nộp, Nhà tài trợ). Thêm bằng email hoặc số điện thoại của người ĐÃ có tài khoản (chưa có tài khoản thì từ chối, mời qua link); tài khoản chỉ đăng nhập bằng số điện thoại (`Member`) chỉ được Thành viên nộp / Nhà tài trợ. Nhật ký `access_granted`/`access_changed`/`access_removed`. Thành viên chỉ nộp được vào dự án mà mình có vai trò từ Thành viên nộp trở lên (xem [xac-thuc-phan-quyen.md](xac-thuc-phan-quyen.md#cổng-nộp-chứng-từ-khu-thành-viên)). |
| Link mời, yêu cầu tham gia | `CreateInvite`, `RevokeInvite`, `GET/POST /Join/{token}`, `ApproveJoin`, `RejectJoin` | Trưởng dự án tạo link mời (vai trò, nhãn, hạn, số yêu cầu tối đa); người mới mở `/Join/{token}`, đăng nhập/đăng ký rồi gửi yêu cầu; mọi yêu cầu chờ Trưởng dự án duyệt (chọn vai trò trong phạm vi tài khoản được phép) hoặc từ chối. Nhật ký `invite_created`/`invite_revoked`/`join_requested`/`join_approved`/`join_rejected`. |
| Vô hiệu hóa thành viên | `DisableMember`, `EnableMember` | Chọn lý do (gian lận / không còn tham gia / khác + ghi chú). Mất quyền ngay, không gửi lại yêu cầu được, không gỡ được dòng; giao dịch cũ hiện nhãn "Người nộp đã bị vô hiệu hóa", giao dịch đang chờ duyệt bị giữ (không duyệt được, từ chối / bổ sung vẫn được). Nhật ký `member_disabled`/`member_enabled`. |
| Đóng sổ, lưu trữ | `POST /Projects/ToggleArchive` | `Status = Closed`, `IsArchived = true`, `ArchivedAt` = bây giờ. Dự án ngừng nhận giao dịch mới (`SubmitAsync` từ chối dự án đã lưu trữ); báo cáo và cổng công khai vẫn hoạt động. Nhật ký `project_archived`. |
| Mở lại | `POST /Projects/ToggleArchive` lần nữa | `Status = Active`, `IsArchived = false`, `ArchivedAt = null`. Cờ `SubmissionsOpen` và `PublicEnabled` giữ nguyên như trước khi lưu trữ. Nhật ký `project_reopened`. |
| Xóa | `POST /Projects/Delete` | Xóa thật dự án và các dòng phụ thuộc (xem [co-so-du-lieu.md](co-so-du-lieu.md#hành-vi-khi-xóa-và-index)). |

Nhãn trên giao diện: `Active` "Đang chạy", `Preparing` "Chuẩn bị", `Closed` hoặc `IsArchived` "Đã lưu trữ". Chuyển từ "Chuẩn bị" sang "Đang chạy" không có thao tác riêng: trong code chỉ `ToggleArchive` (lưu trữ rồi mở lại) đặt `Status = Active`. Một dự án "Chuẩn bị" vẫn nhận giao dịch và công khai bình thường miễn là hai cờ trên đã bật.

## Đối chiếu với AI
Khi nộp (và khi nộp bổ sung), `WigoUiService` băm SHA-256 từng file chứng từ (cả file tải lên lẫn file lấy từ nháp), tra `OcrCacheEntries` qua `ICachedOcrService.LookupByHashAsync` (không gọi AI, lấy bản mới nhất bất kể model) và lưu kết quả cùng bảng so sánh vào `ExpenseInvoices.OcrData` của TỪNG hóa đơn (chỉ dựng từ file của hóa đơn đó; `Expense.OcrData` cấp giao dịch chỉ còn cho giao dịch không có hóa đơn, dạng JSON ở [co-so-du-lieu.md](co-so-du-lieu.md)). Số tiền ảnh chuyển khoản nằm ở `ExpenseTransfers.Amount`. Số liệu AI không đi qua trình duyệt nên người nộp không sửa được. Trang chi tiết giao dịch (`Expenses/Details`, chỉ người có quyền xem dự án) hiện bảng "AI đọc / Người nộp ghi"; dòng lệch được tô màu cảnh báo, dòng thiếu dữ liệu hiện "—".

| Trường | Quy tắc khớp |
|---|---|
| Số tiền | Bằng đúng (không dung sai) số tiền của bất kỳ file nào có số tiền. |
| Ngày | Cùng ngày lịch (bỏ giờ). |
| Đơn vị bán | Chuẩn hóa (chữ thường, bỏ dấu, gộp khoảng trắng) rồi bằng nhau hoặc chứa nhau. |
| Số hóa đơn | Chuẩn hóa, bỏ ký tự không phải chữ/số và số 0 đứng đầu rồi bằng nhau. |
| Giảm giá | Bằng đúng số tiền giảm AI đọc; null khi một bên không có giảm giá. Chỉ để hiển thị, không tạo cảnh báo. |

Không có kết quả AI (OCR lỗi, nhập tay, giao dịch cũ): trang chi tiết hiện "Không có kết quả AI để so". Chỉ số tiền lệch tạo cảnh báo `ocr_mismatch` (kèm lý do người nộp ghi, 1w29); `subtotal` và `adjustmentsTotal` (1w29) chỉ hiển thị trong bảng đối chiếu; "Người nộp đã sửa sau khi AI điền" chỉ để hiển thị.

**Hóa đơn tổng quát (1w29, đợt 1: phía server).** Dữ liệu hóa đơn mô tả được mọi loại hóa đơn: mỗi món có thể có giảm giá riêng, `vatRate` và `lineTotal`; `ExpenseInvoices.AdjustmentsJson` là mảng có thứ tự các dòng điều chỉnh có dấu (`discount`, `fee`, `tax`, `other`; ví dụ nhiều voucher kiểu Shopee, freeship, phí vận chuyển, phí dịch vụ 5%, VAT 8% cộng thêm hoặc đã gồm, tip, làm tròn). Dạng JSON ở [co-so-du-lieu.md](co-so-du-lieu.md#expenseinvoices-expenseinvoice); công thức và luật kiểm tra ở `Services/Rules/InvoiceMath.cs`. Giá được coi là ĐÃ GỒM VAT trừ khi hóa đơn ghi VAT in riêng và cộng thêm (`included=false`). Prompt OCR (`RouterAiService`) yêu cầu model trả `items[].discounts/vatRate/lineTotal`, `adjustments[]` kèm ví dụ, `subtotal` in trên hóa đơn và `totalAmount`; model chỉ trả `discount` kiểu cũ thì được đổi thành một dòng giảm giá. `lineTotal` giữ dấu: dòng trả hàng có thành tiền ÂM (đơn giá của món cũng âm), được cộng vào tạm tính như số âm; khi nộp, `CardItems` giữ thành tiền âm và đổi đơn giá sang âm để khớp (các giảm giá món vẫn là độ lớn dương). Với ảnh chuyển khoản / ví điện tử, `merchantName` là tên người nhận (thiếu thì lấy `receiver.name` ngay lúc đọc kết quả AI) và `invoiceNumber` là mã giao dịch / mã tham chiếu; với ảnh chụp app giao hàng, gọi xe, mua sắm là mã đơn / mã chuyến. Kết quả gửi về trình duyệt có thêm `adjustments` và các trường của món, đồng thời vẫn điền `subtotal` (tạm tính in trên hóa đơn, thiếu thì tổng thành tiền các món) và `discountAmount`/`discountNote` (= −Σ dòng giảm giá) để JS cũ chạy tiếp. Khi nộp, lần gửi chỉ có `DiscountAmount`/`DiscountNote` được quy đổi thành một dòng `discount` trong `AdjustmentsJson`; hai cột giảm giá của `ExpenseInvoices` đã bị xóa (đợt 3, migration `DropInvoiceDiscountColumns`; `Subtotal` giữ nghĩa "tạm tính in trên hóa đơn"). Đợt 3 hiển thị dữ liệu mới ở mọi nơi: trang duyệt (`Views/Shared/_InvoiceBreakdown.cshtml`: bảng món có đơn giá, giảm giá món, VAT %, thành tiền, dòng lệch được tô; danh sách điều chỉnh theo thứ tự, thuế đã gồm ghi "không cộng"; tạm tính → tổng so với số tiền hóa đơn; lý do sửa số tiền), Excel, PDF, cổng công khai và chatbot (các mục tương ứng bên dưới).

**Giảm giá (1w21).** Prompt OCR yêu cầu `totalAmount` là số cuối cùng đã trả sau mọi giảm giá, `subtotal` là tiền hàng trước giảm và `discount` ({ amount, description }). Form nộp có ba ô "Tạm tính", "Giảm giá", "Ghi chú giảm giá" (OCR điền, người nộp sửa được; lưu vào `Expense.Subtotal/DiscountAmount/DiscountNote`) và cảnh báo phía trình duyệt khi tổng các món trừ giảm giá lệch tổng tiền (không chặn gửi). Trang chi tiết hiện chi tiết món, điều chỉnh và tổng trong thẻ từng hóa đơn (giao dịch không có hóa đơn: Tạm tính / Giảm giá dưới bảng món cấp giao dịch). Từ 1w29, giảm giá của hóa đơn nằm ở `AdjustmentsJson`.

## Cảnh báo bất thường

`Services/Rules/AnomalyRules.cs` là bộ luật thuần, không dùng AI. Mỗi cảnh báo nêu rõ số liệu đã dùng để bạn đối chiếu với sổ.

Khi nào luật chạy:

- Mỗi lần dựng trang dự án hoặc trang chi tiết giao dịch, hệ thống tính lại cảnh báo trên dữ liệu hiện tại (không lưu).
- Ngay sau khi nộp và nộp bổ sung (`CheckAndNotifyAsync`): cập nhật `Expense.Risk`, và nếu có cảnh báo mức `high` hoặc `medium` thì tạo một `LeadNotification` (tiêu đề `UII-xxxx · <cảnh báo đầu tiên>`, kèm "(+n)" nếu còn n cảnh báo khác, mức `high` nếu có ít nhất một cảnh báo `high`, ngược lại `medium`) và một dòng nhật ký `flagged` do "Luật cảnh báo WIGO" ghi. Mức `info` chỉ hiện trên trang chi tiết, không tạo thông báo.

Phạm vi so sánh: mọi giao dịch khác của cùng dự án có trạng thái khác "Đã từ chối", tính cả giao dịch chưa duyệt. Giao dịch đã bị từ chối không được đánh giá cũng không dùng làm mẫu so sánh. Số hóa đơn và tên đơn vị được chuẩn hóa trước khi so (bỏ khoảng trắng hai đầu, in hoa; `—` và `-` coi như rỗng).

Ngưỡng là hằng số trong `AnomalyRules` (chỉ ngưỡng duyệt cấu hình theo từng dự án).

| Mã | Tên hiển thị | Điều kiện | Áp dụng | Mức |
|---|---|---|---|---|
| `no_evidence` | Không có chứng từ | Giao dịch nộp qua "Không có minh chứng". | Thu, chi | `high` |
| `duplicate` | Nghi trùng giao dịch | Tính theo TỪNG hóa đơn của giao dịch (1w23 đợt 3), so với hóa đơn của các giao dịch khác trong dự án: trùng đủ mã số thuế + ký hiệu + số hóa đơn; hoặc trùng số hóa đơn (khi mã số thuế/ký hiệu không mâu thuẫn và người bán cùng tên hoặc một bên thiếu); hoặc trùng đồng thời số tiền, loại thu/chi, ngày hóa đơn và người bán (bỏ qua nếu hai bên có số hóa đơn khác nhau). Lý do ghi "Hóa đơn N: …" khi giao dịch có từ 2 hóa đơn. Giao dịch không có hàng hóa đơn dùng hóa đơn tổng hợp từ cột cũ (số tiền, ngày giao dịch). Mỗi hóa đơn chỉ báo giao dịch trùng đầu tiên tìm thấy. | Thu, chi | `high` |
| `not_document` | Có thể không phải chứng từ | File hóa đơn / chuyển khoản bị AI (`DocumentCheckService`, 1w33) xếp loại "ảnh khác" hoặc ít giống bằng chứng thanh toán; lý do ghi tên file và hai xác suất. Không chặn nộp (người nộp đã thấy cảnh báo vàng trên thẻ file). | Thu, chi | `medium` |
| `transfer_party_mismatch` | Người nhận chuyển khoản khác người bán | Ảnh chuyển khoản có tên người nhận (AI đọc, 1w25) không khớp tên người bán trên hóa đơn, tên người nhận hoàn tiền hay tên chủ tài khoản hoàn; so khớp lỏng (chứa nhau hoặc chung ít nhất nửa số từ). Không tạo thông báo cho trưởng tài chính. | Chi | `info` |
| `ocr_mismatch` | Số tiền khác AI đọc | Với từng hóa đơn: số tiền ghi trên hóa đơn không bằng số tiền AI đọc từ chính file hóa đơn đó (`ExpenseInvoices.OcrData`; xem [Đối chiếu với AI](#đối-chiếu-với-ai)). Lý do nêu thêm lý do sửa người nộp ghi (`ExpenseInvoices.AmountEditReason`, "không ghi lý do" khi trống; 1w29). Ngày, đơn vị, số hóa đơn lệch không tạo cảnh báo. Lý do ghi "Hóa đơn N: …" khi có từ 2 hóa đơn. | Thu, chi | `high` |
| `evidence_amount_mismatch` | Chuyển khoản lệch số tiền giao dịch | Giao dịch có ít nhất 1 ảnh chuyển khoản, MỌI ảnh đã đọc được số tiền (> 0), và tổng các ảnh chuyển khoản khác số tiền giao dịch (= tổng hóa đơn). Ví dụ "Chuyển khoản 110.000.000₫ ≠ tổng hóa đơn 100.000.000₫". Có ảnh chưa đọc được số tiền thì không cảnh báo. Thay luật 1w9 cũ; chỉ giao dịch cũ không có hàng hóa đơn lẫn ảnh chuyển khoản còn dùng `OcrComparison.EvidenceAmountConflict` trên `OcrData` cấp giao dịch (tên hiển thị "Chứng từ lệch số tiền nhau"). Trình duyệt cũng hiện cảnh báo không chặn cạnh dòng tổng chuyển khoản. | Thu, chi | `medium` |
| `items_mismatch` | Tổng món không khớp | Với từng hóa đơn, `InvoiceMath.Check` (1w29): (a) từng món có `lineTotal` in trên hóa đơn mà số lượng × đơn giá − giảm giá của món lệch; (b) tạm tính in trên hóa đơn ≠ tổng thành tiền các món; (c) tổng các món + các dòng điều chỉnh (`AdjustmentsJson`; VAT đã gồm trong giá không cộng) ≠ số tiền hóa đơn; (d) không có món nhưng có `Subtotal`: `Subtotal` + điều chỉnh ≠ số tiền hóa đơn (thay phép `Subtotal` − giảm giá cũ); (e) dòng điều chỉnh sai dấu (giảm giá dương, phí/thuế âm) hoặc giảm giá món ghi số âm. Các phát hiện của một hóa đơn ghép thành MỘT cảnh báo. Dung sai 1₫ mỗi đơn vị (tối đa 1.000₫) chỉ áp dụng khi phép tính đi qua đơn giá (món chưa có `lineTotal`); các phép còn lại so đúng. Bỏ qua phần món khi mọi món có đơn giá 0 và không có `lineTotal`. Lý do ghi "Hóa đơn N: …" khi có từ 2 hóa đơn. | Thu, chi | `medium` |
| `duplicate` | Chứng từ trùng file | Một file chứng từ có cùng SHA-256 (tiền tố tên file lưu `{sha256}_...`) với chứng từ của giao dịch khác còn tồn tại trong cùng dự án, kể cả giao dịch đã bị từ chối. Liệt kê tối đa 3 mã giao dịch trùng; không so sánh số tiền hay ngày. | Thu, chi | `high` |
| `budget_over` | Vượt ngân sách hạng mục | Hạng mục khớp tên (không phân biệt hoa thường) và có ngân sách > 0; tổng chi đã ghi nhận của hạng mục cộng khoản này lớn hơn ngân sách hạng mục. | Chi | `high` |
| `budget_near` | Sắp vượt ngân sách hạng mục | Như trên nhưng tổng không vượt, đạt từ 90% ngân sách hạng mục trở lên (`NearBudgetShare = 0.9`). | Chi | `medium` |
| `category_unknown` | Hạng mục ngoài ngân sách | Dự án có hạng mục, giao dịch có `Category` nhưng không khớp hạng mục nào (hoặc hạng mục khớp có ngân sách 0). | Chi | `medium` |
| `outlier` | Khoản lớn bất thường | Số tiền lớn gấp từ 3 lần (`OutlierFactor`) trở lên trung vị các khoản chi khác cùng hạng mục, và có ít nhất 3 khoản khác (`OutlierMinSamples`). | Chi | `medium` |
| `over_threshold` | Vượt ngưỡng duyệt | Số tiền lớn hơn hoặc bằng `ApprovalThreshold` của dự án (nếu ngưỡng > 0): cần người có quyền duyệt xác nhận. | Chi | `info` |
| `near_threshold` | Nhiều khoản sát ngưỡng duyệt | Khoản này nằm từ 85% (`NearThresholdShare`) đến dưới ngưỡng duyệt, và cùng người nộp có tổng cộng từ 3 khoản (`NearThresholdCount`, tính cả khoản này) trong cùng dải 85% đến dưới ngưỡng, với ngày giao dịch cách ngày của khoản này không quá 30 ngày (`NearThresholdWindowDays`) về hai phía. Dấu hiệu chia nhỏ khoản chi. | Chi | `high` |
| `round_vendor` | Lặp lại nhà cung cấp, số tiền tròn | Tính theo từng hóa đơn: số tiền hóa đơn là bội số của 100.000 (`RoundUnit`, tối thiểu 100.000), có người bán, và người bán đó xuất hiện tổng cộng từ 3 lần (`RoundVendorCount`, tính cả hóa đơn này) trên các hóa đơn có số tiền tròn của dự án. | Chi | `medium` |
| `out_of_period` | Chi/Thu ngoài thời gian chương trình | Ngày của TỪNG hóa đơn trước `StartDate` hoặc sau `EndDate` của dự án (mỗi mốc chỉ xét khi có giá trị); hóa đơn chưa có ngày lấy ngày giao dịch; giao dịch không có hóa đơn xét ngày giao dịch. Mỗi hóa đơn ngoài kỳ một cảnh báo, ghi "Hóa đơn N: …" khi có từ 2 hóa đơn. | Thu, chi | `medium` |

Cảnh báo mức `high` và `medium` được coi là "alert"; chatbot quản lý và chuông thông báo chỉ dùng alert. `Expense.Risk` lưu một mã rút gọn của alert đầu tiên (`duplicate`, `budget`, `category`, `missing`, hoặc chính mã luật).

## Chatbot tra cứu sổ

"Hỏi WIGO" (khung chat trong khu quản lý) và ô hỏi của cổng công khai dùng cùng `Services/Rules/LedgerQuery.cs`. Đây là bộ so khớp quy tắc, không phải AI: câu hỏi được chuẩn hóa (chữ thường, bỏ dấu, `đ` thành `d`), đối chiếu với tên hạng mục, đơn vị, nguồn tài trợ, tháng và một số ý định, rồi câu trả lời được tính từ sổ. Mỗi câu trả lời kèm các nhóm giao dịch, link chi tiết và link chứng từ.

| | Khu quản lý (`POST /api/Chat`) | Cổng công khai (`GET /p/{token}/ask?q=`) |
|---|---|---|
| Phạm vi giao dịch | Mọi trạng thái trừ "Đã từ chối" | Chỉ "Đã ghi nhận" và đang công khai |
| Điều kiện | Đăng nhập `FinanceLead`/`Admin` và có quyền với dự án | Dự án đang công khai |
| Cảnh báo luật | Có (nhóm theo cảnh báo đầu tiên) | Không |
| Link chứng từ | Trỏ thẳng đường dẫn file | Trang giao dịch `/p/{token}/e/{id}` (ảnh đã che) |
| Độ dài câu hỏi | Không giới hạn | Cắt còn 300 ký tự |

Thứ tự ý định (dừng ở ý định đầu tiên khớp):

1. Câu hỏi rỗng: trả lời mời hỏi và gợi ý sẵn.
2. Chỉ khu quản lý: "bất thường/cảnh báo/rủi ro/nghi/trùng/đáng ngờ/gian lận", "chờ duyệt/lâu nhất/chưa duyệt", "bổ sung", "báo cáo".
3. "Không có chứng từ/thiếu chứng từ/nhập tay".
4. Số hóa đơn (một từ trong câu hỏi trùng số hóa đơn của bất kỳ hóa đơn nào, từ 3 ký tự, bỏ ký tự khác chữ/số), rồi tên người bán xuất hiện trong câu hỏi. Cả hai tìm theo TỪNG hóa đơn (giao dịch nhiều hóa đơn có thể có nhiều người bán); giao dịch chưa có hàng hóa đơn dùng hóa đơn tổng hợp từ cột cũ. Giao dịch có từ 2 hóa đơn kèm danh sách "Hóa đơn N: người bán · số · ngày · tổng" trong câu trả lời. Sau bước tên người bán có bước nhãn điều chỉnh (1w29 đợt 3): câu hỏi chứa cả nhãn ("phí dịch vụ") hoặc một từ từ 5 ký tự trùng từ trong nhãn ("voucher") thì trả nhóm "Khớp điều chỉnh", câu trả lời nêu khoản khớp; mọi dòng giao dịch kèm các dòng "Điều chỉnh: nhãn ±số tiền" của hóa đơn.
5. Tên nguồn tài trợ: số tiền tài trợ, đã dùng, còn lại.
6. Tên hạng mục (khớp cả cụm hoặc từng từ).
7. Từ trong nội dung giao dịch hoặc tên mặt hàng (món của mọi hóa đơn).
8. "Lớn nhất/cao nhất", "gần đây/mới nhất", "còn lại/số dư/tồn quỹ/ngân sách".
9. Hỏi về thu/tài trợ, hoặc mặc định: chi theo hạng mục.

Câu có "tháng N" được lọc theo tháng của ngày giao dịch trước khi áp dụng ý định. Các từ khóa so khớp sau khi bỏ dấu nên một vài từ trùng nhau ("chờ" và "cho" cùng thành `cho`).

Khi người dùng đính kèm ảnh trong khung chat, `POST /api/Chat` không dùng `LedgerQuery` mà chuyển ảnh sang AI, xem [kien-truc.md](kien-truc.md#tích-hợp-ai).

## Báo cáo và watermark theo gói

Gói hiện tại đọc từ khóa `Wigo:Plan` lúc khởi động (`WigoPlan.Configure`): `Free`, `Pro` hoặc `Business`, không phân biệt hoa thường; giá trị khác hoặc để trống là `Free`. Gói chỉ quyết định watermark. Phân quyền theo dự án và nhật ký thao tác mở ở mọi gói.

- Gói `Free`: báo cáo xuất từ tab báo cáo dự án luôn có watermark.
- Gói `Pro`/`Business`: watermark tùy chọn bằng tham số `watermark` (mặc định `true`).

Watermark là chữ "WIGO · BẢN MIỄN PHÍ": nền chữ lớn trên mỗi trang PDF; với Excel là một dòng banner ở đầu mỗi sheet cộng chữ ở header/footer in.

| Báo cáo | Action | Dữ liệu | Watermark |
|---|---|---|---|
| "Báo cáo tài chính & tác động" (PDF) | `GET /Projects/ExportPdf/{id}` | Chỉ đã ghi nhận | Theo gói như trên |
| Sổ Thu · Chi và tổng hợp hạng mục (Excel) | `GET /Projects/ExportExcel/{id}` | Chỉ đã ghi nhận | Theo gói như trên |
| Báo cáo nhà tài trợ (trang HTML, logo, con dấu, chữ ký) | `GET /Projects/SponsorReport/{id}?sourceId=` | Khoản chi đã ghi nhận trả từ nguồn tài trợ đó | `Free` luôn có; `Pro`/`Business` theo tham số `watermark`, nếu không có tham số thì theo `OrganizationProfile.ReportWatermark` |
| Bảng kê Excel/PDF kiểu cũ | `GET /Reports/ExportExcel`, `GET /Reports/ExportPdf` | Mọi trạng thái, theo `projectId` | Không có watermark |
| PDF của cổng công khai | `GET /p/{token}/pdf` | Chỉ đã ghi nhận và công khai, có dòng số khoản ẩn | Không có watermark |

**Cấp hóa đơn (1w23 đợt 3).** Sổ giao dịch vẫn một dòng một giao dịch, sắp theo ngày cuối (`DateTo ?? TransactionDate`). Thêm cấp hóa đơn: Excel dự án có sheet "Hóa đơn" (mã giao dịch, ngày hóa đơn, người bán, mã số thuế, ký hiệu, số hóa đơn, tạm tính in trên HĐ, Σ điều chỉnh, tổng, hạng mục, trạng thái, lý do sửa số tiền; một dòng mỗi hóa đơn, sắp theo ngày hóa đơn) cùng sheet "Điều chỉnh" (mỗi dòng điều chỉnh một dòng, số tiền có dấu) và sheet "Món" (mỗi món một dòng; 1w29 đợt 3); PDF dự án có mục "Hóa đơn của các giao dịch đã ghi nhận" (mã GD, ngày HĐ, người bán, số hóa đơn, tổng) và dưới bảng là các dòng điều chỉnh, tạm tính → tổng, lý do sửa số tiền của hóa đơn có điều chỉnh; báo cáo nhà tài trợ liệt kê từng hóa đơn dưới giao dịch có từ 2 hóa đơn; bảng kê Excel kiểu cũ (`Reports/ExportExcel`) cũng có sheet "Hóa đơn". Hiện các báo cáo chưa có bộ lọc kỳ; khi thêm, lọc cấp giao dịch theo ngày cuối và cấp hóa đơn theo ngày từng hóa đơn. PDF kiểu cũ (`Reports/ExportPdf`, `Portal/ExportPdf`) chỉ ở cấp giao dịch.

Hai báo cáo dự án (PDF, Excel) ghi nhật ký `report_exported` kèm gói và trạng thái watermark; các export kiểu cũ không ghi.

## Nhật ký thao tác và thông báo

### Nhật ký (`AuditLog`)

Bảng chỉ thêm, có ở mọi gói. Hiện ở trang tổng quan dự án ("Lịch sử thao tác", 30 dòng gần nhất) và ở trang chi tiết giao dịch ("Nhật ký truy vết", theo `ExpenseId`). Với giao dịch cũ chưa có dòng nhật ký, bước nộp và bước duyệt được dựng lại từ chính `Expense`.

| `Action` | Ghi khi |
|---|---|
| `submitted`, `resubmitted` | Nộp, nộp bổ sung |
| `approved`, `needs_more`, `rejected` | Quyết định duyệt |
| `flagged` | Luật cảnh báo phát hiện alert (người ghi: "Luật cảnh báo WIGO", role `system`) |
| `project_created`, `project_updated`, `project_archived`, `project_reopened` | Tạo, sửa dự án (và lưu logo/con dấu), lưu trữ, mở lại |
| `public_on`, `public_off`, `submissions_on`, `submissions_off` | Bật/tắt cổng công khai và nhận chứng từ |
| `category_added`, `funding_added`, `funding_renamed` | Thêm hạng mục, nguồn tài trợ |
| `access_granted`, `access_changed`, `access_removed` | Cấp, đổi, thu hồi quyền |
| `report_exported` | Xuất báo cáo dự án |

Mỗi dòng lưu tên người thực hiện, id tài khoản (nếu có), role (`member`, `lead`, `system`), IP và thời điểm UTC. Tên người thực hiện lấy từ tài khoản đăng nhập; với giao dịch không có tài khoản thì lấy tên người nộp do chính họ nhập.

### Thông báo (`LeadNotification`)

Chuông trên header khu quản lý (`NotificationsViewComponent`) hiển thị 20 thông báo mới nhất của các dự án mà người dùng được mở. `POST /Notifications/Read` đánh dấu đã đọc: một thông báo nếu có `id`, ngược lại là mọi thông báo chưa đọc trong các dự án đó. Thông báo chỉ sinh ra từ luật cảnh báo; không có thông báo cho sự kiện "có giao dịch mới" nói chung và không có email hay SMS.

## Hai loại link nộp chứng từ (1w1 đợt E)

- **Dài hạn (mỗi dự án một link, `/Expenses/Create?projectId=N`)**: chỉ thành viên đã duyệt (`WigoRoles.CanSubmit`, không bị vô hiệu hóa). Chưa đăng nhập → `MemberLogin` rồi quay lại; đăng nhập nhưng chưa là thành viên → trang mời gửi yêu cầu `submitter` (`RequestJoinAsync` không qua link mời), Trưởng dự án duyệt ở trang Chia sẻ. Link không cấp quyền nên không cần token riêng.
- **Ngắn hạn (`/g/{token}`, nhiều link mỗi dự án)**: Trưởng dự án hoặc Người duyệt tạo, bắt buộc nhãn + hạn (tối đa 30 ngày), tùy chọn tổng số lần, số lần mỗi số điện thoại, số tiền tối đa, tập hạng mục; thu hồi bất kỳ lúc nào. Người ngoài khai họ tên, số điện thoại di động VN, và nơi nhận hoàn tiền: ngân hàng (danh sách VietQR tĩnh `Helpers/VietQr.cs`) + số tài khoản 6-19 chữ số + tên chủ tài khoản (hoa, không dấu), hoặc tải ảnh QR để điền sẵn. Chỉ nộp khoản chi. Không có nháp trên server (mọi thứ ở trình duyệt đến lúc gửi). Sau khi nộp: trang thành công kèm `track/{token}` (mã `tk_` + 16 hex).
- Giới hạn kiểm ở server trong `SubmitLinkService`: một khóa tuần tự cho nộp của người ngoài + `UPDATE ... WHERE UseCount < MaxSubmissions` (hai lần nộp đồng thời không vượt tổng); lần nộp lỗi sau khi giữ lượt thì trả lượt. Cảnh báo bất thường chạy như với thành viên. Việc giữ giao dịch của thành viên bị vô hiệu hóa (đợt D) không áp dụng.
- Người duyệt thấy nhãn "Qua link: …" ở danh sách và trang duyệt; số tài khoản đầy đủ và số điện thoại chỉ ở trang duyệt của người có quyền duyệt; nơi khác che 4 số cuối. Trang theo dõi của người ngoài hiện trạng thái và tài khoản đã che.

## Hoàn tiền cho người ứng trước (1w30)

- **Khi nộp:** thành viên chọn "Chi bằng tiền quỹ" (mặc định) hoặc "Tôi ứng trước, cần hoàn" (`Views/Shared/_MemberRefund.cshtml`, `wwwroot/js/wigo-refund.js`). Chọn cần hoàn thì khai ngân hàng + số tài khoản + chủ tài khoản, hoặc tải ảnh QR để điền sẵn; quy tắc kiểm giống người ngoài (`Helpers/RefundAccount.cs` dùng chung). Khoản thu không có phần này. Người ngoài luôn cần hoàn. Nháp trên server (`SaveDraft`) lưu cả lựa chọn hoàn tiền và ngân hàng / số tài khoản / chủ tài khoản đã khai (khóa `refund` trong `formJson`; ảnh QR không lưu), mở lại nháp thì khôi phục.
- **Chỉ hoàn sau khi duyệt.** Trang duyệt (`Expenses/Details`, mục `#refund`) có trạng thái, số đã duyệt / đã hoàn / còn lại, mã VietQR dựng trong trình duyệt từ payload EMVCo của server (`VietQr.BuildPayload`: số tiền = phần còn lại, nội dung `WIGO HOAN GD-<id>`) và form "Ghi nhận lần hoàn": số tiền (≤ phần còn lại), ngày chuyển (không ở tương lai), ảnh hoặc PDF chuyển khoản bắt buộc, ghi chú. Hoàn được nhiều lần tới khi đủ; ghi sai thì xóa lần hoàn đó. Ghi nhận lần hoàn chạy trong một giao dịch có khóa dòng giao dịch (`UPDLOCK`) và đọc lại tổng đã hoàn trước khi ghi, nên hai người duyệt ghi cùng lúc không vượt số đã duyệt; người đến sau nhận thông báo "vượt số còn phải hoàn".
- **Tạm giữ:** người nộp bị vô hiệu hóa trong dự án (1w1 đợt D) thì không ghi nhận được lần hoàn mới, trạng thái "Tạm giữ" tới khi mở lại thành viên.
- **Hàng chờ:** `/Projects/{id}/Refunds` (tab "Hoàn tiền" kèm số khoản cần hoàn) lọc Cần hoàn / Tạm giữ / Chờ duyệt / Đã hoàn / Tất cả. Xóa giao dịch hoặc dự án thì xóa luôn chứng từ hoàn tiền (`/uploads/refunds/`) và ảnh QR tài khoản (`/uploads/refund-qr/`).
- **Người nộp** xem trạng thái, các lần hoàn và chứng từ hoàn qua link theo dõi `track/{token}`; số tài khoản luôn che. Thông tin ngân hàng và chứng từ hoàn không lên cổng công khai, báo cáo hay file xuất. Hoàn tiền không đổi số dư sổ quỹ (khoản chi đã ghi khi duyệt).

## Nhà tài trợ: khoản góp, quyền lợi, câu hỏi (1w32)

- **Báo khoản đã chuyển:** nhà tài trợ chọn nguồn của mình, nhập số tiền, ngày chuyển, đính ảnh / PDF chuyển khoản (bắt buộc) → `SponsorContributions` trạng thái `pending`, ghi nhật ký `sponsor_contribution_submitted` và thông báo cho người quản lý (chuông). Trưởng dự án / Người duyệt mở tab "Nhà tài trợ", xem chứng từ rồi **xác nhận**: trong một giao dịch SQL, dòng chỉ chuyển `pending → confirmed` khi còn đang `pending` (chặn bấm hai lần) và `FundingSources.Amount` được cộng đúng một lần; không tạo khoản thu vì `Received` đã gồm `FundingSource.Amount`. **Từ chối** bắt buộc nhập lý do. Cả hai đều ghi nhật ký và gửi thông báo riêng cho nhà tài trợ (`LeadNotifications.TargetUserId`, hiện ở đầu trang tổng hợp của họ).
- **Quyền lợi truyền thông:** người quản lý thêm / sửa `SponsorBenefits` cho từng nguồn (tên, mô tả, hạn, `planned` / `done`, file minh chứng ≤ 10 file, link minh chứng, cờ `IsPublic`). Nhà tài trợ thấy quyền lợi của các nguồn mình đại diện. Cổng minh bạch có mục `benefits` (mặc định TẮT, lưu dạng `on:benefits` trong `Projects.PortalHiddenSections`); khi bật chỉ hiện quyền lợi `IsPublic`.
- **Câu hỏi:** nhà tài trợ hỏi về một khoản đã ghi sổ từ dòng tiền → `SponsorQuestions`, thông báo người quản lý; người quản lý trả lời một lần ở tab "Nhà tài trợ", nhà tài trợ nhận thông báo và thấy câu trả lời. Huy hiệu tab = khoản góp chờ + câu hỏi chưa trả lời.
- **Xóa dự án:** xóa luôn câu hỏi, quyền lợi, khoản góp, liên kết nguồn, thông báo riêng và các file minh chứng đã tải lên.
- **Chứng từ cho nhà tài trợ:** khi dự án có ít nhất một thành viên nhà tài trợ đang hoạt động, mọi khoản đã ghi sổ có chứng từ (kể cả khoản không công khai hoặc cổng đang tắt) vào hàng chờ "Che chứng từ" (`RedactionService.SyncProjectAsync` chạy khi mở trang; khoản không công khai có nhãn "Chỉ nhà tài trợ xem"). Cho tới khi được che, nhà tài trợ thấy "Chứng từ đang được che"; cổng công khai vẫn chỉ hiện khoản `IsPublic`.

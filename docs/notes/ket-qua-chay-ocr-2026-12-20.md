---
tags: [topic, answer]
updated: 2026-12-20
sources: [raw/ocr-runs/2026-12-20/README.md, commit 0b0d333, commit 0a3eb8c]
---

# Kết quả hai lần chạy phòng thử OCR ngày 20/12/2026

Hai lần chạy 51 mẫu chuẩn × 4 model trên `/OcrLab` của production, cách nhau một lượt sửa đáp án, code và prompt. Dữ liệu thô: [raw/ocr-runs/2026-12-20/](raw/ocr-runs/2026-12-20/README.md). Các bảng dưới đây do `tools/ocr-runs/analyze.py` sinh từ chính các CSV đó (cách tái tạo ở `tools/ocr-runs/README.md`). Tóm tắt kết luận trước, so sánh giá và đặc tính model ở [so-sanh-model-ocr.md](so-sanh-model-ocr.md).

**Tóm tắt**
- Lần #1: 35–41/51 mẫu đúng toàn bộ, nhưng **phần lớn lỗi không phải do model**: 2 đáp án sai, 1 đáp án trái prompt, 1 lỗi code (mất dấu âm), 1 thiếu trong prompt (chuyển khoản, mã giao dịch / mã đơn).
- Lần #2 (sau khi sửa): Claude Haiku 5.5 **50/51**, GPT-6 Luna, DeepSeek V4.1 Flash và Qwen3.8 Flash đều **48/51**. Số tiền và ngày gần như đúng hết.
- Lỗi còn lại lẻ tẻ, hầu như không trùng giữa các model: cơ sở cho BACKLOG 1w45 (đọc chéo 2 model) và 1w46 (Tesseract + OpenCV).
- Số liệu theo dữ liệu: tổng chi phí thực tế mỗi lần 0,138 và 0,143 USD, so với ước tính 0,0803 USD của app (thấp hơn thực tế khoảng 1,7–1,8 lần).

## 1. Thiết lập

- Môi trường: `/OcrLab` trên production (Admin), bộ 51 mẫu chuẩn (`OcrSamples/standard`: 40 phiếu in, 8 chuyển khoản, 3 viết tay) × 4 model qua OpenRouter: `qwen/qwen3.8-flash`, `anthropic/claude-haiku-5.5`, `openai/gpt-6-luna`, `deepseek/deepseek-v4.1-flash`. 204 lời gọi mỗi lần.
- Chế độ `parallel`: tổng cộng 4 lời gọi cùng lúc (`OcrLab:MaxParallel`, không phải 4 lời gọi mỗi model), giới hạn 60 lời gọi/phút, trần chi phí 0,50 USD mỗi lần chạy, thời gian chờ mỗi lời gọi 60 giây.
- Thời gian: lần #1 từ 11:37:50 đến 11:44:10 (6 phút 20 giây); lần #2 từ 11:55:49 đến 12:02:29 (khoảng 6 phút 40 giây, tính từ kết quả đầu đến cuối).
- Chi phí: app ước tính **0,0803 USD** cho mỗi lần; thực tế **0,1379** (lần #1) và **0,1427** (lần #2) USD. Ước tính thấp hơn thực tế, có thể vì token ảnh thật nhiều hơn mức giả định (token vào ở lần #2: Claude khoảng 149 nghìn, ba model còn lại 102–107 nghìn); chưa kiểm tra nguyên nhân.
- Cờ đúng/sai (`*Correct`) là ảnh chụp lúc chạy do app tính (`Services/Rules/OcrScoring.cs`); đáp án mẫu lần #2 khác lần #1 ở 3 mẫu (#9, #13, #29).

## 2. Lần #1 (trước khi sửa)

| Chỉ số | deepseek-v4.1-flash | gpt-6-luna | claude-haiku-5.5 | qwen3.8-flash |
|---|---|---|---|---|
| Số lời gọi | 51 | 51 | 51 | 51 |
| Lỗi `parse` | 0 | 0 | 0 | 1 |
| Lỗi (tổng) | 0 | 0 | 0 | 1 |
| Amount đúng/chấm | 51/51 | 51/51 | 51/51 | 50/50 |
| Date đúng/chấm | 51/51 | 51/51 | 51/51 | 50/50 |
| Merchant đúng/chấm | 43/51 | 44/51 | 44/51 | 44/50 |
| Invoice đúng/chấm | 37/43 | 33/43 | 33/43 | 40/42 |
| Discount đúng/chấm | 51/51 | 51/51 | 50/51 | 50/50 |
| Subtotal đúng/chấm | 42/42 | 40/42 | 42/42 | 42/42 |
| Adjustments đúng/chấm | 50/51 | 49/51 | 49/51 | 49/50 |
| Items đúng/chấm | 38/39 | 38/39 | 38/39 | 38/39 |
| Mẫu đúng toàn bộ | **39**/51 | **37**/51 | **35**/51 | **41**/51 |
| Độ trễ p50 (s) | 3.3 | 4.0 | 4.0 | 13.5 |
| Độ trễ p90 (s) | 5.5 | 5.4 | 5.1 | 26.1 |
| Độ trễ lớn nhất (s) | 15.7 | 15.1 | 13.7 | 52.6 |
| Token vào (tổng) | 94,431 | 99,459 | 136,099 | 98,973 |
| Token ra (tổng) | 45,383 | 36,085 | 56,407 | 56,889 |
| Chi phí (USD) | 0.0265 | 0.0280 | 0.0418 | 0.0416 |

Tổng chi phí cả lần chạy: **0.1379 USD** (204 lời gọi).

Cột "đúng/chấm" chỉ tính lời gọi không lỗi; "Mẫu đúng toàn bộ" lấy mẫu số là 51 (lời gọi lỗi tính là chưa đúng). Qwen có điểm cao nhất (41/51) chủ yếu vì ít bị phạt ở Invoice (2 mẫu sai so với 6–10 ở ba model kia), không hẳn vì đọc tốt hơn, và chưa tính mẫu #45 hỏng JSON (xem dưới).

**Lời gọi lỗi**

| Mẫu | Model | ErrorKind | Thời gian (s) | Token ra |
|---|---|---|---|---|
| #45 | qwen3.8-flash | parse | 11.6 | 1086 |

Qwen #45: HTTP 200, 1086 token ra, nhưng nội dung không phải JSON hợp lệ; app không lưu nội dung trả về nên không xem lại được nguyên nhân (có thể bị cắt hoặc lẫn chữ ngoài JSON).

### 2.1. Lỗi hệ thống (không phải lỗi model)

Số trường bị chấm sai ở lần #1: Claude 21, GPT-6 Luna 22, DeepSeek 16, Qwen 10. Trong đó thuộc các nguyên nhân dưới đây: Claude 16, GPT-6 Luna 16, DeepSeek 15, Qwen 10, tức là phần lớn. Bốn nguyên nhân:

1. **Đáp án sai ở #13 và #29 (người bán).** Đáp án #13 ghi "Cửa hàng Thực phẩm Chế biến Phước Lộc", trên phiếu in "THỰC PHẨM PHƯỚC LỘC"; đáp án #29 ghi "Burger Corner Quận 1", trên phiếu in "BURGER CORNER Q.1". Cả 4 model trả đúng chữ in trên phiếu và cả 4 bị chấm sai.
2. **Đáp án #9 trái prompt.** Đáp án ghi dòng tip là kind `other`, nhưng prompt định nghĩa tip là `fee`. Cả 4 model trả `fee` ("Tip", 20.000) và cả 4 bị chấm sai ở Adjustments.
3. **Lỗi code ở #34 (hàng trả lại).** `ReadMoney` dùng `Math.Abs` nên dòng "Trả hàng: Quần jean" có thành tiền -250.000 bị lưu thành +250.000 (đối chiếu `ItemsJson` lần #1: `lineTotal` 250000, lần #2: -250000); `WigoUiService.CardItems` cũng bỏ `lineTotal` âm. Cả 4 model bị chấm sai Items (khớp 2/3, thừa 1).
4. **Chuyển khoản #42–49: prompt không đúng nhu cầu.** Prompt đặt người nhận vào `receiver.name`, để `merchant` rỗng, và không hỏi mã giao dịch. Kết quả: Merchant và Invoice của 8 mẫu chuyển khoản sai hàng loạt (mỗi model sai Merchant ở 6–8 mẫu và Invoice ở 2–10 mẫu, phần lớn nằm ở #42–49). DeepSeek còn lấy tên ngân hàng làm người bán ở #43 ("Ngân hàng Bình Minh") và #45 ("Ngân hàng TMCP Sao Mai").

### 2.2. Lỗi thật của từng model (sau khi loại bốn nguyên nhân trên)

| Model | Trường sai còn lại | Ghi chú |
|---|---|---|
| Claude Haiku 5.5 | #11 Adjustments và Discount; #37, #38, #40 Invoice | #11 (ảnh mờ): bịa dòng "Khuyến mãi" -3.000 mà phiếu không có. #37 (app giao đồ ăn), #38 (sàn TMĐT), #40 (taxi): để trống mã đơn / mã chuyến |
| GPT-6 Luna | #37, #38, #40 Invoice; #40 Subtotal và Adjustments; #44 Subtotal | #40 (taxi): chỉ giữ 1/3 dòng điều chỉnh, tạm tính 118.000 thay vì 86.000. #44: để trống tạm tính |
| DeepSeek V4.1 Flash | #40 Invoice | Chỉ một trường |
| Qwen3.8 Flash | không có | 50 mẫu đọc được đều đúng sau khi loại các nguyên nhân hệ thống; riêng #45 trả JSON hỏng nên mất cả mẫu |

Nhiều lỗi Invoice (#37/#38/#40) do prompt chưa yêu cầu mã đơn / mã giao dịch; sang lần #2 prompt đã hỏi nên các lỗi này mất (xem 4), nhưng đây chỉ là suy luận từ hai lần chạy, chưa tách riêng.

<details>
<summary>Danh sách mẫu nhiều model cùng sai một trường ở lần #1</summary>

Từ 2 model trở lên cùng sai một trường trên một mẫu → **nghi đáp án / cách chấm / prompt** hơn là lỗi model. Cột cuối cho biết các model có trả cùng một giá trị hay không.

| Mẫu | Trường | Số model sai | Model | Đáp án | Giá trị model trả |
|---|---|---|---|---|---|
| #9 | Adjustments | 4/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash, qwen3.8-flash | `[{"kind":"other","amount":20000}]` | cùng giá trị: claude-haiku-5.5=`[{"kind":"fee","label":"Tip","amount":20000,"rate":null,"included":null}]`; gpt-6-luna=`[{"kind":"fee","label":"Tip","amount":20000,"rate":null,"included":null}]`; deepseek-v4.1-flash=`[{"kind":"fee","label":"Tip","amount":20000,"rate":null,"included":null}]`; qwen3.8-flash=`[{"kind":"fee","label":"Tip","amount":20000,"rate":null,"included":null}]` |
| #13 | Merchant | 4/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash, qwen3.8-flash | `Cửa hàng Thực phẩm Chế biến Phước Lộc` | cùng giá trị: claude-haiku-5.5=`THỰC PHẨM PHƯỚC LỘC`; gpt-6-luna=`THỰC PHẨM PHƯỚC LỘC`; deepseek-v4.1-flash=`THỰC PHẨM PHƯỚC LỘC`; qwen3.8-flash=`THỰC PHẨM PHƯỚC LỘC` |
| #29 | Merchant | 4/4 | gpt-6-luna, claude-haiku-5.5, deepseek-v4.1-flash, qwen3.8-flash | `Burger Corner Quận 1` | cùng giá trị: gpt-6-luna=`BURGER CORNER Q.1`; claude-haiku-5.5=`BURGER CORNER Q.1`; deepseek-v4.1-flash=`BURGER CORNER Q.1`; qwen3.8-flash=`BURGER CORNER Q.1` |
| #34 | Items | 4/4 | claude-haiku-5.5, gpt-6-luna, qwen3.8-flash, deepseek-v4.1-flash | `[{"quantity":1,"lineTotal":320000},{"quantity":2,"lineTotal":360000},{"quantity":1,"lineTotal":-250000}]` | cùng giá trị: claude-haiku-5.5=`[{"name":"Váy hoa nhí","quantity":1,"unitPrice":320000,"discounts":null,"vatRate":null,"lineTotal":320000},{"name":"Áo sơ mi trắng","quantity":2,"unitPrice":18…`; gpt-6-luna=`[{"name":"Váy hoa nhí","quantity":1,"unitPrice":320000,"discounts":null,"vatRate":null,"lineTotal":320000},{"name":"Áo sơ mi trắng","quantity":2,"unitPrice":18…`; qwen3.8-flash=`[{"name":"Váy hoa nhí","quantity":1,"unitPrice":320000,"discounts":null,"vatRate":null,"lineTotal":320000},{"name":"Áo sơ mi trắng","quantity":2,"unitPrice":18…`; deepseek-v4.1-flash=`[{"name":"Váy hoa nhí","quantity":1,"unitPrice":320000,"discounts":null,"vatRate":null,"lineTotal":320000},{"name":"Áo sơ mi trắng","quantity":2,"unitPrice":18…` |
| #37 | Invoice | 2/4 | claude-haiku-5.5, gpt-6-luna | `GN-5521907` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)` |
| #38 | Invoice | 2/4 | claude-haiku-5.5, gpt-6-luna | `LM2612074X9K` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)` |
| #40 | Invoice | 3/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash | `SV-77310452` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #42 | Invoice | 3/4 | claude-haiku-5.5, gpt-6-luna, qwen3.8-flash | `FT26337ABCD1234` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; qwen3.8-flash=`(trống)` |
| #42 | Merchant | 3/4 | gpt-6-luna, deepseek-v4.1-flash, qwen3.8-flash | `TRAN THI BICH` | cùng giá trị: gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)`; qwen3.8-flash=`(trống)` |
| #43 | Invoice | 3/4 | gpt-6-luna, claude-haiku-5.5, deepseek-v4.1-flash | `BM26338771209` | cùng giá trị: gpt-6-luna=`(trống)`; claude-haiku-5.5=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #43 | Merchant | 4/4 | gpt-6-luna, claude-haiku-5.5, deepseek-v4.1-flash, qwen3.8-flash | `PHAM THU HA` | khác nhau: gpt-6-luna=`(trống)`; claude-haiku-5.5=`(trống)`; deepseek-v4.1-flash=`Ngân hàng Bình Minh`; qwen3.8-flash=`(trống)` |
| #44 | Invoice | 4/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash, qwen3.8-flash | `DH26339555018` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)`; qwen3.8-flash=`(trống)` |
| #45 | Invoice | 2/4 | gpt-6-luna, deepseek-v4.1-flash | `SM26340112203` | cùng giá trị: gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #45 | Merchant | 3/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash | `DO THI LAN ANH` | khác nhau: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`Ngân hàng TMCP Sao Mai` |
| #46 | Invoice | 3/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash | `BM26341220077` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #46 | Merchant | 4/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash, qwen3.8-flash | `VU HAI DANG` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)`; qwen3.8-flash=`(trống)` |
| #47 | Invoice | 3/4 | claude-haiku-5.5, gpt-6-luna, deepseek-v4.1-flash | `FT26343998120` | cùng giá trị: claude-haiku-5.5=`(trống)`; gpt-6-luna=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #47 | Merchant | 3/4 | claude-haiku-5.5, qwen3.8-flash, deepseek-v4.1-flash | `LUONG THI THANH THAO` | cùng giá trị: claude-haiku-5.5=`(trống)`; qwen3.8-flash=`(trống)`; deepseek-v4.1-flash=`(trống)` |
| #48 | Invoice | 2/4 | gpt-6-luna, claude-haiku-5.5 | `HC2612041122` | cùng giá trị: gpt-6-luna=`(trống)`; claude-haiku-5.5=`(trống)` |
| #48 | Merchant | 3/4 | gpt-6-luna, claude-haiku-5.5, deepseek-v4.1-flash | `VO MINH TRI` | cùng giá trị: gpt-6-luna=`(trống)`; claude-haiku-5.5=`(trống)`; deepseek-v4.1-flash=`(trống)` |

</details>

Danh sách đầy đủ từng trường sai của lần #1 (khoảng 70 dòng) tạo lại bằng `analyze.py` từ `run1-results.csv`.

## 3. Các sửa giữa hai lần chạy

- Commit `0b0d333`: giữ dấu âm của `lineTotal` (hàng trả lại) ở `ReadMoney` và `CardItems`; chuyển khoản lấy người nhận làm `merchant` khi model không trả người bán (payee → merchant fallback); prompt yêu cầu thêm mã giao dịch / mã đơn làm số hóa đơn; sửa 3 đáp án chuẩn: #9 (tip `other` → `fee`), #13 (→ "Thực phẩm Phước Lộc"), #29 (→ "Burger Corner Q.1").
- Commit `0a3eb8c`: "Nhập bộ mẫu chuẩn" chép lại ảnh mẫu bị mất khi site MyASP bị xóa và tạo lại (mất `App_Data`). Không ảnh hưởng điểm số, nhưng là điều kiện để chạy được lần #2.

## 4. Lần #2 (sau khi sửa)

| Chỉ số | claude-haiku-5.5 | deepseek-v4.1-flash | gpt-6-luna | qwen3.8-flash |
|---|---|---|---|---|
| Số lời gọi | 51 | 51 | 51 | 51 |
| Lỗi `api` | 0 | 0 | 0 | 2 |
| Lỗi (tổng) | 0 | 0 | 0 | 2 |
| Amount đúng/chấm | 51/51 | 50/51 | 51/51 | 49/49 |
| Date đúng/chấm | 51/51 | 51/51 | 51/51 | 49/49 |
| Merchant đúng/chấm | 51/51 | 51/51 | 51/51 | 49/49 |
| Invoice đúng/chấm | 42/43 | 42/43 | 42/43 | 41/41 |
| Discount đúng/chấm | 51/51 | 50/51 | 51/51 | 49/49 |
| Subtotal đúng/chấm | 42/42 | 41/42 | 41/42 | 39/40 |
| Adjustments đúng/chấm | 51/51 | 50/51 | 51/51 | 49/49 |
| Items đúng/chấm | 39/39 | 38/39 | 38/39 | 37/37 |
| Mẫu đúng toàn bộ | **50**/51 | **48**/51 | **48**/51 | **48**/51 |
| Độ trễ p50 (s) | 4.0 | 3.0 | 4.0 | 14.7 |
| Độ trễ p90 (s) | 4.8 | 5.9 | 5.3 | 27.0 |
| Độ trễ lớn nhất (s) | 12.5 | 19.0 | 17.1 | 60.0 |
| Token vào (tổng) | 148,747 | 103,356 | 107,262 | 102,177 |
| Token ra (tổng) | 55,535 | 47,573 | 35,152 | 60,543 |
| Chi phí (USD) | 0.0427 | 0.0280 | 0.0283 | 0.0438 |

Tổng chi phí cả lần chạy: **0.1427 USD** (204 lời gọi).

**Lời gọi lỗi**

| Mẫu | Model | ErrorKind | Thời gian (s) | Token ra |
|---|---|---|---|---|
| #5 | qwen3.8-flash | api | 60.0 | - |
| #13 | qwen3.8-flash | api | 60.0 | - |

Cả hai lỗi của Qwen đều là quá thời gian chờ 60 giây (không có token ra, `ElapsedMs` đúng 60.013 và 60.002), nhưng app ghi `ErrorKind` là `api` chứ không phải `timeout`. Ở lần #1 cùng hai mẫu này Qwen đã chậm bất thường (#5: 39,0 giây, #13: 52,6 giây; #13 là phiếu cuộn dài 44 món, #5 là phiếu giảm giá từng món cộng toàn đơn).

**Mẫu nhiều model cùng sai một trường**

Từ 2 model trở lên cùng sai một trường trên một mẫu → **nghi đáp án / cách chấm / prompt** hơn là lỗi model. Cột cuối cho biết các model có trả cùng một giá trị hay không.

| Mẫu | Trường | Số model sai | Model | Đáp án | Giá trị model trả |
|---|---|---|---|---|---|
| #44 | Subtotal | 3/4 | deepseek-v4.1-flash, gpt-6-luna, qwen3.8-flash | `2000000` | cùng giá trị: deepseek-v4.1-flash=`(trống)`; gpt-6-luna=`(trống)`; qwen3.8-flash=`(trống)` |
| #47 | Invoice | 2/4 | claude-haiku-5.5, gpt-6-luna | `FT26343998120` | khác nhau: claude-haiku-5.5=`FT26343998112`; gpt-6-luna=`FTC26343998120` |

#44 (chuyển khoản có phí 1.100, tổng trừ 2.001.100): 3 trong 4 model để trống tạm tính (đáp án 2.000.000), chỉ Claude điền đúng. Cùng một giá trị rỗng nên đây là dấu hiệu nghi **cách chấm hoặc prompt** (chuyển khoản vốn không có "tạm tính"?) hơn là lỗi đọc; nên xem lại đáp án `ExpectedSubtotal` của mẫu này. #47: hai model sai hai kiểu khác nhau (đọc nhầm chữ số, thừa chữ C) nên là lỗi đọc thật, không phải đáp án.

**Từng trường sai**

| Mẫu | Trường | Model | Đáp án | Model trả |
|---|---|---|---|---|
| #11 | Adjustments | deepseek-v4.1-flash | `[]` | `[{"kind":"discount","label":"Khuyến mãi","amount":-3000,"rate":null,"included":null}]` (khớp 0/0, thừa 1) |
| #11 | Discount | deepseek-v4.1-flash | `0` | `3000.00` |
| #17 | Items | deepseek-v4.1-flash | `[{"quantity":2,"lineTotal":190000},{"quantity":1,"lineTotal":110000},{"quantity":1,"lineTotal":260000},{"quantity":8,"lineTotal":144000},{"quantity":2,"lineTot…` | `[{"name":"Bò nướng lá lốt","quantity":1,"unitPrice":190000,"discounts":null,"vatRate":null,"lineTotal":190000},{"name":"Gói ngó sen","quantity":2,"unitPrice":9…` (khớp 6/6, thừa 1) |
| #20 | Items | gpt-6-luna | `[{"quantity":1,"lineTotal":690000},{"quantity":2,"lineTotal":290000},{"quantity":2,"lineTotal":118000}]` | `[{"name":"Giày thể thao nam","quantity":1,"unitPrice":690000,"discounts":null,"vatRate":null,"lineTotal":690000},{"name":"Dép quai ngang","quantity":2,"unitPri…` (khớp 2/3, thừa 1) |
| #44 | Amount | deepseek-v4.1-flash | `2001100` | `2000000.00` |
| #44 | Invoice | deepseek-v4.1-flash | `DH26339555018` | `DH2633955018` |
| #44 | Subtotal | deepseek-v4.1-flash | `2000000` | `(trống)` |
| #44 | Subtotal | gpt-6-luna | `2000000` | `(trống)` |
| #44 | Subtotal | qwen3.8-flash | `2000000` | `(trống)` |
| #47 | Invoice | claude-haiku-5.5 | `FT26343998120` | `FT26343998112` |
| #47 | Invoice | gpt-6-luna | `FT26343998120` | `FTC26343998120` |

Nhận xét theo lỗi:
- Claude chỉ sai #47 (đọc nhầm hai chữ số cuối mã chuyển khoản: `...112` thay vì `...120`).
- GPT-6 Luna: #20 (phiếu giày dép bị xé mép: thừa một dòng món), #44 Subtotal, #47 (thừa chữ C ở mã).
- DeepSeek: #11 bịa dòng "Khuyến mãi" -3.000 y như lỗi Claude mắc ở lần #1 (lỗi này luân phiên giữa các model và các lần chạy, gợi ý ảnh mờ #11 dễ gây bịa), #17 thừa một món, #44 đọc số tiền là 2.000.000 thay vì tổng trừ 2.001.100 và rơi một chữ số của mã (`DH2633955018`).
- Qwen: #5 và #13 quá thời gian chờ, #44 Subtotal.
- Không có hai model nào sai cùng một **giá trị khác rỗng** (khác với lần #1, nơi cả 4 model cùng trả một giá trị sai vì đáp án / code / prompt): đúng là kiểu lỗi mà đọc chéo hai model (1w45) hoặc đối chiếu bằng OCR cổ điển (1w46) có thể bắt được.

## 5. So sánh hai lần chạy

| Model | Đúng toàn bộ Lần #1 | Đúng toàn bộ Lần #2 | Lỗi gọi Lần #1 → Lần #2 | Trường cải thiện | Trường tụt (hồi quy) |
|---|---|---|---|---|---|
| deepseek-v4.1-flash | 39/51 | 48/51 | 0 → 0 | 15 | 5 |
| gpt-6-luna | 37/51 | 48/51 | 0 → 0 | 20 | 1 |
| claude-haiku-5.5 | 35/51 | 50/51 | 0 → 0 | 20 | 0 |
| qwen3.8-flash | 41/51 | 48/51 | 1 → 2 | 9 | 1 |

Lời gọi lỗi (timeout, JSON hỏng...) không có giá trị để so từng trường nên chỉ đếm ở cột Lỗi gọi. Lưu ý: mỗi lần chạy chỉ là một mẫu ngẫu nhiên của model (không xác định), nên một trường đổi trạng thái giữa hai lần có thể do ngẫu nhiên chứ không chỉ do thay đổi prompt/code.

<details>
<summary>Từng trường đổi trạng thái giữa hai lần</summary>

| Model | Mẫu | Trường | Thay đổi | Lần #1 | Lần #2 |
|---|---|---|---|---|---|
| claude-haiku-5.5 | #9 | Adjustments | cải thiện | sai | đúng |
| claude-haiku-5.5 | #11 | Adjustments | cải thiện | sai | đúng |
| claude-haiku-5.5 | #11 | Discount | cải thiện | sai | đúng |
| claude-haiku-5.5 | #13 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #29 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #34 | Items | cải thiện | sai | đúng |
| claude-haiku-5.5 | #37 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #38 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #40 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #42 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #43 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #43 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #44 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #45 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #46 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #46 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #47 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #48 | Invoice | cải thiện | sai | đúng |
| claude-haiku-5.5 | #48 | Merchant | cải thiện | sai | đúng |
| claude-haiku-5.5 | #49 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #9 | Adjustments | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #11 | Adjustments | tụt | đúng | sai |
| deepseek-v4.1-flash | #11 | Discount | tụt | đúng | sai |
| deepseek-v4.1-flash | #13 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #17 | Items | tụt | đúng | sai |
| deepseek-v4.1-flash | #29 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #34 | Items | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #40 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #42 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #43 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #43 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #44 | Amount | tụt | đúng | sai |
| deepseek-v4.1-flash | #44 | Subtotal | tụt | đúng | sai |
| deepseek-v4.1-flash | #45 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #45 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #46 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #46 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #47 | Invoice | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #47 | Merchant | cải thiện | sai | đúng |
| deepseek-v4.1-flash | #48 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #9 | Adjustments | cải thiện | sai | đúng |
| gpt-6-luna | #13 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #20 | Items | tụt | đúng | sai |
| gpt-6-luna | #29 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #34 | Items | cải thiện | sai | đúng |
| gpt-6-luna | #37 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #38 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #40 | Adjustments | cải thiện | sai | đúng |
| gpt-6-luna | #40 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #40 | Subtotal | cải thiện | sai | đúng |
| gpt-6-luna | #42 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #42 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #43 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #43 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #44 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #45 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #45 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #46 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #46 | Merchant | cải thiện | sai | đúng |
| gpt-6-luna | #48 | Invoice | cải thiện | sai | đúng |
| gpt-6-luna | #48 | Merchant | cải thiện | sai | đúng |
| qwen3.8-flash | #9 | Adjustments | cải thiện | sai | đúng |
| qwen3.8-flash | #29 | Merchant | cải thiện | sai | đúng |
| qwen3.8-flash | #34 | Items | cải thiện | sai | đúng |
| qwen3.8-flash | #42 | Invoice | cải thiện | sai | đúng |
| qwen3.8-flash | #42 | Merchant | cải thiện | sai | đúng |
| qwen3.8-flash | #43 | Merchant | cải thiện | sai | đúng |
| qwen3.8-flash | #44 | Invoice | cải thiện | sai | đúng |
| qwen3.8-flash | #44 | Subtotal | tụt | đúng | sai |
| qwen3.8-flash | #46 | Merchant | cải thiện | sai | đúng |
| qwen3.8-flash | #47 | Merchant | cải thiện | sai | đúng |

</details>

Hồi quy đáng chú ý (đều là trường đúng ở lần #1 và sai ở lần #2): DeepSeek #11 (bịa khuyến mãi), #17 (thừa món), #44 (số tiền và tạm tính); GPT-6 Luna #20 (thừa món); Qwen #44 (tạm tính). Claude không có hồi quy. **Chú ý:** model không xác định nên mỗi cặp (mẫu, model) mới chỉ có hai lần quan sát; một trường "tụt" có thể là dao động ngẫu nhiên chứ không phải hậu quả của thay đổi, và một trường "cải thiện" có thể chỉ do may. Muốn tách hẳn cần chạy lặp ít nhất 3 lần (khoảng 0,14 USD mỗi lần).

## 6. Kết luận và đề xuất

- **Độ chính xác:** Claude Haiku 5.5 tốt nhất (50/51, không hồi quy, 0 lỗi gọi). Ba model còn lại bằng nhau (48/51), khác nhau ở kiểu lỗi: Qwen có hai lần quá thời gian chờ và chậm nhất (p50 14,7 giây so với 3–4 giây), DeepSeek và GPT-6 Luna sai lẻ tẻ số liệu.
- **Chi phí và model mặc định:** chi phí 51 mẫu ở lần #2: GPT-6 Luna 0,0283 USD, DeepSeek 0,0280, Claude 0,0427, Qwen 0,0438. GPT-6 Luna rẻ hơn Claude khoảng một phần ba (34%) nhưng kém 2 mẫu (48 so với 50); chênh 2/51 chưa đủ để kết luận vì mới có hai lần chạy. Model mặc định hiện là GPT-6 Luna (chủ dự án chốt 19/12/2026); đề xuất giữ, và dùng Claude cho đọc chéo hoặc mẫu khó. Qwen không nên làm mặc định khi cần thời gian phản hồi ngắn.
- **Việc cần làm kèm theo:**
  1. Đọc JSON khoan dung hơn (tách khối `{...}` khỏi chữ thừa / rào ```json) và **lưu một đoạn nội dung trả về** vào `OcrTestResults` khi lỗi `parse`, để sau này biết vì sao #45 hỏng.
  2. Phân loại **quá thời gian chờ** thành `ErrorKind = timeout` thay vì `api`.
  3. Xem lại đáp án / cách chấm Subtotal của mẫu chuyển khoản #44.
  4. Chạy lặp nhiều lần để tách lỗi ngẫu nhiên khỏi lỗi hệ thống; sau đó triển khai 1w45 (đọc chéo 2 model) và 1w46 (Tesseract + OpenCV, đặc biệt cho lỗi đọc nhầm chữ số kiểu #47 / #44). Chi tiết ở [BACKLOG.md](../BACKLOG.md).
- Cách lưu và phân tích lần chạy sau: `tools/ocr-runs/README.md` (xuất bằng `export.ps1`, phân tích bằng `analyze.py`).

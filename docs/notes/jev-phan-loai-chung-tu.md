---
tags: [topic, answer]
updated: 2026-12-19
sources:
  - https://www.sanity.io/glossary/jev-typesafe-ai-model
  - https://infoq.com/news/2026/10/typesafe-ai-jev-released
  - https://www.c-sharpcorner.com/article/jev-ai-a-developers-look-at-typesafes-decision-model
  - https://openrouter.ai/docs/guides/community/multimodal-decisions
  - https://openrouter.ai/docs/guides/features/decisions-schema
---
# Jev (TypeSafe AI) để phân loại "có phải chứng từ không"

Đọc và thử ngày 19/12/2026 (kết quả ở cuối trang).

## Jev là gì
- Model đóng của TypeSafe AI (San Francisco), ra mắt 15/09/2026, gọi là "System One model": **không sinh văn bản**, chỉ trả lời câu hỏi có kiểu định sẵn (chọn một, có/không, điểm, hộp tọa độ) kèm xác suất.
- Truy cập trực tiếp phải chờ waitlist; SDK chính thức chỉ có Python và TypeScript. Phần lớn số liệu hiệu năng do hãng tự công bố; bản phụ từng đổi kiểu câu hỏi (breaking change).

## Dùng qua OpenRouter
- Có sẵn trên OpenRouter: `typesafe/jev-1.13`, `typesafe/jev-1.14`, `typesafe/jev-1.16`, `typesafe/jev-router`; endpoint riêng `/api/v1/decisions` (KHÔNG phải `chat/completions`).
- Nhận `text` + `image`; ảnh là phần `image_url` dạng data URL, Jev chỉ nhận `image/png` và `image/jpeg`. **Không nhận PDF** (`file` part trả 400) → PDF phải render thành ảnh trước (trình che đã làm được bằng pdf.js).
- Giá `jev-1.16`: khoảng $0,021 / 1M token đầu vào, đầu ra $0 → gần như miễn phí cho một câu hỏi phân loại mỗi file.

## Áp vào WIGO
- Câu hỏi kiểu chọn một: `receipt | invoice | bank_transfer | other` (+ xác suất) khi tải file lên form nộp; `other` với xác suất cao → cảnh báo người nộp và gắn cờ bất thường cho người duyệt.
- So với cách thêm trường `documentKind` vào lần gọi OCR đang có: Jev rẻ và nhanh hơn, chạy được cả khi model OCR khác; nhưng thêm một nhà cung cấp (khóa OpenRouter, trong khi production định dùng Gemini trực tiếp) và một API khác hẳn.
- Cần kiểm trước khi dùng dữ liệu thật: Jev trên OpenRouter có tôn trọng `provider.data_collection: deny` / ZDR không (xem [quyen-rieng-tu-ai-ocr.md](quyen-rieng-tu-ai-ocr.md)).

## Kết quả thử (19/12/2026, `typesafe/jev-1.16`, endpoint ZDR)
- Bộ thử 21 ảnh: 11 ảnh mẫu chuẩn `OcrSamples/standard` (hóa đơn), 2 ảnh chuyển khoản giả (Vietcombank, MoMo), 8 ảnh không phải chứng từ tự vẽ (phong cảnh, chân dung, chat Zalo, thiệp sinh nhật, trang trắng, ảnh sản phẩm, thực đơn, danh sách đi chợ). Mọi request gửi `provider: { zdr: true, data_collection: "deny" }`, chạy được.
- Câu hỏi `choice` (`receipt` / `bank_transfer` / `other`): đúng 20/21. Sai duy nhất: **thực đơn** bị xếp `receipt` 0,54 (độ tin 0,3).
- Câu hỏi `noul` "có phải bằng chứng một khoản đã trả không": hóa đơn thật chỉ 0,38–0,94 (không dùng làm cổng chặn), nhưng thực đơn 0,09 và ảnh không phải chứng từ ≤ 0,03.
- Luật gộp đúng cả 21 ảnh: **cảnh báo khi `p(other) ≥ 0,5` HOẶC `is_evidence < 0,2`**.
- Chi phí: $0,00105 cho 21 ảnh (khoảng $0,00005/ảnh, 1.300–3.300 token đầu vào); thời gian 0,6–1,5 giây/ảnh tính cả mạng.
- Giới hạn: ảnh thử sạch, vẽ bằng máy, ít mẫu; ảnh chụp thật (mờ, nghiêng, nhiều vật) cần thử thêm. Chỉ nên CẢNH BÁO, không chặn nộp.
- Script thử: không lưu trong repo (gọi `POST https://openrouter.ai/api/v1/decisions` với `model`, `state` = [chuỗi, phần `image_url`], `questions`).


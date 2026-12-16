---
tags: [topic, answer]
updated: 2026-12-16
sources:
  - https://ai.google.dev/gemini-api/terms
  - https://business.safety.google/processorterms/
  - https://openrouter.ai/docs/guides/privacy/data-collection
  - https://openrouter.ai/docs/guides/privacy/logging
  - https://openrouter.ai/docs/guides/privacy/provider-logging
  - https://openrouter.ai/docs/features/zdr
  - https://openrouter.ai/docs/features/provider-routing
  - https://www.ey.com/en_vn/technical/tax/tax-and-law-updates/legal-alert-march-2026-decree-no-356-2025-nd-cp-providing-detailed-guidance-for-implementation-of-personal-data-protection-law
  - https://www.pwc.com/vn/en/publications/2026/20260128-new-rules-personal-data-protection.pdf
  - https://fpf.org/blog/fpf-releases-updated-issue-brief-on-vietnams-law-on-protection-of-personal-data-and-the-law-on-data/
---

# Quyền riêng tư khi gửi ảnh chứng từ cho AI (1w13)

Ảnh chuyển khoản và hóa đơn có tên, số tài khoản của người khác. Trang này tóm tắt điều khoản dữ liệu của các dịch vụ AI đang dùng và việc cần làm trước khi chạy dữ liệu thật. Đọc ngày 16/12/2026. Mục nào ghi "chưa kiểm chứng" thì chưa đọc được nguồn gốc.

## Gemini API (gọi thẳng Google)
- **Gói miễn phí (unpaid):** Google dùng nội dung gửi lên (kể cả ảnh) để cải thiện sản phẩm và mô hình; người thật có thể đọc. Điều khoản ghi rõ: "Do not submit sensitive, confidential, or personal information to the Unpaid Services." → **Chỉ dùng cho ảnh thử tổng hợp, không dùng cho chứng từ thật.**
- **Gói trả phí:** không dùng prompt/ảnh để cải thiện sản phẩm, xử lý theo Data Processing Addendum (Google là bên xử lý). Google vẫn lưu log trong "thời gian giới hạn" để phát hiện lạm dụng (không ghi số ngày), dữ liệu có thể được lưu tạm ở bất kỳ nước nào.
- **Thế nào là trả phí:** khóa API thuộc một Cloud project có tài khoản thanh toán (Cloud Billing) đang hoạt động. Bật billing ở project khác không làm khóa của project miễn phí thành trả phí.
- Người dùng ở EEA, Anh, Thụy Sĩ: chỉ được dùng gói trả phí (không liên quan nếu app chỉ phục vụ Việt Nam).

## OpenRouter
- OpenRouter mặc định **không lưu** prompt/kết quả; hai tùy chọn ghi log và "cho OpenRouter dùng dữ liệu" đều tắt mặc định (bật thì được giảm 1%). Metadata (token, độ trễ) vẫn lưu.
- Mỗi nhà cung cấp bên dưới có chính sách riêng. Có thể chặn theo request:
  - `"provider": { "data_collection": "deny" }`: chỉ đi qua nhà cung cấp không lưu dữ liệu lâu dài / không huấn luyện.
  - `"provider": { "zdr": true }`: chỉ đi qua endpoint Zero Data Retention (hoặc Safety Retention nếu tài khoản cho phép).
  - Trong cài đặt tài khoản cũng có thể tắt định tuyến tới nhà cung cấp huấn luyện trên dữ liệu.
- Model Google qua Vertex: từ 18/10/2026 Google yêu cầu Safety Retention (lưu prompt bị bộ lọc gắn cờ tối đa 90 ngày, không huấn luyện), nên không đạt ZDR nghiêm ngặt.
- Nhà cung cấp của 4 model đang so (16/12/2026): `qwen/qwen3.8-flash` (Alibaba, Featherless; yếu nhất về deny/ZDR), `anthropic/claude-haiku-5.5` và `openai/gpt-6-luna` (có Anthropic/OpenAI, Azure, Bedrock, Vertex), `deepseek/deepseek-v4.1-flash` (~30 nhà cung cấp). Model nào còn endpoint khi bật deny/ZDR: **chưa kiểm chứng**; thử bằng một request có `data_collection: "deny"`, nếu lỗi 404 "no endpoints" thì model đó không có endpoint phù hợp.

## Luật Việt Nam
- Luật Bảo vệ dữ liệu cá nhân 91/2025/QH15 và Nghị định 356/2025/NĐ-CP có hiệu lực từ 01/01/2026, thay Nghị định 13/2023.
- Xử lý dữ liệu cá nhân cần căn cứ hợp pháp, thường là sự đồng ý rõ ràng, cụ thể, kiểm chứng được của chủ thể dữ liệu.
- Chuyển dữ liệu cá nhân ra nước ngoài (gửi ảnh cho Google/OpenRouter là trường hợp này) cần hồ sơ đánh giá tác động chuyển dữ liệu xuyên biên giới, nộp Bộ Công an (Cục A05). Thời hạn 60 ngày, phạm vi miễn trừ và ưu đãi cho doanh nghiệp nhỏ: **chưa kiểm chứng** (chỉ đọc bản tóm tắt của các hãng luật, chưa đọc văn bản nghị định). Thông tin tài khoản ngân hàng nhiều khả năng là dữ liệu nhạy cảm.
- Cần hỏi luật sư trước khi chạy dữ liệu thật.

## Kết luận cho WIGO
1. **Gemini:** trước dữ liệu thật phải dùng khóa của project có billing (gói trả phí). Khóa miễn phí chỉ dùng cho ảnh thử.
2. **OpenRouter:** tắt ghi log và "dùng dữ liệu" trong tài khoản, tắt định tuyến tới nhà cung cấp huấn luyện; app gửi `provider.data_collection = "deny"` trong mọi request tới OpenRouter (**đã làm, 1w13**; khóa `DataCollection` và `Zdr` ở nhà cung cấp, xem [cau-hinh-trien-khai.md](../cau-hinh-trien-khai.md)). Model không còn endpoint phù hợp sẽ báo lỗi rõ trong phòng thử OCR. Qwen và DeepSeek chỉ để thử cho tới khi kiểm chứng endpoint.
3. **Giảm dữ liệu gửi đi:** chỉ gửi ảnh khi người dùng bấm quét; nhập tay vẫn luôn dùng được.
4. **Thông báo quyền riêng tư** (**đã làm, 1w13**: mục "Đọc chứng từ bằng AI" ở `/Home/Privacy` và dòng chú thích ở form nộp giao dịch; trang chính sách + dòng chú thích cạnh nút quét): gửi gì (ảnh chứng từ, có thể chứa tên, số tài khoản), để làm gì (đọc tự động), gửi cho ai (Google Gemini API; OpenRouter và nhà cung cấp model), xử lý ở nước ngoài, không dùng để huấn luyện theo điều khoản gói trả phí, quyền từ chối và nhập tay, quyền truy cập/sửa/xóa, người tải lên phải có quyền chia sẻ thông tin của bên thứ ba.
5. Nếu chạy thật: chuẩn bị hồ sơ đánh giá tác động chuyển dữ liệu ra nước ngoài (xác nhận nghĩa vụ và thời hạn với luật sư).

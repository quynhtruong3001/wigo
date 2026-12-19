/*
 * 1w39 — Kịch bản tour hướng dẫn (DỮ LIỆU, không có logic). Engine ở wigo-tour.js.
 *
 * Mỗi tour:  { id, group, title, desc, requires, steps[] }
 *   group     : khoá nhóm vai trò (xem WigoTours.groups).
 *   requires  : { sys: ['Member'], proj: ['owner','admin'], text: 'lý do hiển thị khi không chạy được' }
 *               sys  = vai trò hệ thống cần có (một trong các giá trị); proj = vai trò dự án cần có ở dự án được chọn (một trong các giá trị).
 *               guest:true = cần một link nộp cho người ngoài còn hiệu lực (ngữ cảnh guestToken).
 *   welcome   : true cho tour chào mừng (xong / bỏ qua thì gọi POST /Guide/Seen).
 *   startPage : trang bắt đầu khi bước đầu không ghi `page` (mặc định: trang hiện tại).
 *
 * Mỗi bước: { page, el, elMobile, missingNote, title, text, side, align, fallbackPage, onlySys }
 *   page         : URL trang chứa phần tử; mẫu {projectId} {expenseId} {refundExpenseId} {guestToken}. Bỏ trống = giữ trang của bước trước.
 *   el           : bộ chọn CSS, theo quy ước [data-tour='...'] (thêm thuộc tính data-tour vào view, KHÔNG dùng class). Nhiều bộ chọn cách nhau dấu phẩy: lấy phần tử nhìn thấy đầu tiên.
 *                  Bỏ trống = popover giữa màn hình. Phần tử không có / đang ẩn: popover giữa màn hình kèm ghi chú "chưa có dữ liệu".
 *   elMobile     : (tùy chọn) bộ chọn dự phòng khi `el` không nhìn thấy (ví dụ mục menu nằm trong ngăn kéo đóng trên điện thoại): khoanh phần tử này, ví dụ nút menu. Không có phần tử nhìn thấy nào thì vẫn popover giữa màn hình.
 *   missingNote  : (tùy chọn) ghi chú thay cho câu mặc định "(Mục này chưa có dữ liệu trong dự án)" khi phần tử đích chưa có (ví dụ chỉ hiện sau khi tải file).
 *   fallbackPage : dùng khi mẫu trong `page` thiếu giá trị (ví dụ dự án chưa có giao dịch). Không có fallbackPage thì bước bị bỏ qua.
 *   onlySys      : bước chỉ có khi người dùng có một trong các vai trò hệ thống này.
 * Tour KHÔNG bao giờ bấm nút hay gửi form: chỉ chuyển trang và khoanh vùng.
 */
(function () {
    'use strict';

    var groups = [
        { key: 'owner', title: 'Chủ dự án', desc: 'Trưởng dự án: dựng dự án, mời người, mở cổng minh bạch, xuất báo cáo.' },
        { key: 'approver', title: 'Người duyệt', desc: 'Duyệt giao dịch và hoàn tiền cho người ứng trước.' },
        { key: 'viewer', title: 'Người xem', desc: 'Chỉ xem: sổ Thu · Chi, cảnh báo, hỏi đáp tra cứu sổ.' },
        { key: 'member', title: 'Thành viên nộp', desc: 'Nộp giao dịch có chứng từ và theo dõi kết quả.' },
        { key: 'sponsor', title: 'Nhà tài trợ', desc: 'Xem phần tiền của mình, chứng từ đã che và hỏi về khoản chi.' },
        { key: 'guest', title: 'Người ngoài (không tài khoản)', desc: 'Nộp chứng từ qua link ngắn hạn, không cần đăng ký.' },
        { key: 'admin', title: 'Admin', desc: 'Quản lý tài khoản và phòng thử OCR.' }
    ];

    var tours = [
        /* ---------------------------------------------------------------- chào mừng */
        {
            id: 'welcome-manager', group: 'welcome', welcome: true,
            title: 'Chào mừng đến WIGO', desc: 'Làm quen màn hình quản lý trong 1 phút.',
            steps: [
                { page: '/Projects', el: "[data-tour='org-metrics']", title: 'Tổng quan tổ chức', text: 'Đây là bảng điều khiển: tiền tài trợ đã nhận, tiền đã chi được duyệt, số dự án đang chạy và tỷ lệ giao dịch đủ chứng từ.' },
                { el: "[data-tour='pending-card']", title: 'Giao dịch chờ xử lý', text: 'Thẻ màu vàng cho biết còn bao nhiêu khoản chờ duyệt, lâu nhất bao nhiêu ngày. Bấm vào để mở thẳng khoản cần xử lý trước.' },
                { el: "[data-tour='project-list']", title: 'Danh sách dự án', text: 'Bấm tên một dự án để vào: Tổng quan, Thu · Chi, Ngân sách, Báo cáo, Chia sẻ… mỗi mục là một tab ở đầu trang dự án.' },
                { el: "[data-tour='nav-queue']", elMobile: "[data-tour='menu-button']", title: 'Hàng chờ Thu · Chi', text: 'Menu bên trái đi nhanh tới hàng chờ giao dịch và báo cáo của dự án bạn đang làm việc. Con số bên phải là số khoản đang chờ.', side: 'right' },
                { el: "[data-tour='ask-wigo']", title: 'Hỏi WIGO', text: 'Hỏi nhanh về sổ Thu · Chi bằng câu thường ngày, ví dụ "Còn bao nhiêu ngân sách?". WIGO tra trực tiếp từ sổ, không bịa số.', side: 'bottom', align: 'end' },
                { el: "[data-tour='nav-guide']", elMobile: "[data-tour='menu-button']", title: 'Hướng dẫn luôn ở đây', text: 'Mục "Hướng dẫn" liệt kê các tour theo vai trò. Bạn có thể xem lại bất cứ lúc nào.', side: 'right' },
                { page: '/Guide', el: "[data-tour='guide-first']", title: 'Danh sách tour', text: 'Các tour xếp theo vai trò; cuộn xuống để xem hết. Chọn tính năng bạn cần rồi bấm "Xem hướng dẫn". Tour chạy ngay trên màn hình thật và không thay đổi dữ liệu của bạn.' }
            ]
        },
        {
            id: 'welcome-member', group: 'welcome', welcome: true, prefer: ['submitter', 'owner', 'approver', 'viewer', 'admin'],
            title: 'Chào mừng đến WIGO', desc: 'Làm quen màn hình nộp giao dịch.',
            steps: [
                { page: '/Expenses/MyExpenses?projectId={projectId}', el: "[data-tour='my-summary']", title: 'Giao dịch của tôi', text: 'Tóm tắt các giao dịch bạn đã nộp: bao nhiêu đã ghi nhận, chờ duyệt hay cần bổ sung.' },
                { el: "[data-tour='my-list']", title: 'Từng giao dịch', text: 'Mỗi thẻ là một giao dịch kèm trạng thái. Bấm vào thẻ để xem chi tiết và ghi chú của người duyệt.' },
                { el: "[data-tour='my-new']", title: 'Nộp giao dịch mới', text: 'Bấm nút này khi cần nộp chứng từ mới. WIGO sẽ đọc ảnh hóa đơn giúp bạn.' },
                { el: "[data-tour='member-help']", title: 'Hướng dẫn luôn ở đây', text: 'Nút "Hướng dẫn" trên thanh đầu trang mở danh sách tour. Bạn có thể xem lại bất cứ lúc nào.', side: 'bottom', align: 'end' },
                { page: '/Guide', el: "[data-tour='guide-first']", title: 'Danh sách tour', text: 'Các tour xếp theo vai trò; cuộn xuống để xem hết. Chọn tính năng bạn cần rồi bấm "Xem hướng dẫn". Tour chạy ngay trên màn hình thật và không thay đổi dữ liệu của bạn.' }
            ]
        },
        {
            id: 'welcome-sponsor', group: 'welcome', welcome: true, prefer: ['sponsor'],
            title: 'Chào mừng nhà tài trợ', desc: 'Làm quen trang theo dõi dự án bạn tài trợ.',
            steps: [
                { page: '/Sponsor/{projectId}', el: "[data-tour='sponsor-header']", title: 'Trang nhà tài trợ', text: 'Trang này cho bạn thấy dự án bạn đồng hành: tiền vào, tiền ra và số dư, luôn khớp với sổ Thu · Chi.' },
                { el: "[data-tour='sponsor-mine']", title: 'Phần của bạn', text: 'Bạn đã góp bao nhiêu, đã chi bao nhiêu từ nguồn của bạn và còn lại bao nhiêu.' },
                { el: "[data-tour='sponsor-help']", title: 'Hướng dẫn luôn ở đây', text: 'Mục "Hướng dẫn" trên thanh đầu trang mở danh sách tour. Bạn có thể xem lại bất cứ lúc nào.', side: 'bottom', align: 'end' },
                { page: '/Guide', el: "[data-tour='guide-first']", title: 'Danh sách tour', text: 'Các tour xếp theo vai trò; cuộn xuống để xem hết. Chọn tính năng bạn cần rồi bấm "Xem hướng dẫn". Tour chạy ngay trên màn hình thật và không thay đổi dữ liệu của bạn.' }
            ]
        },

        /* ---------------------------------------------------------------- chủ dự án */
        {
            id: 'owner-setup', group: 'owner',
            title: 'Tạo dự án, hạng mục và nguồn tài trợ', desc: 'Dựng khung một dự án: ngân sách theo hạng mục và các nguồn tiền.',
            requires: { proj: ['owner', 'admin'], text: 'Cần là Trưởng dự án của ít nhất một dự án.' },
            steps: [
                { page: '/Projects', el: "[data-tour='create-project']", title: 'Tạo dự án mới', text: 'Bấm "Tạo dự án mới" để nhập tên, thời gian và ngưỡng duyệt. Dự án mới ở trạng thái "Chuẩn bị" và bạn là Trưởng dự án.', side: 'bottom', align: 'end' },
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-budget']", title: 'Tab Ngân sách', text: 'Trong một dự án, tab "Ngân sách" là nơi khai báo hạng mục chi và nguồn tiền.', side: 'bottom' },
                { page: '/Projects/Budget/{projectId}', el: "[data-tour='add-category']", title: 'Thêm hạng mục', text: 'Mỗi hạng mục có tên, tổng ngân sách và một màu. Hạng mục dùng từ 80% sẽ được đánh dấu "Cần theo dõi".', side: 'bottom', align: 'end' },
                { el: "[data-tour='budget-categories']", title: 'Chi theo hạng mục', text: 'Thanh tiến độ cho thấy mỗi hạng mục đã dùng bao nhiêu. Khoản chờ duyệt chưa được tính.' },
                { el: "[data-tour='add-funding']", title: 'Thêm nguồn tài trợ', text: 'Mỗi nguồn là một khoản tiền đã nhận từ nhà tài trợ. Giao dịch chi sẽ gắn với một nguồn để biết tiền ai đã dùng vào đâu.', side: 'left' },
                { el: "[data-tour='funding-sources']", title: 'Các nguồn tài trợ', text: 'Danh sách nguồn kèm mức đã dùng. Bấm biểu tượng bút để đổi tên; các khoản chi cũ tự đổi theo.', side: 'left' }
            ]
        },
        {
            id: 'owner-members', group: 'owner',
            title: 'Mời thành viên, duyệt yêu cầu, vô hiệu hóa', desc: 'Link mời có hạn, duyệt từng yêu cầu tham gia và khóa người không còn tham gia.',
            requires: { proj: ['owner', 'admin'], text: 'Cần là Trưởng dự án của ít nhất một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-share']", title: 'Tab Chia sẻ', text: 'Mọi việc về người tham gia nằm ở tab "Chia sẻ" của dự án.', side: 'bottom' },
                { page: '/Projects/Share/{projectId}', el: "[data-tour='invites']", title: 'Link mời tham gia', text: 'Tạo link mời theo vai trò, đặt hạn dùng hoặc số yêu cầu tối đa rồi gửi cho người mới. Có thể thu hồi link bất kỳ lúc nào.' },
                { el: "[data-tour='join-requests']", title: 'Yêu cầu tham gia', text: 'Người mở link phải đăng nhập rồi gửi yêu cầu. Không ai vào dự án khi bạn chưa duyệt: chọn vai trò rồi "Duyệt" hoặc "Từ chối".' },
                { el: "[data-tour='members-access']", title: 'Phân quyền và vô hiệu hóa', text: 'Đổi vai trò từng người, thu hồi quyền, hoặc "Vô hiệu hóa" kèm lý do khi một người không còn tham gia. Người bị vô hiệu hóa không nộp hay xem được nữa, bạn có thể mở lại sau.' }
            ]
        },
        {
            id: 'owner-guest-link', group: 'owner',
            title: 'Tạo link nộp cho người ngoài', desc: 'Cho khách mời hoặc nhà cung cấp gửi chứng từ qua link /g/… không cần tài khoản.',
            requires: { proj: ['owner', 'approver', 'admin'], text: 'Cần là Trưởng dự án hoặc Người duyệt của ít nhất một dự án.' },
            steps: [
                { page: '/Projects/Share/{projectId}', el: "[data-tour='share-submit-link']", title: 'Link nộp chứng từ dài hạn', text: 'Link này dành cho thành viên có tài khoản. Người chưa thuộc dự án sẽ được mời gửi yêu cầu tham gia.' },
                { el: "[data-tour='guest-link-form']", title: 'Link nộp cho người ngoài', text: 'Tạo link ngắn hạn với nhãn dễ nhớ và hạn dùng (tối đa 30 ngày). Có thể giới hạn số lần nộp, số tiền, hạng mục và thu hồi bất kỳ lúc nào.' },
                { el: "[data-tour='guest-link-list']", title: 'Mã QR và bản in', text: 'Mỗi link có trang in kèm mã QR để dán tại sự kiện. Người ngoài quét mã là mở được form, không cần đăng ký.' }
            ]
        },
        {
            id: 'owner-redact-portal', group: 'owner',
            title: 'Che chứng từ rồi bật cổng minh bạch', desc: 'Che thông tin cá nhân trên ảnh chứng từ trước khi công khai cho nhà tài trợ.',
            requires: { proj: ['owner', 'admin'], text: 'Cần là Trưởng dự án của ít nhất một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-redact']", title: 'Tab Che chứng từ', text: 'Ảnh chứng từ chỉ lên cổng công khai sau khi đã che thông tin cá nhân. Ảnh gốc không bị sửa và không bao giờ lên cổng.', side: 'bottom' },
                { page: '/Projects/{projectId}/Redactions', el: "[data-tour='redact-filters']", title: 'Các trạng thái che', text: 'Chờ che, Đã che, Không cần che, Không công khai. Bắt đầu từ "Chờ che".' },
                { el: "[data-tour='redact-list']", title: 'Mở từng chứng từ để che', text: 'Mở một dòng để kéo ô che lên số tài khoản, số điện thoại, CCCD, mã QR… AI có thể gợi ý vùng cần che, bạn vẫn là người quyết định.' },
                { el: "[data-tour='redact-bulk']", title: 'Không cần che hàng loạt', text: 'Với chứng từ không có thông tin cá nhân, chọn nhiều dòng rồi đánh dấu "Không cần che" một lần.' },
                { page: '/Projects/Share/{projectId}', el: "[data-tour='portal-toggle']", title: 'Bật cổng minh bạch', text: 'Khi đã che xong, bật công tắc này để nhà tài trợ xem các khoản đã duyệt tại link /p/… Có thể tắt bất kỳ lúc nào.' },
                { el: "[data-tour='portal-listed']", title: 'Hiện trên trang tổng hợp', text: 'Tùy chọn, mặc định tắt: bật thì dự án và link cổng được liệt kê trên trang công khai tổng hợp. Chỉ bật khi muốn mọi người thấy dự án này.' }
            ]
        },
        {
            id: 'owner-sponsors', group: 'owner',
            title: 'Quản lý nhà tài trợ', desc: 'Gắn nhà tài trợ với nguồn tiền, xác nhận khoản góp, trả lời câu hỏi, theo dõi quyền lợi.',
            requires: { proj: ['owner', 'admin'], text: 'Cần là Trưởng dự án của ít nhất một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-sponsors']", title: 'Tab Nhà tài trợ', text: 'Số màu cam trên tab là khoản góp chờ xác nhận cộng câu hỏi chưa trả lời.', side: 'bottom' },
                { page: '/Projects/{projectId}/Sponsors', el: "[data-tour='sponsor-members']", title: 'Nhà tài trợ và nguồn tài trợ', text: 'Gắn mỗi nhà tài trợ với một hoặc nhiều nguồn. Họ chỉ nhìn thấy phần tiền của nguồn mình.' },
                { el: "[data-tour='sponsor-contributions']", title: 'Khoản nhà tài trợ báo đã chuyển', text: 'Nhà tài trợ gửi khoản góp kèm chứng từ. Bạn xác nhận thì số tiền mới được cộng vào nguồn, hoặc từ chối kèm lý do.' },
                { el: "[data-tour='sponsor-questions']", title: 'Câu hỏi của nhà tài trợ', text: 'Họ có thể hỏi về một khoản chi cụ thể. Mỗi câu hỏi trả lời một lần.' },
                { el: "[data-tour='sponsor-benefits']", title: 'Quyền lợi truyền thông', text: 'Theo dõi quyền lợi đã cam kết với từng nhà tài trợ, đính kèm minh chứng và chọn có hiện trên cổng công khai hay không.' }
            ]
        },
        {
            id: 'owner-report', group: 'owner',
            title: 'Xuất báo cáo PDF / Excel', desc: 'Báo cáo tài chính & tác động, và báo cáo riêng cho từng nhà tài trợ.',
            requires: { proj: ['owner', 'approver', 'viewer', 'admin'], text: 'Cần ít nhất vai trò Người xem ở một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-report']", title: 'Tab Báo cáo', text: 'Báo cáo chỉ gồm các giao dịch đã ghi nhận vào sổ.', side: 'bottom' },
                { page: '/Projects/Report/{projectId}', el: "[data-tour='report-preview']", title: 'Bản xem trước', text: 'Xem trước nội dung báo cáo: nguồn tiền, chi theo hạng mục, trạng thái đối soát.' },
                { el: "[data-tour='export-buttons']", title: 'Xuất báo cáo', text: '"Xuất PDF" cho báo cáo gửi đi, "Xuất Excel" cho sổ chi tiết, "Gửi nhà tài trợ" cho báo cáo riêng có logo, con dấu và chữ ký. Gói Free luôn có watermark WIGO.' }
            ]
        },

        /* ---------------------------------------------------------------- người duyệt */
        {
            id: 'approver-review', group: 'approver',
            title: 'Duyệt, từ chối, yêu cầu bổ sung', desc: 'Xem cảnh báo bất thường, đối chiếu AI rồi quyết định một giao dịch.',
            requires: { proj: ['owner', 'approver', 'admin'], text: 'Cần là Trưởng dự án hoặc Người duyệt của ít nhất một dự án.' },
            steps: [
                { page: '/Expenses?projectId={projectId}', el: "[data-tour='ledger-filters']", title: 'Lọc hàng chờ', text: 'Lọc theo loại và trạng thái. "Chờ duyệt" và "Cần bổ sung" là các khoản đang đợi bạn.' },
                { el: "[data-tour='ledger-table']", title: 'Danh sách giao dịch', text: 'Mỗi dòng là một giao dịch kèm số chứng từ và trạng thái. Bấm một dòng để mở chi tiết.' },
                { page: '/Expenses/Details/{expenseId}', fallbackPage: '/Expenses?projectId={projectId}', el: "[data-tour='anomaly-box']", title: 'Cảnh báo bất thường', text: 'WIGO kiểm theo luật rõ ràng (không dùng AI): ngân sách hạng mục, trùng lặp, khoản lớn bất thường, sát ngưỡng duyệt… Mỗi cảnh báo nêu lý do.', side: 'left' },
                { el: "[data-tour='invoices'], [data-tour='ai-compare']", title: 'Đối chiếu chứng từ với AI', text: 'Số tiền, ngày, đơn vị bán và từng món do AI đọc được đặt cạnh phần người nộp khai. Chỗ lệch nhau sẽ được tô màu để bạn kiểm tra.' },
                { el: "[data-tour='decision-buttons']", title: 'Quyết định', text: 'Duyệt (ghi vào sổ và công khai khoản này), Bổ sung (người nộp được báo gửi thêm chứng từ) hoặc Từ chối. Có ô ghi chú cho người nộp. Hướng dẫn không bấm thay bạn.', side: 'left' }
            ]
        },
        {
            id: 'approver-refund', group: 'approver',
            title: 'Hoàn tiền bằng VietQR', desc: 'Hoàn tiền cho người tự ứng trước: quét mã, chuyển khoản, ghi nhận kèm ảnh.',
            requires: { proj: ['owner', 'approver', 'admin'], text: 'Cần là Trưởng dự án hoặc Người duyệt của ít nhất một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-refunds']", title: 'Tab Hoàn tiền', text: 'Huy hiệu cam là số khoản đang chờ hoàn hoặc mới hoàn một phần.', side: 'bottom' },
                { page: '/Projects/{projectId}/Refunds', el: "[data-tour='refund-filters']", title: 'Lọc theo tình trạng', text: 'Cần hoàn, Tạm giữ (người nộp bị vô hiệu hóa), Chờ duyệt, Đã hoàn, Tất cả.' },
                { el: "[data-tour='refund-list']", title: 'Hàng chờ hoàn tiền', text: 'Mỗi dòng cho thấy số đã duyệt, đã hoàn và còn lại. Có thể hoàn nhiều lần cho đến khi đủ.' },
                { page: '/Expenses/Details/{refundExpenseId}', fallbackPage: '/Projects/{projectId}/Refunds', el: "[data-tour='refund-panel']", title: 'Quét VietQR và ghi nhận', text: 'Trong giao dịch, quét mã VietQR của người nhận để chuyển khoản, rồi ghi nhận lần hoàn kèm ảnh chuyển khoản (bắt buộc).', side: 'left' }
            ]
        },

        /* ---------------------------------------------------------------- người xem */
        {
            id: 'viewer-ledger', group: 'viewer',
            title: 'Xem sổ, cảnh báo và hỏi đáp', desc: 'Tra sổ Thu · Chi, đọc cảnh báo và hỏi WIGO bằng câu thường ngày.',
            requires: { proj: ['owner', 'approver', 'viewer', 'admin'], text: 'Cần ít nhất vai trò Người xem ở một dự án.' },
            steps: [
                { page: '/Projects/Details/{projectId}', el: "[data-tour='tab-expenses']", title: 'Tab Thu · Chi', text: 'Sổ Thu · Chi của dự án nằm ở tab này.', side: 'bottom' },
                { page: '/Expenses?projectId={projectId}', el: "[data-tour='ledger-filters']", title: 'Tìm và lọc', text: 'Tìm theo mã, nội dung, người gửi, nguồn tài trợ; lọc theo Thu / Chi và trạng thái.' },
                { el: "[data-tour='ledger-table']", title: 'Sổ giao dịch', text: 'Mỗi dòng là một giao dịch. Bạn chỉ xem, không duyệt được.' },
                { page: '/Expenses/Details/{expenseId}', fallbackPage: '/Expenses?projectId={projectId}', el: "[data-tour='anomaly-box']", title: 'Cảnh báo bất thường', text: 'Trong chi tiết giao dịch, khung này liệt kê các cảnh báo theo luật kèm lý do.', side: 'left' },
                { el: "[data-tour='ask-wigo']", title: 'Hỏi WIGO về sổ', text: 'Hỏi tắt như "Có khoản nào bất thường?" hay "Đã chi bao nhiêu cho từng hạng mục?". Câu trả lời tra thẳng từ sổ.', side: 'bottom', align: 'end' }
            ]
        },

        /* ---------------------------------------------------------------- thành viên nộp */
        {
            id: 'member-submit', group: 'member',
            title: 'Nộp giao dịch có đọc hóa đơn bằng AI', desc: 'Tải hóa đơn, để AI điền giúp, chọn chi từ quỹ hay tự ứng trước cần hoàn.',
            requires: { sys: ['Member'], proj: ['owner', 'approver', 'viewer', 'submitter', 'admin'], text: 'Cần tài khoản Thành viên (đăng nhập bằng số điện thoại) có quyền nộp ở một dự án.' },
            steps: [
                { page: '/Expenses/Create?projectId={projectId}', el: "[data-tour='submit-aside']", title: 'Bạn đang nộp cho dự án nào', text: 'Khung này cho biết dự án nhận giao dịch. Nếu thuộc nhiều dự án, bạn đổi dự án ở đây.', side: 'right' },
                { el: "[data-tour='submit-form']", title: 'Thông tin giao dịch', text: 'Chọn Khoản chi hoặc Khoản thu, rồi điền người gửi, hoạt động và mục đích.' },
                { el: "[data-tour='refund-choice']", title: 'Chi từ quỹ hay tự ứng trước', text: '"Chi bằng tiền quỹ" nếu dùng tiền của dự án. "Tự ứng trước" nếu bạn trả bằng tiền mình: nhập tài khoản nhận lại để người duyệt hoàn tiền cho bạn.' },
                { el: "[data-tour='submit-upload']", title: 'Tải chứng từ', text: 'Tải ảnh chuyển khoản và hóa đơn (ảnh hoặc PDF; mỗi file một hóa đơn). AI đọc ngay khi bạn chọn file.', side: 'top' },
                { el: "[data-tour='ocr-panel']", missingNote: '(Phần này hiện ra sau khi bạn tải ảnh hóa đơn lên)', title: 'Thẻ hóa đơn do AI đọc', text: 'Sau khi tải file, mỗi hóa đơn hiện thành một thẻ gồm đơn vị bán, ngày, số tiền và các món. Bạn kiểm tra, sửa nếu AI đọc sai.', side: 'top' },
                { el: "[data-tour='tx-card']", missingNote: '(Phần này hiện ra sau khi bạn tải ảnh hóa đơn lên)', title: 'Kiểm tra trước khi gửi', text: 'Bước 2 tổng hợp thông tin giao dịch (đơn vị bán, ngày, tổng tiền, hạng mục, nguồn tài trợ) để bạn xác nhận rồi gửi.', side: 'top' }
            ]
        },
        {
            id: 'member-track', group: 'member',
            title: 'Theo dõi trạng thái và bổ sung chứng từ', desc: 'Xem giao dịch đã nộp được duyệt chưa và gửi lại ảnh khi bị yêu cầu bổ sung.',
            requires: { sys: ['Member'], proj: ['owner', 'approver', 'viewer', 'submitter', 'admin'], text: 'Cần tài khoản Thành viên (đăng nhập bằng số điện thoại) có quyền nộp ở một dự án.' },
            steps: [
                { page: '/Expenses/MyExpenses?projectId={projectId}', el: "[data-tour='my-summary']", title: 'Tóm tắt giao dịch của bạn', text: 'Bao nhiêu giao dịch đã ghi nhận, chờ duyệt, cần bổ sung.' },
                { el: "[data-tour='my-list']", title: 'Bấm vào một giao dịch', text: 'Giao dịch "Cần bổ sung" có viền vàng kèm ghi chú của người duyệt. Mở thẻ ra, bấm "Gửi lại ảnh" để nộp thêm chứng từ; giao dịch quay về "Chờ duyệt".' },
                { el: "[data-tour='my-new']", title: 'Nộp giao dịch tiếp theo', text: 'Bản nháp đang nhập dở cũng hiện ở trang này và mở lại được trên mọi thiết bị.' }
            ]
        },

        /* ---------------------------------------------------------------- nhà tài trợ */
        {
            id: 'sponsor-dashboard', group: 'sponsor',
            title: 'Theo dõi dự án bạn tài trợ', desc: 'Đã góp, đã chi, còn lại; chứng từ đã che; hỏi về một khoản chi; báo khoản góp.',
            requires: { proj: ['sponsor'], text: 'Cần là Nhà tài trợ của ít nhất một dự án.' },
            steps: [
                { page: '/Sponsor/{projectId}', el: "[data-tour='sponsor-total']", title: 'Toàn dự án', text: 'Tổng tiền vào, tiền ra và số dư của cả dự án, cùng công thức với sổ của Trưởng dự án.' },
                { el: "[data-tour='sponsor-mine']", title: 'Phần của bạn', text: 'Đã góp, đã chi và còn lại theo từng nguồn tài trợ gắn với bạn.' },
                { el: "[data-tour='sponsor-flow']", title: 'Dòng tiền và chứng từ đã che', text: 'Từng khoản chi của dự án. Ảnh chứng từ bạn thấy luôn là bản đã che thông tin cá nhân. Mở một khoản để "Hỏi về khoản chi này".' },
                { el: "[data-tour='sponsor-contributions']", title: 'Khoản đã chuyển', text: 'Bạn báo khoản đã chuyển kèm chứng từ; Trưởng dự án xác nhận thì số tiền mới cộng vào nguồn của bạn.' },
                { el: "[data-tour='sponsor-questions']", title: 'Câu hỏi của bạn', text: 'Các câu hỏi bạn đã gửi và câu trả lời của Trưởng dự án.' }
            ]
        },

        /* ---------------------------------------------------------------- người ngoài */
        {
            id: 'guest-submit', group: 'guest', guest: true,
            title: 'Nộp chứng từ qua link người ngoài', desc: 'Dành cho khách mời, nhà cung cấp, tình nguyện viên: nộp và nhận lại tiền, không cần tài khoản.',
            requires: { guest: true, text: 'Cần một link nộp cho người ngoài còn hiệu lực ở dự án bạn quản lý (tạo ở tab Chia sẻ). Người ngoài mở link và bấm "Hướng dẫn" ngay trên form.' },
            steps: [
                { page: '/g/{guestToken}', el: "[data-tour='submit-aside']", title: 'Link của bạn có giới hạn', text: 'Link dùng đến một ngày nhất định, có thể giới hạn số tiền mỗi giao dịch và hạng mục được chọn.', side: 'right' },
                { el: "[data-tour='refund-choice']", title: 'Thông tin để nhận lại tiền', text: 'Khai họ tên, số điện thoại và tài khoản ngân hàng nhận hoàn tiền (có thể đọc từ ảnh mã QR VietQR). Người phụ trách sẽ chuyển khoản lại cho bạn.' },
                { el: "[data-tour='submit-form']", title: 'Thông tin giao dịch', text: 'Điền hoạt động và mục đích khoản chi.' },
                { el: "[data-tour='submit-upload']", title: 'Tải hóa đơn', text: 'Tải ảnh hoặc PDF hóa đơn. AI đọc giúp để bạn khỏi gõ tay. Sau khi gửi bạn nhận mã theo dõi để xem giao dịch được duyệt chưa.', side: 'top' }
            ]
        },

        /* ---------------------------------------------------------------- admin */
        {
            id: 'admin-users', group: 'admin',
            title: 'Quản lý tài khoản và phòng thử OCR', desc: 'Tạo tài khoản, khóa / mở, đặt mật khẩu tạm, khung tài khoản demo; so sánh model OCR.',
            requires: { sys: ['Admin', 'SuperAdmin'], text: 'Chỉ dành cho Admin.' },
            steps: [
                { page: '/Projects', el: "[data-tour='nav-users']", elMobile: "[data-tour='menu-button']", title: 'Mục Người dùng', text: 'Admin quản lý mọi tài khoản ở đây.', side: 'right' },
                { page: '/Users', el: "[data-tour='users-create']", title: 'Tạo tài khoản', text: 'Tạo tài khoản với mật khẩu tạm; người dùng phải đổi mật khẩu ở lần đăng nhập đầu.' },
                { el: "[data-tour='users-list']", title: 'Danh sách tài khoản', text: 'Tìm kiếm, khóa hoặc mở khóa, đặt lại mật khẩu tạm và đổi vai trò hệ thống cho từng tài khoản.' },
                { el: "[data-tour='users-demo']", title: 'Tài khoản demo', text: 'Khung dành riêng cho tài khoản demo: gỡ khóa đăng nhập và xóa bộ đếm giới hạn dùng trong ngày (chỉ SuperAdmin).' },
                { page: '/OcrLab', el: "[data-tour='ocr-default']", title: 'Model OCR mặc định', text: 'Chọn model đọc chứng từ cho luồng nộp giao dịch. Bảng dưới liệt kê model kèm giá.', onlySys: ['Admin'] },
                { el: "[data-tour='ocr-quick']", title: 'Thử nhanh một ảnh', text: 'Tải một ảnh hoặc PDF để so kết quả giữa nhiều model trước khi đổi mặc định.', onlySys: ['Admin'] }
            ]
        }
    ];

    window.WigoTours = { groups: groups, tours: tours };
})();

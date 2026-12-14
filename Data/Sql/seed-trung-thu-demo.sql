/* =====================================================================================
   WIGO · Dữ liệu mẫu cho dự án "Trung thu cho em 2026"
   - Chạy trên database WigoDb SAU KHI đã chạy migration AddTraceAccessAlerts.
   - Chạy lại nhiều lần được: mọi dòng mẫu được đánh dấu SubmitterIp / IpAddress = 'seed-demo'
     và bị xóa trước khi chèn lại.
   - Số tiền: âm = khoản chi, dương = khoản thu. TransactionDate = giờ Việt Nam, CreatedDate/ReviewedAt = UTC.
   - Có sẵn các tình huống để thử luật cảnh báo: chia nhỏ sát ngưỡng duyệt, nhà cung cấp lặp lại số tròn,
     chi ngoài thời gian dự án, khoản lớn bất thường, trùng số hóa đơn, không có chứng từ.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @pid int = (SELECT TOP 1 Id FROM Projects WHERE Name LIKE N'Trung thu cho em%' ORDER BY Id);

IF @pid IS NULL
BEGIN
    INSERT INTO Projects (Name, Organization, Description, Budget, Status, IsArchived, CreatedDate, StartDate, EndDate,
                          PublicEnabled, SubmissionsOpen, Location, ImpactNote, ImpactItems, ApprovalThreshold)
    VALUES (N'Trung thu cho em 2026', N'Nhóm Nắng Ấm', N'Đêm hội Trung thu và quà cho trẻ em vùng khó khăn', 50000000, 1, 0,
            '2026-08-01T02:00:00', '2026-08-12', '2026-09-30', 1, 1, N'TP.HCM và Lâm Đồng',
            N'120 phần quà, 1 đêm hội, 3 điểm trường', N'gift|120|Phần quà;users|1|Đêm hội;graduation-cap|3|Điểm trường', 5000000);
    SET @pid = SCOPE_IDENTITY();
END;

UPDATE Projects
SET StartDate = '2026-08-12', EndDate = '2026-09-30', ApprovalThreshold = 5000000, PublicEnabled = 1, SubmissionsOpen = 1
WHERE Id = @pid;

/* ---------- hạng mục ngân sách & nguồn tài trợ (chỉ thêm nếu dự án chưa có) ---------- */
IF NOT EXISTS (SELECT 1 FROM BudgetCategories WHERE ProjectId = @pid)
    INSERT INTO BudgetCategories (ProjectId, Name, Total, Color, SortOrder) VALUES
        (@pid, N'Quà tặng trẻ em',       18000000, '#5f31a8', 1),
        (@pid, N'Vận chuyển & hậu cần',  10000000, '#f49e1b', 2),
        (@pid, N'Truyền thông',           7000000, '#8f6bc5', 3),
        (@pid, N'Hoạt động & địa điểm',  15000000, '#2f7d68', 4);

IF NOT EXISTS (SELECT 1 FROM FundingSources WHERE ProjectId = @pid)
    INSERT INTO FundingSources (ProjectId, Name, Amount) VALUES
        (@pid, N'Quỹ Vì Trẻ Em', 30000000),
        (@pid, N'Quỹ vận hành',  20000000);

/* ---------- xóa dữ liệu mẫu cũ ---------- */
DELETE FROM AuditLogs WHERE IpAddress = 'seed-demo' AND ProjectId = @pid;
DELETE FROM LeadNotifications WHERE ExpenseId IN (SELECT Id FROM Expenses WHERE ProjectId = @pid AND SubmitterIp = 'seed-demo');
DELETE FROM TrackingTokens WHERE ExpenseId IN (SELECT Id FROM Expenses WHERE ProjectId = @pid AND SubmitterIp = 'seed-demo');
DELETE FROM Expenses WHERE ProjectId = @pid AND SubmitterIp = 'seed-demo';

/* ---------- giao dịch mẫu ----------
   Status: 1 = Chờ duyệt, 2 = Cần bổ sung, 3 = Đã ghi nhận, 4 = Từ chối                                   */
DECLARE @rows TABLE (
    Title nvarchar(500), Submitter nvarchar(100), Payer nvarchar(100), Recipient nvarchar(150), Amount decimal(18,2),
    TxDate datetime2, Category nvarchar(100), Funding nvarchar(150), Vendor nvarchar(200), Invoice nvarchar(100),
    Status int, SubmittedUtc datetime2, Evidence nvarchar(100), Items nvarchar(max), Note nvarchar(500),
    ReviewedUtc datetime2 NULL, NoEvidence bit, NoEvidenceReason nvarchar(500), Activity nvarchar(200));

INSERT INTO @rows VALUES
-- ===== Quà tặng trẻ em =====
(N'Mua 120 lồng đèn giấy',            N'Nguyễn Minh Anh', N'Nguyễn Minh Anh', N'Xưởng lồng đèn Phú Bình', -3600000, '2026-08-14T09:20', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'Xưởng lồng đèn Phú Bình', N'PB-140826', 3, '2026-08-14T03:05', 'transfer,invoice', N'[{"name":"Lồng đèn giấy kéo quân","quantity":120,"unitPrice":30000}]', NULL, '2026-08-14T10:00', 0, NULL, N'Chuẩn bị quà tặng trẻ em'),
(N'Sách tranh thiếu nhi',             N'Lê Thảo Vy',      N'Lê Thảo Vy',      N'Nhà sách FAHASA',         -2450000, '2026-08-16T15:40', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'Nhà sách FAHASA',         N'HD-031552', 3, '2026-08-16T09:02', 'transfer,invoice', N'[{"name":"Truyện tranh Doraemon","quantity":50,"unitPrice":25000},{"name":"Sách tô màu","quantity":60,"unitPrice":20000}]', NULL, '2026-08-16T12:30', 0, NULL, N'Chuẩn bị quà tặng trẻ em'),
(N'Bánh trung thu thiếu nhi',         N'Nguyễn Minh Anh', N'Nguyễn Minh Anh', N'Hỷ Lâm Môn',              -4680000, '2026-08-28T08:45', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'Hỷ Lâm Môn',              N'HLM-2408',  3, '2026-08-28T02:12', 'transfer,invoice', N'[{"name":"Bánh trung thu thiếu nhi","quantity":120,"unitPrice":39000}]', NULL, '2026-08-28T06:40', 0, NULL, N'Chuẩn bị quà tặng trẻ em'),
(N'Kẹo và sữa hộp',                   N'Phạm Quốc Bảo',   N'Phạm Quốc Bảo',   N'Bách hóa Xanh Q.7',       -1980000, '2026-09-02T18:10', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'Bách hóa Xanh Q.7',       N'BHX-77120', 3, '2026-09-02T11:25', 'invoice',          N'[{"name":"Sữa hộp 180ml","quantity":120,"unitPrice":9500},{"name":"Kẹo dẻo","quantity":40,"unitPrice":21000}]', NULL, '2026-09-03T02:10', 0, NULL, N'Chuẩn bị quà tặng trẻ em'),
(N'Đồ chơi lắp ráp',                  N'Lê Thảo Vy',      N'Lê Thảo Vy',      N'Shopee - Đồ chơi Bé Yêu', -2150000, '2026-09-05T21:30', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'Shopee - Đồ chơi Bé Yêu', N'SPX-2609051', 1, '2026-09-05T15:02', 'ecommerce', N'[{"name":"Bộ lắp ráp mini","quantity":43,"unitPrice":50000}]', NULL, NULL, 0, NULL, N'Chuẩn bị quà tặng trẻ em'),
(N'Túi quà vải in logo',              N'Nguyễn Minh Anh', N'Nguyễn Minh Anh', N'In Ấn Sài Gòn',           -1440000, '2026-09-06T10:00', N'Quà tặng trẻ em', N'Quỹ Vì Trẻ Em', N'In Ấn Sài Gòn',           N'ISG-0906',  2, '2026-09-06T03:40', 'transfer', N'[]', N'Ảnh chuyển khoản bị cắt mất phần số tiền. Vui lòng chụp lại toàn màn hình.', '2026-09-06T08:00', 0, NULL, N'Chuẩn bị quà tặng trẻ em'),

-- ===== Vận chuyển & hậu cần (Nhà xe Minh Tâm lặp lại, số tròn) =====
(N'Thuê xe 16 chỗ đi Lâm Đồng',       N'Trần Gia Huy',    N'Trần Gia Huy',    N'Nhà xe Minh Tâm',         -2800000, '2026-08-20T06:00', N'Vận chuyển & hậu cần', N'Quỹ vận hành', N'Nhà xe Minh Tâm',  N'PX-8821', 3, '2026-08-20T01:15', 'transfer,invoice', N'[]', NULL, '2026-08-20T09:00', 0, NULL, N'Vận chuyển và hậu cần'),
(N'Thuê xe tải chở quà',              N'Trần Gia Huy',    N'Trần Gia Huy',    N'Nhà xe Minh Tâm',         -3000000, '2026-09-10T07:30', N'Vận chuyển & hậu cần', N'Quỹ vận hành', N'Nhà xe Minh Tâm',  N'PX-9104', 3, '2026-09-10T02:00', 'transfer', N'[]', NULL, '2026-09-10T05:30', 0, NULL, N'Vận chuyển và hậu cần'),
(N'Thuê xe đón tình nguyện viên',     N'Trần Gia Huy',    N'Trần Gia Huy',    N'Nhà xe Minh Tâm',         -2500000, '2026-09-26T05:45', N'Vận chuyển & hậu cần', N'Quỹ vận hành', N'Nhà xe Minh Tâm',  N'PX-9260', 1, '2026-09-26T01:10', 'transfer', N'[]', NULL, NULL, 0, NULL, N'Vận chuyển và hậu cần'),
(N'Xăng xe và phí cầu đường',         N'Võ Hoàng Long',   N'Võ Hoàng Long',   N'Petrolimex CH 12',        -  640000, '2026-09-27T16:20', N'Vận chuyển & hậu cần', N'Quỹ vận hành', N'Petrolimex CH 12', N'PLX-55821', 3, '2026-09-27T10:00', 'invoice', N'[]', NULL, '2026-09-28T01:00', 0, NULL, N'Vận chuyển và hậu cần'),
-- chi ngoài thời gian dự án (sau 30/09)
(N'Trả xe và vệ sinh xe',             N'Trần Gia Huy',    N'Trần Gia Huy',    N'Nhà xe Minh Tâm',         -  500000, '2026-10-03T09:00', N'Vận chuyển & hậu cần', N'Quỹ vận hành', N'Nhà xe Minh Tâm',  N'PX-1003', 1, '2026-10-03T03:00', 'transfer', N'[]', NULL, NULL, 0, NULL, N'Vận chuyển và hậu cần'),

-- ===== Truyền thông (khoản lớn bất thường) =====
(N'In 30 poster A2',                  N'Nguyễn Minh Anh', N'Nguyễn Minh Anh', N'In Nhanh 24h',            -  450000, '2026-08-22T14:21', N'Truyền thông', N'Quỹ vận hành', N'In Nhanh 24h',    N'IN-220826', 3, '2026-08-22T07:40', 'invoice', N'[{"name":"Poster A2","quantity":30,"unitPrice":15000}]', NULL, '2026-08-22T09:00', 0, NULL, N'Truyền thông dự án'),
(N'In băng rôn sự kiện',              N'Phạm Quốc Bảo',   N'Phạm Quốc Bảo',   N'In Nhanh 24h',            -  380000, '2026-08-30T10:05', N'Truyền thông', N'Quỹ vận hành', N'In Nhanh 24h',    N'IN-300826', 3, '2026-08-30T03:30', 'invoice', N'[{"name":"Băng rôn 1x4m","quantity":2,"unitPrice":190000}]', NULL, '2026-08-30T06:00', 0, NULL, N'Truyền thông dự án'),
(N'Quảng cáo Facebook tuần 1',        N'Lê Thảo Vy',      N'Lê Thảo Vy',      N'Meta Platforms',          -  500000, '2026-09-01T20:00', N'Truyền thông', N'Quỹ vận hành', N'Meta Platforms',  N'FB-0901', 3, '2026-09-01T13:10', 'transfer', N'[]', NULL, '2026-09-02T01:00', 0, NULL, N'Truyền thông dự án'),
(N'Quay dựng video recap',            N'Phạm Quốc Bảo',   N'Phạm Quốc Bảo',   N'Studio Ánh Dương',        - 2400000, '2026-09-29T19:00', N'Truyền thông', N'Quỹ vận hành', N'Studio Ánh Dương', N'SAD-2909', 1, '2026-09-29T13:30', 'transfer,invoice', N'[{"name":"Quay & dựng video 3 phút","quantity":1,"unitPrice":2400000}]', NULL, NULL, 0, NULL, N'Truyền thông dự án'),

-- ===== Hoạt động & địa điểm (nhiều khoản sát ngưỡng duyệt 5.000.000₫ của cùng một người) =====
(N'Thuê sân khấu đêm hội',            N'Võ Hoàng Long',   N'Võ Hoàng Long',   N'Sân khấu Hoàng Gia',      -4900000, '2026-09-18T09:00', N'Hoạt động & địa điểm', N'Quỹ Vì Trẻ Em', N'Sân khấu Hoàng Gia', N'SKHG-1809', 3, '2026-09-18T03:00', 'transfer,invoice', N'[]', NULL, '2026-09-18T07:00', 0, NULL, N'Đêm hội Trung thu 30/09'),
(N'Thuê âm thanh ánh sáng',           N'Võ Hoàng Long',   N'Võ Hoàng Long',   N'Âm thanh Thành Công',     -4700000, '2026-09-20T10:30', N'Hoạt động & địa điểm', N'Quỹ Vì Trẻ Em', N'Âm thanh Thành Công', N'ATTC-2009', 1, '2026-09-20T04:00', 'transfer,invoice', N'[]', NULL, NULL, 0, NULL, N'Đêm hội Trung thu 30/09'),
(N'Trang trí sân khấu',               N'Võ Hoàng Long',   N'Võ Hoàng Long',   N'Hoa & Decor Mây',         -4600000, '2026-09-22T15:00', N'Hoạt động & địa điểm', N'Quỹ Vì Trẻ Em', N'Hoa & Decor Mây',  N'HDM-2209', 1, '2026-09-22T09:00', 'transfer', N'[]', NULL, NULL, 0, NULL, N'Đêm hội Trung thu 30/09'),
-- trùng số hóa đơn với dòng "Trang trí sân khấu"
(N'Trang trí cổng chào',              N'Phạm Quốc Bảo',   N'Phạm Quốc Bảo',   N'Hoa & Decor Mây',         -1200000, '2026-09-23T11:00', N'Hoạt động & địa điểm', N'Quỹ Vì Trẻ Em', N'Hoa & Decor Mây',  N'HDM-2209', 1, '2026-09-23T05:20', 'invoice', N'[]', NULL, NULL, 0, NULL, N'Đêm hội Trung thu 30/09'),
-- không có chứng từ (nhập tay / giọng nói)
(N'Mua nước uống ở chợ cho tình nguyện viên', N'Trần Gia Huy', N'Trần Gia Huy', N'Cô Ba bán nước chợ Tân Mỹ', -  350000, '2026-09-30T07:30', N'Hoạt động & địa điểm', N'Quỹ vận hành', N'Chợ Tân Mỹ', NULL, 1, '2026-09-30T01:10', '', N'[{"name":"Thùng nước suối","quantity":5,"unitPrice":70000}]', NULL, NULL, 1, N'Mua ở chợ / người bán không xuất hóa đơn', N'Đêm hội Trung thu 30/09'),
-- bị từ chối
(N'Ăn tối nhóm sau buổi họp',         N'Lê Thảo Vy',      N'Lê Thảo Vy',      N'Quán Nướng Phố',          -1650000, '2026-08-25T20:30', N'Hoạt động & địa điểm', N'Quỹ vận hành', N'Quán Nướng Phố', N'QNP-2508', 4, '2026-08-25T14:00', 'invoice', N'[]', N'Chi phí ăn uống nội bộ không nằm trong ngân sách dự án.', '2026-08-26T02:00', 0, NULL, N'Đêm hội Trung thu 30/09'),

-- ===== Khoản thu =====
(N'Bán áo gây quỹ đợt 1',             N'Lê Thảo Vy',      N'Người mua tại sự kiện', N'Quỹ dự án',          3600000, '2026-08-20T21:10', N'Bán hàng gây quỹ', N'Quỹ vận hành', N'Gian hàng gây quỹ', N'THU-200826', 3, '2026-08-20T14:20', 'transfer', N'[{"name":"Áo gây quỹ","quantity":12,"unitPrice":300000}]', NULL, '2026-08-21T01:00', 0, NULL, N'Bán hàng gây quỹ'),
(N'Đấu giá tranh thiếu nhi',          N'Nguyễn Minh Anh', N'Anh Trần Đức',          N'Quỹ dự án',          2500000, '2026-09-12T20:00', N'Đấu giá gây quỹ',  N'Quỹ vận hành', N'Anh Trần Đức',      N'THU-120926', 3, '2026-09-12T13:30', 'transfer', N'[]', NULL, '2026-09-13T02:00', 0, NULL, N'Đấu giá gây quỹ'),
(N'Quyên góp cá nhân qua chuyển khoản', N'Phạm Quốc Bảo', N'Chị Nguyễn Hồng',       N'Quỹ dự án',          1000000, '2026-09-15T08:15', N'Quyên góp cá nhân', N'Quỹ vận hành', N'Chị Nguyễn Hồng',  N'THU-150926', 1, '2026-09-15T01:30', 'transfer', N'[]', NULL, NULL, 0, NULL, N'Quyên góp cá nhân');

INSERT INTO Expenses (ProjectId, Description, SubmitterName, PayerName, RecipientName, Amount, Currency, TransactionDate, Category,
                      FundingSourceName, Vendor, InvoiceNumber, Status, CreatedDate, EvidenceKinds, ItemsJson, ReviewNote, Risk,
                      DocumentType, Activity, NoEvidence, NoEvidenceReason, ReviewedAt, ReviewedByName, SubmitterIp)
SELECT @pid, Title, Submitter, Payer, Recipient, Amount, N'VNĐ', TxDate, Category,
       Funding, Vendor, Invoice, Status, SubmittedUtc, NULLIF(Evidence, ''), Items, Note, 'none',
       CASE WHEN Amount > 0 THEN N'Phiếu thu' ELSE N'Hóa đơn / Chứng từ' END, Activity, NoEvidence, NoEvidenceReason,
       ReviewedUtc, CASE WHEN ReviewedUtc IS NULL THEN NULL ELSE N'Trần Bảo Anh' END, 'seed-demo'
FROM @rows;

/* ---------- nhật ký truy vết cho từng giao dịch mẫu ---------- */
INSERT INTO AuditLogs (ProjectId, ExpenseId, Action, ActorName, ActorRole, Detail, IpAddress, CreatedAt)
SELECT @pid, e.Id, 'submitted', e.SubmitterName, 'member',
       CONCAT(CASE WHEN e.Amount > 0 THEN N'+' ELSE N'−' END, FORMAT(ABS(e.Amount), 'N0', 'vi-VN'), N'₫ · ', e.Category, N' · ',
              CASE WHEN e.NoEvidence = 1 THEN CONCAT(N'không có chứng từ (', e.NoEvidenceReason, N')')
                   ELSE CONCAT(1 + LEN(ISNULL(e.EvidenceKinds, '')) - LEN(REPLACE(ISNULL(e.EvidenceKinds, ''), ',', '')), N' chứng từ') END),
       'seed-demo', e.CreatedDate
FROM Expenses e WHERE e.ProjectId = @pid AND e.SubmitterIp = 'seed-demo';

INSERT INTO AuditLogs (ProjectId, ExpenseId, Action, ActorName, ActorRole, Detail, IpAddress, CreatedAt)
SELECT @pid, e.Id,
       CASE e.Status WHEN 3 THEN 'approved' WHEN 2 THEN 'needs_more' ELSE 'rejected' END,
       e.ReviewedByName, 'lead',
       ISNULL(e.ReviewNote, CASE WHEN e.Amount > 0 THEN N'Người phụ trách đã kiểm tra và chấp nhận khoản thu.' ELSE N'Người phụ trách đã kiểm tra và chấp nhận khoản chi.' END),
       'seed-demo', e.ReviewedAt
FROM Expenses e WHERE e.ProjectId = @pid AND e.SubmitterIp = 'seed-demo' AND e.ReviewedAt IS NOT NULL;

/* ---------- vài thao tác cấp dự án cho "Lịch sử thao tác" ---------- */
INSERT INTO AuditLogs (ProjectId, ExpenseId, Action, ActorName, ActorRole, Detail, IpAddress, CreatedAt) VALUES
(@pid, NULL, 'project_created',  N'Trần Bảo Anh', 'lead', N'Trung thu cho em 2026 · ngân sách 50.000.000₫', 'seed-demo', '2026-08-01T02:00:00'),
(@pid, NULL, 'category_added',   N'Trần Bảo Anh', 'lead', N'Quà tặng trẻ em · 18.000.000₫',               'seed-demo', '2026-08-01T02:05:00'),
(@pid, NULL, 'funding_added',    N'Trần Bảo Anh', 'lead', N'Quỹ Vì Trẻ Em · 30.000.000₫',                 'seed-demo', '2026-08-01T02:08:00'),
(@pid, NULL, 'public_on',        N'Trần Bảo Anh', 'lead', NULL,                                            'seed-demo', '2026-08-12T02:00:00'),
(@pid, NULL, 'report_exported',  N'Trần Bảo Anh', 'lead', N'PDF · có watermark · Gói Free',               'seed-demo', '2026-09-30T14:00:00');

COMMIT TRANSACTION;

SELECT p.Name, COUNT(e.Id) AS GiaoDich,
       SUM(CASE WHEN e.Status = 3 AND e.Amount < 0 THEN -e.Amount ELSE 0 END) AS DaChi,
       SUM(CASE WHEN e.Status = 3 AND e.Amount > 0 THEN e.Amount ELSE 0 END)  AS DaThu,
       SUM(CASE WHEN e.Status IN (1, 2) THEN 1 ELSE 0 END)                    AS ChoXuLy
FROM Projects p LEFT JOIN Expenses e ON e.ProjectId = p.Id
WHERE p.Id = @pid
GROUP BY p.Name;

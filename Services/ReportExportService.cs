using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models.Enums;
using Wigo.Services.Rules;
using Wigo.ViewModels;

namespace Wigo.Services;

public class ReportExportService : IReportExportService
{
    private readonly WigoDbContext _context;

    public ReportExportService(WigoDbContext context)
    {
        _context = context;
    }

    public async Task<byte[]> GenerateExcelReportAsync(int? projectId, ExpenseStatus? status, string? type)
    {
        var query = _context.Expenses.AsNoTracking().AsQueryable();

        if (projectId.HasValue && projectId.Value > 0)
            query = query.Where(e => e.ProjectId == projectId.Value);
        if (status.HasValue)
            query = query.Where(e => e.Status == status.Value);
        if (type == "thu")
            query = query.Where(e => e.Amount > 0);
        else if (type == "chi")
            query = query.Where(e => e.Amount < 0);

        var items = await query.Include(e => e.Invoices).Include(e => e.Transfers).AsSplitQuery().OrderByDescending(e => e.CreatedDate).ToListAsync();

        using var package = new ExcelPackage();
        var ws = package.Workbook.Worksheets.Add("SoThuChi_WIGO");

        string[] headers = ["Mã GD", "Ngày tạo", "Nội dung", "Loại", "Số tiền (VNĐ)", "Trạng thái"];
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cells[1, i + 1].Value = headers[i];
            ws.Cells[1, i + 1].Style.Font.Bold = true;
        }

        for (int r = 0; r < items.Count; r++)
        {
            var item = items[r];
            int row = r + 2;
            ws.Cells[row, 1].Value = $"UII-{item.Id:D4}";
            ws.Cells[row, 2].Value = item.CreatedDate.ToString("dd/MM/yyyy HH:mm");
            ws.Cells[row, 3].Value = item.Description;
            ws.Cells[row, 4].Value = item.Amount >= 0 ? "Thu" : "Chi";
            ws.Cells[row, 5].Value = item.Amount;
            ws.Cells[row, 5].Style.Numberformat.Format = "#,##0";
            ws.Cells[row, 6].Value = WigoUi.StatusLabel(item.Status);
        }

        ws.Cells.AutoFitColumns();

        WriteInvoiceSheet(package, items.Select(e => WigoUiService.MapExpense(e, string.Empty)), 1, null);
        return await package.GetAsByteArrayAsync();
    }

    public async Task<byte[]> GeneratePdfReportAsync(int? projectId, bool onlyRecorded = false, bool onlyPublic = false)
    {
        var project = projectId.HasValue
            ? await _context.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId.Value)
            : await _context.Projects.AsNoTracking().FirstOrDefaultAsync();

        var query = _context.Expenses.AsNoTracking().AsQueryable();
        if (project != null)
            query = query.Where(e => e.ProjectId == project.Id);
        if (onlyRecorded)
            query = query.Where(e => e.Status == ExpenseStatus.Recorded);
        if (onlyPublic)
            query = query.Where(e => e.IsPublic);

        var items = await query.Include(e => e.Invoices).AsSplitQuery().OrderByDescending(e => e.CreatedDate).ToListAsync();
        // Chi tiết hóa đơn + dòng điều chỉnh (1w25-e). Cổng công khai: chỉ in cho khoản công khai (query đã lọc) và chỉ khi dự án còn bật mục "Sổ Thu · Chi công khai".
        var mapped = items.Select(e => WigoUiService.MapExpense(e, project?.Name ?? string.Empty)).ToList();
        var showInvoices = !onlyPublic || project == null || PortalSections.IsShown(project.PortalHiddenSections, PortalSections.Ledger);

        // 1w31 đợt 2: cổng công khai chỉ xuất khoản đã ghi sổ và công khai; dòng đối soát ghi số khoản đã ghi sổ nhưng ẩn.
        var hiddenCount = 0;
        decimal hiddenTotal = 0;
        if (onlyPublic && project != null)
        {
            var hidden = await _context.Expenses.AsNoTracking()
                .Where(e => e.ProjectId == project.Id && e.Status == ExpenseStatus.Recorded && !e.IsPublic)
                .Select(e => e.Amount).ToListAsync();
            hiddenCount = hidden.Count;
            hiddenTotal = hidden.Sum(a => Math.Abs(a));
        }

        // Ba ô tổng khớp trang cổng công khai (cùng công thức WigoUiService.MapProject): tiền vào = nguồn tài trợ + khoản thu đã ghi sổ,
        // tiền ra = mọi khoản chi đã ghi sổ (kể cả không công khai); không phụ thuộc bộ lọc onlyRecorded/onlyPublic của bảng giao dịch.
        decimal fundingTotal = 0, recordedIncome = 0;
        var fundingCount = 0;
        decimal totalIncome, totalExpense;
        if (project != null)
        {
            var fundingAmounts = await _context.FundingSources.AsNoTracking()
                .Where(f => f.ProjectId == project.Id).Select(f => f.Amount).ToListAsync();
            var recordedAmounts = await _context.Expenses.AsNoTracking()
                .Where(e => e.ProjectId == project.Id && e.Status == ExpenseStatus.Recorded).Select(e => e.Amount).ToListAsync();
            fundingCount = fundingAmounts.Count;
            fundingTotal = fundingAmounts.Sum();
            recordedIncome = recordedAmounts.Where(a => a > 0).Sum();
            totalIncome = fundingTotal + recordedIncome;
            totalExpense = recordedAmounts.Where(a => a < 0).Sum(a => -a);
        }
        else
        {
            totalIncome = items.Where(e => e.Amount > 0).Sum(e => e.Amount);
            totalExpense = items.Where(e => e.Amount < 0).Sum(e => Math.Abs(e.Amount));
        }
        var balance = totalIncome - totalExpense;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text("BÁO CÁO MINH BẠCH TÀI CHÍNH — WIGO").Bold().FontSize(16).FontColor(Colors.Purple.Darken2);
                    col.Item().Text($"Dự án: {project?.Name ?? "Tất cả dự án"} | Ngày xuất: {WigoUi.NowLocal():dd/MM/yyyy HH:mm}").FontSize(9).FontColor(Colors.Grey.Darken1);
                });

                page.Content().PaddingVertical(16).Column(col =>
                {
                    col.Item().PaddingBottom(12).Row(row =>
                    {
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Text($"Tiền vào: +{totalIncome:N0} ₫").Bold().FontColor(Colors.Green.Darken2);
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Text($"Tổng chi: -{totalExpense:N0} ₫").Bold().FontColor(Colors.Red.Darken2);
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Text($"Tồn quỹ: {balance:N0} ₫").Bold().FontColor(Colors.Purple.Darken2);
                    });

                    if (project != null)
                        col.Item().PaddingBottom(onlyPublic && hiddenCount > 0 ? 4 : 12).Text($"Gồm {fundingTotal:N0} ₫ từ {fundingCount} nguồn tài trợ + {recordedIncome:N0} ₫ khoản thu đã ghi nhận. Chỉ tính các khoản đã ghi nhận.").FontSize(9).FontColor(Colors.Grey.Darken1);

                    if (onlyPublic && hiddenCount > 0)
                        col.Item().PaddingBottom(12).Text($"{hiddenCount} khoản đã ghi sổ không công khai, tổng {hiddenTotal:N0} ₫ (đã tính vào tổng, không liệt kê bên dưới)").FontSize(9).FontColor(Colors.Grey.Darken1);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(65);
                            columns.ConstantColumn(70);
                            columns.RelativeColumn();
                            columns.ConstantColumn(95);
                            columns.ConstantColumn(80);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Mã GD").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Ngày").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Nội dung").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(5).AlignRight().Text("Số tiền").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Trạng thái").Bold();
                        });

                        foreach (var item in items)
                        {
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text($"UII-{item.Id:D4}");
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(item.CreatedDate.ToString("dd/MM/yyyy"));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(item.Description ?? "");
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).AlignRight().Text($"{(item.Amount >= 0 ? "+" : "-")}{Math.Abs(item.Amount):N0} ₫");
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(WigoUi.StatusLabel(item.Status));
                        }
                    });

                    if (showInvoices)
                    {
                        col.Item().Height(10);
                        AddInvoiceSection(col, mapped, "Chi tiết hóa đơn", onlyPublic);
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Hệ thống Quản lý Tài trợ Cộng đồng WIGO — Trang ");
                    x.CurrentPageNumber();
                });
            });
        });

        return document.GeneratePdf();
    }

    /// <summary>
    /// Bảng hóa đơn (mỗi hóa đơn một dòng) + dưới bảng các dòng điều chỉnh / lý do sửa số tiền. Trả số hóa đơn đã in (0 = không in gì).
    /// isPublic (cổng công khai): không in lý do sửa số tiền của người nộp (nội bộ), giống trang giao dịch công khai.
    /// </summary>
    private static int AddInvoiceSection(ColumnDescriptor col, List<WigoExpense> expenses, string title, bool isPublic)
    {
        var invoiceRows = expenses.SelectMany(e => e.EffectiveInvoices.Select(i => (E: e, I: i, Date: e.InvoiceDateOf(i)))).OrderBy(x => x.Date).ThenBy(x => x.E.Id).ToList();
        if (invoiceRows.Count > 0)
        {
            col.Item().Text(title).Bold().FontColor(Purple);
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(60); c.ConstantColumn(72); c.RelativeColumn(3); c.RelativeColumn(2); c.ConstantColumn(80); });
                t.Header(h =>
                {
                    foreach (var head in new[] { "Mã GD", "Ngày HĐ", "Người bán", "Số hóa đơn", "Tổng" })
                        h.Cell().Background(Colors.Grey.Lighten4).Padding(4).Text(head).Bold();
                });
                foreach (var (e, i, date) in invoiceRows)
                {
                    t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(e.Code);
                    t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(date.ToString("dd/MM/yyyy"));
                    t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(string.IsNullOrWhiteSpace(i.Vendor) ? "—" : i.Vendor);
                    t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(string.IsNullOrWhiteSpace(i.InvoiceNumber) ? "—" : i.InvoiceNumber);
                    t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).AlignRight().Text(WigoUi.Money(i.Amount));
                }
            });
            // 1w29 đợt 3: dưới bảng, mỗi hóa đơn có điều chỉnh hoặc lý do sửa số tiền thì ghi các dòng điều chỉnh, tạm tính → tổng và lý do.
            foreach (var (e, i, date) in invoiceRows.Where(x => x.I.Adjustments.Count > 0 || (!isPublic && !string.IsNullOrWhiteSpace(x.I.AmountEditReason))))
            {
                col.Item().PaddingLeft(8).Column(c =>
                {
                    c.Item().Text($"{e.Code} · {(string.IsNullOrWhiteSpace(i.Vendor) ? "—" : i.Vendor)} · {(string.IsNullOrWhiteSpace(i.InvoiceNumber) ? "—" : i.InvoiceNumber)}").Bold().FontSize(9);
                    foreach (var a in i.Adjustments)
                    {
                        var kind = a.Kind switch { "discount" => "Giảm giá", "fee" => "Phí", "tax" => "Thuế", _ => "Khác" };
                        var note = !InvoiceMath.AffectsTotal(a) ? " (đã gồm trong giá, không cộng)" : "";
                        c.Item().Text($"  {kind}: {(string.IsNullOrWhiteSpace(a.Label) ? kind : a.Label)}{(a.Rate.HasValue ? $" ({a.Rate.Value:0.##}%)" : "")}{note}: {(a.Amount < 0 ? "−" : "+")}{WigoUi.Money(Math.Abs(a.Amount))}").FontSize(9);
                    }
                    if (i.Adjustments.Count > 0)
                    {
                        var priced = i.Items.Where(x => x.UnitPrice != 0 || x.LineTotal.HasValue).ToList();
                        var baseAmount = priced.Count > 0 ? InvoiceMath.ItemsSubtotal(priced) : (i.Subtotal is > 0 ? i.Subtotal.Value : (decimal?)null);
                        var adjTotal = InvoiceMath.AdjustmentsTotal(i.Adjustments);
                        c.Item().Text(baseAmount != null
                            ? $"  Tạm tính {WigoUi.Money(baseAmount.Value)} {(adjTotal < 0 ? "−" : "+")} {WigoUi.Money(Math.Abs(adjTotal))} = {WigoUi.Money(baseAmount.Value + adjTotal)}; số tiền hóa đơn {WigoUi.Money(i.Amount)}"
                            : $"  Σ điều chỉnh {(adjTotal < 0 ? "−" : "+")}{WigoUi.Money(Math.Abs(adjTotal))}; số tiền hóa đơn {WigoUi.Money(i.Amount)}").FontSize(9);
                    }
                    if (!isPublic && !string.IsNullOrWhiteSpace(i.AmountEditReason))
                        c.Item().Text($"  Lý do người nộp sửa số tiền: {i.AmountEditReason}").FontSize(9).Italic();
                });
            }
        }
        return invoiceRows.Count;
    }

    // ------------------------------------------------------------------ project report (Report tab) with plan watermark

    private const string WatermarkText = "WIGO · BẢN MIỄN PHÍ";
    private const string Purple = "#5F31A8";

    public byte[] GenerateProjectReportPdf(WigoProjectPageVm vm, bool watermark)
    {
        var p = vm.Project;
        var recorded = vm.Expenses.Where(e => e.Status == ExpenseStatus.Recorded).OrderBy(e => e.TransactionDate).ToList();
        var balance = p.Received - p.Spent;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(x => x.FontSize(9.5f));

                if (watermark)
                    page.Background().AlignCenter().AlignMiddle().Rotate(-35)
                        .Text(WatermarkText).FontSize(54).Bold().FontColor(Colors.Grey.Lighten3);

                page.Header().PaddingBottom(10).Column(col =>
                {
                    col.Item().Text("Báo cáo tài chính & tác động").Bold().FontSize(17).FontColor(Purple);
                    col.Item().Text($"{p.Name} · {p.Organization} · {p.Period}").FontSize(9).FontColor(Colors.Grey.Darken1);
                    col.Item().Text($"Xuất lúc {WigoUi.NowLocal():dd/MM/yyyy HH:mm} · {WigoPlan.Label}").FontSize(8).FontColor(Colors.Grey.Medium);
                });

                page.Content().Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("1. Tổng quan nguồn tiền").Bold().FontColor(Purple);
                    col.Item().Row(row =>
                    {
                        void Box(string label, string value) => row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().Text(value).Bold().FontSize(12);
                        });
                        Box($"Đã nhận ({p.FundingSources.Count} nguồn tài trợ)", WigoUi.Money(p.Received));
                        Box($"Đã chi ({p.RecordedCount} giao dịch)", WigoUi.Money(p.Spent));
                        Box("Số dư", WigoUi.Money(balance));
                    });

                    col.Item().Text("2. Chi theo hạng mục cam kết").Bold().FontColor(Purple);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(2); c.RelativeColumn(2); c.ConstantColumn(40); });
                        t.Header(h =>
                        {
                            foreach (var head in new[] { "Hạng mục", "Ngân sách", "Đã chi", "%" })
                                h.Cell().Background(Colors.Grey.Lighten4).Padding(5).Text(head).Bold();
                        });
                        foreach (var c in p.Categories)
                        {
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(c.Name);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).AlignRight().Text(WigoUi.Money(c.Total));
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).AlignRight().Text(WigoUi.Money(c.Spent)).Bold();
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).AlignRight().Text($"{c.Percent}%");
                        }
                    });

                    col.Item().Text("3. Sổ Thu · Chi đã ghi nhận").Bold().FontColor(Purple);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.ConstantColumn(56); c.ConstantColumn(66); c.RelativeColumn(3); c.RelativeColumn(2); c.ConstantColumn(84); });
                        t.Header(h =>
                        {
                            foreach (var head in new[] { "Mã", "Ngày", "Nội dung", "Hạng mục", "Số tiền" })
                                h.Cell().Background(Colors.Grey.Lighten4).Padding(4).Text(head).Bold();
                        });
                        foreach (var e in recorded)
                        {
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(e.Code);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(e.Date);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(e.NoEvidence ? $"{e.Title} (không có chứng từ)" : e.Title);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(e.Category);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4).AlignRight().Text((e.IsIncome ? "+" : "−") + WigoUi.Money(e.Amount))
                                .FontColor(e.IsIncome ? Colors.Green.Darken2 : Colors.Black);
                        }
                    });

                    // 4. Hóa đơn (1w23 đợt 3): mỗi hóa đơn của các giao dịch đã ghi nhận một dòng, sắp theo ngày hóa đơn (dùng chung với PDF Reports/Portal).
                    var invoiceCount = AddInvoiceSection(col, recorded, "4. Hóa đơn của các giao dịch đã ghi nhận", isPublic: false);

                    col.Item().Text($"{(invoiceCount > 0 ? 5 : 4)}. Tác động do ban tổ chức nhập").Bold().FontColor(Purple);
                    col.Item().Background(Colors.Orange.Lighten5).Padding(8).Text(string.IsNullOrWhiteSpace(p.ImpactNote) ? "Chưa cập nhật" : p.ImpactNote);
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text(watermark ? "Tạo bằng WIGO — Gói Free (có watermark)" : $"Tạo bằng WIGO — {WigoPlan.Label}").FontSize(8).FontColor(Colors.Grey.Medium);
                    r.ConstantItem(60).AlignRight().Text(x => { x.Span("Trang ").FontSize(8); x.CurrentPageNumber().FontSize(8); });
                });
            });
        }).GeneratePdf();
    }

    public byte[] GenerateProjectReportExcel(WigoProjectPageVm vm, bool watermark)
    {
        var p = vm.Project;
        using var package = new ExcelPackage();

        void Brand(ExcelWorksheet ws, int lastCol)
        {
            if (!watermark) return;
            ws.HeaderFooter.OddHeader.CenteredText = WatermarkText;
            ws.HeaderFooter.OddFooter.CenteredText = "Tạo bằng WIGO — Gói Free (có watermark)";
            ws.Cells[1, 1, 1, lastCol].Merge = true;
            ws.Cells[1, 1].Value = WatermarkText + " — nâng cấp Pro/Business để xuất bản không watermark";
            ws.Cells[1, 1].Style.Font.Bold = true;
            ws.Cells[1, 1].Style.Font.Color.SetColor(System.Drawing.Color.FromArgb(0x5F, 0x31, 0xA8));
            ws.Cells[1, 1].Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            ws.Cells[1, 1].Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(0xF1, 0xEA, 0xFB));
        }

        var ledger = package.Workbook.Worksheets.Add("Sổ Thu · Chi");
        var top = watermark ? 3 : 1;
        Brand(ledger, 9);
        var headers = new[] { "Mã", "Ngày", "Loại", "Nội dung", "Hạng mục", "Nguồn tài trợ", "Đơn vị / người nhận tiền", "Số tiền", "Chứng từ" };
        for (var i = 0; i < headers.Length; i++) { ledger.Cells[top, i + 1].Value = headers[i]; ledger.Cells[top, i + 1].Style.Font.Bold = true; }
        var row = top + 1;
        foreach (var e in vm.Expenses.Where(e => e.Status == ExpenseStatus.Recorded).OrderBy(e => e.TransactionDate))
        {
            ledger.Cells[row, 1].Value = e.Code;
            ledger.Cells[row, 2].Value = e.Date;
            ledger.Cells[row, 3].Value = e.IsIncome ? "Thu" : "Chi";
            ledger.Cells[row, 4].Value = e.Title;
            ledger.Cells[row, 5].Value = e.Category;
            ledger.Cells[row, 6].Value = e.FundingSource;
            ledger.Cells[row, 7].Value = e.Recipient;
            ledger.Cells[row, 8].Value = e.IsIncome ? e.Amount : -e.Amount;
            ledger.Cells[row, 8].Style.Numberformat.Format = "#,##0";
            ledger.Cells[row, 9].Value = e.NoEvidence ? "Không có chứng từ" : $"{Math.Max(e.EvidenceUrls.Count, e.Evidence.Count)} file";
            row++;
        }
        ledger.Cells.AutoFitColumns();

        var cats = package.Workbook.Worksheets.Add("Hạng mục");
        Brand(cats, 4);
        var h = new[] { "Hạng mục", "Ngân sách", "Đã chi", "%" };
        for (var i = 0; i < h.Length; i++) { cats.Cells[top, i + 1].Value = h[i]; cats.Cells[top, i + 1].Style.Font.Bold = true; }
        row = top + 1;
        foreach (var c in p.Categories)
        {
            cats.Cells[row, 1].Value = c.Name;
            cats.Cells[row, 2].Value = c.Total;
            cats.Cells[row, 3].Value = c.Spent;
            cats.Cells[row, 4].Value = c.Percent / 100.0;
            cats.Cells[row, 2, row, 3].Style.Numberformat.Format = "#,##0";
            cats.Cells[row, 4].Style.Numberformat.Format = "0%";
            row++;
        }
        cats.Cells.AutoFitColumns();

        WriteInvoiceSheet(package, vm.Expenses.Where(e => e.Status == ExpenseStatus.Recorded), top, ws => Brand(ws, 12));
        return package.GetAsByteArray();
    }

    /// <summary>
    /// Sheet "Hóa đơn" (1w23 đợt 3): mỗi hóa đơn một dòng, sắp theo ngày hóa đơn; hạng mục và trạng thái lấy từ giao dịch.
    /// Giao dịch chưa có hàng hóa đơn nhưng có nơi mua / số HĐ ở cột cũ hiện một dòng (xem <see cref="WigoExpense.EffectiveInvoices"/>).
    /// </summary>
    private static void WriteInvoiceSheet(ExcelPackage package, IEnumerable<WigoExpense> expenses, int top, Action<ExcelWorksheet>? brand)
    {
        var ws = package.Workbook.Worksheets.Add("Hóa đơn");
        brand?.Invoke(ws);
        var heads = new[] { "Mã giao dịch", "Ngày hóa đơn", "Người bán", "Mã số thuế", "Ký hiệu", "Số hóa đơn", "Tạm tính in trên HĐ", "Σ điều chỉnh", "Tổng", "Hạng mục", "Trạng thái", "Lý do sửa số tiền" };
        for (var i = 0; i < heads.Length; i++) { ws.Cells[top, i + 1].Value = heads[i]; ws.Cells[top, i + 1].Style.Font.Bold = true; }
        var row = top + 1;
        var rows = expenses.SelectMany(e => e.EffectiveInvoices.Select((i, idx) => (E: e, I: i, Idx: idx + 1, Date: e.InvoiceDateOf(i))))
            .OrderBy(x => x.Date).ThenBy(x => x.E.Id).ThenBy(x => x.Idx).ToList();
        foreach (var (e, i, _, date) in rows)
        {
            ws.Cells[row, 1].Value = e.Code;
            ws.Cells[row, 2].Value = date;
            ws.Cells[row, 2].Style.Numberformat.Format = "dd/MM/yyyy";
            ws.Cells[row, 3].Value = i.Vendor;
            ws.Cells[row, 4].Value = i.TaxCode;
            ws.Cells[row, 5].Value = i.InvoiceSymbol;
            ws.Cells[row, 6].Value = i.InvoiceNumber;
            ws.Cells[row, 7].Value = i.Subtotal is > 0 ? i.Subtotal : null;
            ws.Cells[row, 8].Value = i.Adjustments.Count > 0 ? InvoiceMath.AdjustmentsTotal(i.Adjustments) : null;
            ws.Cells[row, 9].Value = i.Amount;
            ws.Cells[row, 7, row, 9].Style.Numberformat.Format = "#,##0";
            ws.Cells[row, 10].Value = e.Category;
            ws.Cells[row, 11].Value = WigoUi.StatusLabel(e.Status);
            ws.Cells[row, 12].Value = i.AmountEditReason;
            row++;
        }
        ws.Cells.AutoFitColumns();

        // Sheet "Điều chỉnh": mỗi dòng điều chỉnh của mỗi hóa đơn một dòng (số tiền có dấu).
        var adj = package.Workbook.Worksheets.Add("Điều chỉnh");
        var adjHeads = new[] { "Mã giao dịch", "Hóa đơn số", "Người bán", "Loại", "Nhãn", "Tỉ lệ %", "Đã gồm trong giá", "Số tiền (có dấu)" };
        for (var c = 0; c < adjHeads.Length; c++) { adj.Cells[1, c + 1].Value = adjHeads[c]; adj.Cells[1, c + 1].Style.Font.Bold = true; }
        var ar = 2;
        foreach (var (e, i, idx, _) in rows)
            foreach (var a in i.Adjustments)
            {
                adj.Cells[ar, 1].Value = e.Code;
                adj.Cells[ar, 2].Value = idx;
                adj.Cells[ar, 3].Value = i.Vendor;
                adj.Cells[ar, 4].Value = a.Kind switch { "discount" => "Giảm giá", "fee" => "Phí", "tax" => "Thuế", _ => "Khác" };
                adj.Cells[ar, 5].Value = a.Label;
                adj.Cells[ar, 6].Value = a.Rate;
                adj.Cells[ar, 7].Value = a.Kind == "tax" ? (a.Included != false ? "Có" : "Không") : null;
                adj.Cells[ar, 8].Value = a.Amount;
                adj.Cells[ar, 8].Style.Numberformat.Format = "#,##0";
                ar++;
            }
        adj.Cells.AutoFitColumns();

        // Sheet "Món": mỗi món của mỗi hóa đơn một dòng.
        var itemSheet = package.Workbook.Worksheets.Add("Món");
        var itemHeads = new[] { "Mã giao dịch", "Hóa đơn số", "Tên món", "SL", "Đơn giá", "Giảm giá món (tổng)", "VAT %", "Thành tiền" };
        for (var c = 0; c < itemHeads.Length; c++) { itemSheet.Cells[1, c + 1].Value = itemHeads[c]; itemSheet.Cells[1, c + 1].Style.Font.Bold = true; }
        var ir = 2;
        foreach (var (e, i, idx, _) in rows)
            foreach (var it in i.Items)
            {
                itemSheet.Cells[ir, 1].Value = e.Code;
                itemSheet.Cells[ir, 2].Value = idx;
                itemSheet.Cells[ir, 3].Value = it.Name;
                itemSheet.Cells[ir, 4].Value = it.Quantity;
                itemSheet.Cells[ir, 5].Value = it.UnitPrice;
                itemSheet.Cells[ir, 6].Value = InvoiceMath.ItemDiscounts(it) > 0 ? InvoiceMath.ItemDiscounts(it) : null;
                itemSheet.Cells[ir, 7].Value = it.VatRate;
                itemSheet.Cells[ir, 8].Value = InvoiceMath.LineTotal(it);
                itemSheet.Cells[ir, 5, ir, 6].Style.Numberformat.Format = "#,##0";
                itemSheet.Cells[ir, 8].Style.Numberformat.Format = "#,##0";
                ir++;
            }
        itemSheet.Cells.AutoFitColumns();
    }
}

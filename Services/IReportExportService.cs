using Wigo.Models.Enums;

namespace Wigo.Services;

public interface IReportExportService
{
    Task<byte[]> GenerateExcelReportAsync(int? projectId, ExpenseStatus? status, string? type);
    Task<byte[]> GeneratePdfReportAsync(int? projectId, bool onlyRecorded = false, bool onlyPublic = false);

    /// <summary>"Báo cáo tài chính & tác động" of one project (recorded data only). Free plan: watermark is forced by the caller.</summary>
    byte[] GenerateProjectReportPdf(Wigo.ViewModels.WigoProjectPageVm vm, bool watermark);

    /// <summary>Sổ Thu · Chi đã ghi nhận + tổng hợp hạng mục. Watermark = banner row + header/footer text.</summary>
    byte[] GenerateProjectReportExcel(Wigo.ViewModels.WigoProjectPageVm vm, bool watermark);
}
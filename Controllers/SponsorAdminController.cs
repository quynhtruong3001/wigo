using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>
/// 1w32: tab "Nhà tài trợ" của dự án cho Trưởng dự án / Người duyệt: gắn nhà tài trợ với nguồn, quyền lợi + minh chứng,
/// xác nhận khoản góp, trả lời câu hỏi. Quyền gắn nguồn là của Trưởng dự án; còn lại Người duyệt cũng làm được.
/// </summary>
[Authorize(Roles = "FinanceLead,Admin")]
public class SponsorAdminController : Controller
{
    private readonly ISponsorService _sponsors;
    private readonly IWigoUiService _ui;
    private readonly IProjectAccessService _access;

    public SponsorAdminController(ISponsorService sponsors, IWigoUiService ui, IProjectAccessService access)
    {
        _sponsors = sponsors;
        _ui = ui;
        _access = access;
    }

    private async Task<bool> CanApproveAsync(int id) => WigoRoles.CanApprove(await _access.RoleAsync(User, id));
    private async Task<bool> CanManageAsync(int id) => WigoRoles.CanManage(await _access.RoleAsync(User, id));

    private IActionResult NoAccess(int id)
    {
        this.Toast("Bạn không có quyền thực hiện thao tác này", "Liên hệ Trưởng dự án để được cấp quyền.", "warning");
        return RedirectToAction("Details", "Projects", new { id });
    }

    private IActionResult Back(int id, string? anchor = null) => Redirect(Url.Action(nameof(Index), new { id }) + (anchor == null ? "" : "#" + anchor));

    [HttpGet("Projects/{id:int}/Sponsors")]
    public async Task<IActionResult> Index(int id)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var page = await _ui.GetProjectPageAsync(id);
        if (page == null) return NotFound();
        var vm = await _sponsors.ManageAsync(id);
        vm.Project = page.Project;
        vm.Role = await _access.RoleAsync(User, id) ?? "";
        vm.PortalBenefitsOn = page.Project.IsSectionShown(PortalSections.Benefits);
        this.RememberProject(id);
        return View("Index", vm);
    }

    /// <summary>Đặt các nguồn tài trợ mà một thành viên nhà tài trợ đại diện (trang Chia sẻ hoặc tab Nhà tài trợ).</summary>
    [HttpPost("Projects/{id:int}/Sponsors/Sources")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetSources(int id, int memberId, List<int>? sourceIds, string? returnTo)
    {
        if (!await CanManageAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.SetMemberSourcesAsync(id, memberId, sourceIds, User);
        this.Toast(ok ? "Đã lưu nguồn tài trợ" : "Chưa lưu được", message, ok ? "success" : "warning");
        return returnTo == "share" ? Redirect(Url.Action("Share", "Projects", new { id }) + "#access") : Back(id, "members");
    }

    [HttpPost("Projects/{id:int}/Sponsors/Benefits")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    public async Task<IActionResult> SaveBenefit(int id, int? benefitId, int sourceId, string? title, string? description, string? dueDate, string? status, string? proofLink, bool isPublic, List<IFormFile>? proofs)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.SaveBenefitAsync(id, benefitId, sourceId, title, description, dueDate, status, proofLink, isPublic, SponsorFiles.NonEmpty(proofs), User);
        this.Toast(ok ? "Đã lưu quyền lợi" : "Chưa lưu được quyền lợi", message, ok ? "success" : "warning");
        return Back(id, "benefits");
    }

    [HttpPost("Projects/{id:int}/Sponsors/Benefits/{benefitId:int}/Proofs/{index:int}/Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveBenefitProof(int id, int benefitId, int index)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.RemoveBenefitProofAsync(id, benefitId, index, User);
        this.Toast(ok ? "Đã xóa minh chứng" : "Chưa xóa được", message, ok ? "neutral" : "warning");
        return Back(id, "benefits");
    }

    [HttpPost("Projects/{id:int}/Sponsors/Benefits/{benefitId:int}/Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBenefit(int id, int benefitId)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.DeleteBenefitAsync(id, benefitId, User);
        this.Toast(ok ? "Đã xóa quyền lợi" : "Chưa xóa được", message, ok ? "neutral" : "warning");
        return Back(id, "benefits");
    }

    [HttpGet("Projects/{id:int}/Sponsors/Benefits/{benefitId:int}/File/{index:int}")]
    public async Task<IActionResult> BenefitFile(int id, int benefitId, int index, [FromServices] IWebHostEnvironment env)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, await _sponsors.ManagerBenefitFileAsync(id, benefitId, index)));
    }

    [HttpGet("Projects/{id:int}/Sponsors/Contributions/{contributionId:int}/File/{index:int}")]
    public async Task<IActionResult> ContributionFile(int id, int contributionId, int index, [FromServices] IWebHostEnvironment env)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, await _sponsors.ManagerContributionFileAsync(id, contributionId, index)));
    }

    [HttpPost("Projects/{id:int}/Sponsors/Contributions/{contributionId:int}/Confirm")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmContribution(int id, int contributionId)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.ConfirmContributionAsync(id, contributionId, User);
        this.Toast(ok ? "Đã xác nhận khoản góp" : "Chưa xác nhận được", message, ok ? "success" : "warning");
        return Back(id, "contributions");
    }

    [HttpPost("Projects/{id:int}/Sponsors/Contributions/{contributionId:int}/Reject")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectContribution(int id, int contributionId, string? reason)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.RejectContributionAsync(id, contributionId, reason, User);
        this.Toast(ok ? "Đã từ chối khoản góp" : "Chưa từ chối được", message, ok ? "neutral" : "warning");
        return Back(id, "contributions");
    }

    [HttpPost("Projects/{id:int}/Sponsors/Questions/{questionId:int}/Answer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnswerQuestion(int id, int questionId, string? answer)
    {
        if (!await CanApproveAsync(id)) return NoAccess(id);
        var (ok, message) = await _sponsors.AnswerQuestionAsync(id, questionId, answer, User);
        this.Toast(ok ? "Đã trả lời" : "Chưa trả lời được", message, ok ? "success" : "warning");
        return Back(id, "questions");
    }
}

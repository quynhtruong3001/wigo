using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>
/// 1w32: khu vực CHỈ ĐỌC (trừ báo góp tiền và đặt câu hỏi) cho nhà tài trợ. Mỗi action kiểm vai trò dự án = sponsor (thành viên đang hoạt động);
/// chứng từ chỉ phục vụ bản đã che, không bao giờ file gốc.
/// </summary>
[Authorize]
public class SponsorController : Controller
{
    private readonly ISponsorService _sponsors;
    private readonly IProjectAccessService _access;

    public SponsorController(ISponsorService sponsors, IProjectAccessService access)
    {
        _sponsors = sponsors;
        _access = access;
    }

    private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>Người dùng là nhà tài trợ (đang hoạt động) của dự án này.</summary>
    private async Task<bool> IsSponsorAsync(int projectId) =>
        CurrentUserId != null && await _access.RoleAsync(User, projectId) == WigoRoles.Sponsor;

    private IActionResult Denied() => StatusCode(StatusCodes.Status403Forbidden);

    [HttpGet("Sponsor")]
    public async Task<IActionResult> Index()
    {
        var uid = CurrentUserId;
        if (uid == null) return Denied();
        var ids = await _access.SponsorProjectIdsAsync(User);
        var cards = await _sponsors.ProjectsAsync(ids, uid);
        if (cards.Count == 1) return RedirectToAction(nameof(Dashboard), new { projectId = cards[0].Id });
        return View(cards);
    }

    [HttpGet("Sponsor/{projectId:int}")]
    public async Task<IActionResult> Dashboard(int projectId, bool mine = false)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var vm = await _sponsors.DashboardAsync(projectId, CurrentUserId!, mine);
        if (vm == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return View(vm);
    }

    [HttpPost("Sponsor/{projectId:int}/Contributions")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(60_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    public async Task<IActionResult> Contribute(int projectId, int sourceId, string? amount, string? transferDate, string? note, List<IFormFile>? proofs)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var (ok, message) = await _sponsors.SubmitContributionAsync(projectId, User, sourceId, amount, transferDate, note, SponsorFiles.NonEmpty(proofs));
        this.Toast(ok ? "Đã gửi khoản góp" : "Chưa gửi được khoản góp", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Dashboard), new { projectId }) + "#contributions");
    }

    [HttpPost("Sponsor/{projectId:int}/Questions")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(int projectId, int expenseId, string? question)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var (ok, message) = await _sponsors.AskQuestionAsync(projectId, User, expenseId, question);
        this.Toast(ok ? "Đã gửi câu hỏi" : "Chưa gửi được câu hỏi", message, ok ? "success" : "warning");
        return Redirect(Url.Action(nameof(Dashboard), new { projectId }) + "#questions");
    }

    /// <summary>Ảnh chứng từ ĐÃ CHE (Redacted / NotNeeded) của một khoản trong dự án.</summary>
    [HttpGet("Sponsor/{projectId:int}/Evidence/{redactionId:int}/{page:int}")]
    public async Task<IActionResult> Evidence(int projectId, int redactionId, int page, [FromServices] IWebHostEnvironment env)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var url = await _sponsors.EvidenceUrlAsync(projectId, redactionId, page);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, url));
    }

    [HttpGet("Sponsor/{projectId:int}/BenefitFile/{benefitId:int}/{index:int}")]
    public async Task<IActionResult> BenefitFile(int projectId, int benefitId, int index, [FromServices] IWebHostEnvironment env)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var url = await _sponsors.SponsorBenefitFileAsync(projectId, benefitId, index, CurrentUserId!);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, url));
    }

    [HttpGet("Sponsor/{projectId:int}/ContributionFile/{contributionId:int}/{index:int}")]
    public async Task<IActionResult> ContributionFile(int projectId, int contributionId, int index, [FromServices] IWebHostEnvironment env)
    {
        if (!await IsSponsorAsync(projectId)) return Denied();
        var url = await _sponsors.SponsorContributionFileAsync(projectId, contributionId, index, CurrentUserId!);
        return this.PrivateFile(UploadedFiles.Resolve(env.WebRootPath, url));
    }
}

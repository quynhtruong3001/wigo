using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wigo.Helpers;
using Wigo.Services;
using Wigo.Services.Rules;
using Wigo.ViewModels;

namespace Wigo.Controllers;

/// <summary>
/// "Hỏi WIGO" in the admin shell. Text questions are answered from the ledger by <see cref="LedgerQuery"/>
/// (deterministic, every answer lists its transactions with links to the review page and the evidence).
/// An attached receipt image is still analysed by the AI service.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = "FinanceLead,Admin")]
public class ChatController : ControllerBase
{
    private readonly IRouterAiService _aiService;
    private readonly IWigoUiService _ui;
    private readonly IProjectAccessService _access;
    private readonly ILogger<ChatController> _logger;

    public ChatController(IRouterAiService aiService, IWigoUiService ui, IProjectAccessService access, ILogger<ChatController> logger)
    {
        _logger = logger;
        _aiService = aiService;
        _ui = ui;
        _access = access;
    }

    [HttpPost]
    public async Task<IActionResult> Ask([FromBody] ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Message) && string.IsNullOrWhiteSpace(request.ImageBase64))
            return BadRequest(new { error = "Yêu cầu không được để trống." });

        var projectId = request.ProjectId ?? Request.ActiveProjectId() ?? await _ui.DefaultProjectIdAsync();
        if (projectId == null) return Ok(new { reply = "Chưa có dự án nào để tra cứu.", groups = Array.Empty<object>() });
        if (!WigoRoles.CanView(await _access.RoleAsync(User, projectId.Value))) return StatusCode(403, new { reply = "Bạn không có quyền xem dự án này." });

        if (!string.IsNullOrWhiteSpace(request.ImageBase64))
        {
            try
            {
                var reply = await _aiService.AskWigoAsync(request.Message, request.ImageBase64, projectId, HttpContext.RequestAborted);
                return Ok(new { reply, groups = Array.Empty<object>() });
            }
            catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI chat request failed for project {ProjectId}", projectId);
                return StatusCode(500, new { reply = "Không kết nối được dịch vụ AI, vui lòng thử lại sau." });
            }
        }

        var page = await _ui.GetProjectPageAsync(projectId.Value);
        if (page == null) return NotFound(new { reply = "Không tìm thấy dự án." });
        var links = new LedgerLinks(
            e => Url.Action("Details", "Expenses", new { id = e.Id }) ?? $"/Expenses/Details/{e.Id}",
            (e, i) => Url.Action("Evidence", "Expenses", new { id = e.Id, index = i }) ?? $"/Expenses/Evidence/{e.Id}/{i}");
        var answer = LedgerQuery.Ask(request.Message, page.Project, page.Expenses, links, admin: true,
            page.Expenses.ToDictionary(e => e.Id, e => e.Flags));
        return Ok(new { reply = answer.Text, groups = answer.Groups, suggestions = answer.Suggestions, project = page.Project.Name });
    }
}

public class ChatRequest
{
    public string Message { get; set; } = string.Empty;
    public string? ImageBase64 { get; set; }
    public int? ProjectId { get; set; }
}

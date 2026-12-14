using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wigo.Data;
using Wigo.Helpers;
using Wigo.Models.Enums;

namespace Wigo.ViewComponents
{
    /// <summary>
    /// Admin sidebar — port of SidebarContent in components/product/admin-shell.tsx
    /// (organisation card, main navigation, recent projects, footer links).
    /// </summary>
    public class SidebarViewComponent : ViewComponent
    {
        private readonly WigoDbContext _context;
        private readonly Wigo.Services.IProjectAccessService _access;

        public SidebarViewComponent(WigoDbContext context, Wigo.Services.IProjectAccessService access)
        {
            _context = context;
            _access = access;
        }

        public async Task<IViewComponentResult> InvokeAsync(string? activeProjectId = null)
        {
            var visible = await _access.VisibleProjectIdsAsync(HttpContext.User);
            var recentProjects = await _context.Projects
                .Where(p => p.Status != ProjectStatus.Closed && !p.IsArchived)
                .Where(p => visible == null || visible.Contains(p.Id))
                .OrderBy(p => p.Id)
                .Take(3)
                .Select(p => new SidebarProjectItem
                {
                    Id = p.Id,
                    Name = p.Name,
                    Status = p.Status,
                    PendingCount = p.Expenses.Count(e => e.Status == ExpenseStatus.Pending || e.Status == ExpenseStatus.NeedsMore)
                })
                .ToListAsync();

            int? workingProjectId = int.TryParse(activeProjectId, out var ap) ? ap : HttpContext.Request.ActiveProjectId();
            if (workingProjectId.HasValue && visible != null && !visible.Contains(workingProjectId.Value)) workingProjectId = null;
            workingProjectId ??= await _context.Projects.Where(p => !p.IsArchived && p.Status == ProjectStatus.Active).Where(p => visible == null || visible.Contains(p.Id)).OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefaultAsync();

            var model = new SidebarViewModel
            {
                ActiveProjectId = activeProjectId,
                WorkingProjectId = workingProjectId,
                RecentProjects = recentProjects,
                ProjectCount = await _context.Projects.CountAsync(p => visible == null || visible.Contains(p.Id)),
                PendingTotal = await _context.Expenses.CountAsync(e => (e.Status == ExpenseStatus.Pending || e.Status == ExpenseStatus.NeedsMore) && (visible == null || visible.Contains(e.ProjectId))),
                Plan = Wigo.Helpers.WigoPlan.Label,
                Controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? string.Empty,
                Action = ViewContext.RouteData.Values["action"]?.ToString() ?? string.Empty
            };

            return View(model);
        }
    }

    public class SidebarViewModel
    {
        public string? ActiveProjectId { get; set; }
        /// <summary>Project used by "Hàng chờ Thu · Chi" and "Báo cáo" (the React app's activeProject).</summary>
        public int? WorkingProjectId { get; set; }
        public List<SidebarProjectItem> RecentProjects { get; set; } = new();
        public int ProjectCount { get; set; }
        public int PendingTotal { get; set; }
        /// <summary>"Gói Free" | "Gói Pro" | "Gói Business"</summary>
        public string Plan { get; set; } = "Gói Free";
        public string Controller { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
    }

    public class SidebarProjectItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public ProjectStatus Status { get; set; }
        public int PendingCount { get; set; }
    }
}

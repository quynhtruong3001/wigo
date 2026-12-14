using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Wigo.Models;

namespace Wigo.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;

    public HomeController(ILogger<HomeController> logger)
    {
        _logger = logger;
    }

    /// <summary>DemoLauncher — always shown, like the React app ("Trang chủ" in the sidebar returns here).</summary>
    public IActionResult Index() => View();

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

using Microsoft.AspNetCore.Mvc;

namespace BaraaNootsWeb.Controllers
{
    public class AnomalyController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Smart");
        }
    }

    public class DashboardController : Controller
    {
        [HttpGet]
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Portal");
        }
    }
}

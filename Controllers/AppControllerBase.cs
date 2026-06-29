using Microsoft.AspNetCore.Mvc;

namespace BaraaNootsWeb.Controllers
{
    public abstract class AppControllerBase : Controller
    {
        protected string CurrentUsername =>
            HttpContext.Session.GetString("Username") ?? "";

        protected string CurrentFullName =>
            HttpContext.Session.GetString("FullName") ?? "";

        protected string CurrentRole =>
            HttpContext.Session.GetString("RoleName") ?? "Viewer";

        protected bool IsAdmin =>
            CurrentRole.Equals("Admin", StringComparison.OrdinalIgnoreCase);

        protected IActionResult AdminOnlyJson()
        {
            return StatusCode(403, new
            {
                success = false,
                message = "Энэ үйлдлийг хийх эрх зөвхөн Admin хэрэглэгчид байна."
            });
        }

        protected IActionResult SafeJsonError(Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Сервер дээр алдаа гарлаа.",
                detail = ex.Message
            });
        }
    }
}

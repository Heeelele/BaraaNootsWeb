using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace BaraaNootsWeb.Controllers;

public class LoginController : Controller
{
    private readonly string _connectionString;

    public LoginController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    [HttpGet]
    public IActionResult Index()
    {
        if (!string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
        {
            return RedirectToAction("Index", "Products");
        }

        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Index(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ViewBag.Error = "Нэвтрэх нэр болон нууц үгээ оруулна уу.";
            return View();
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT TOP 1
                UserID,
                Username,
                FullName,
                RoleName
            FROM dbo.SystemUsers
            WHERE Username = @Username
            AND PasswordText = @PasswordText
            AND Status = N'Active'
            """, connection);

        command.Parameters.AddWithValue("@Username", username);
        command.Parameters.AddWithValue("@PasswordText", password);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            ViewBag.Error = "Нэвтрэх нэр эсвэл нууц үг буруу байна.";
            return View();
        }

        HttpContext.Session.SetString("UserID", Convert.ToString(reader["UserID"]) ?? "");
        HttpContext.Session.SetString("Username", Convert.ToString(reader["Username"]) ?? "");
        HttpContext.Session.SetString("FullName", Convert.ToString(reader["FullName"]) ?? "");
        HttpContext.Session.SetString("RoleName", Convert.ToString(reader["RoleName"]) ?? "");

        return RedirectToAction("Index", "Products");
    }

    [HttpGet]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Index", "Login");
    }
}

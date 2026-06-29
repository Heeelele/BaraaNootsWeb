using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;

namespace BaraaNootsWeb.Controllers
{
    public class LoginController : Controller
    {
        private readonly IConfiguration _configuration;

        public LoginController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        [HttpGet]
        public IActionResult Index()
        {
            if (!string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
                return RedirectToAction("Index", "Portal");

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Index(string username, string password)
        {
            username = (username ?? "").Trim();
            password = password ?? "";

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Нэвтрэх нэр болон нууц үгээ оруулна уу.";
                return View();
            }

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var sql = @"
SELECT TOP 1 
    UserID, Username, FullName, RoleName, Status,
    PasswordText, PasswordHash, PasswordSalt
FROM dbo.SystemUsers
WHERE Username = @Username;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@Username", username);

            await using var reader = await cmd.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                ViewBag.Error = "Нэвтрэх нэр эсвэл нууц үг буруу байна.";
                return View();
            }

            var status = reader["Status"]?.ToString() ?? "";
            if (!status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                ViewBag.Error = "Энэ хэрэглэгч идэвхгүй байна.";
                return View();
            }

            var passwordText = reader["PasswordText"]?.ToString() ?? "";
            var passwordHash = reader["PasswordHash"]?.ToString() ?? "";
            var passwordSalt = reader["PasswordSalt"]?.ToString() ?? "";

            bool passwordOk;

            if (!string.IsNullOrWhiteSpace(passwordHash) && !string.IsNullOrWhiteSpace(passwordSalt))
                passwordOk = VerifyPassword(password, passwordSalt, passwordHash);
            else
                passwordOk = passwordText == password;

            if (!passwordOk)
            {
                ViewBag.Error = "Нэвтрэх нэр эсвэл нууц үг буруу байна.";
                return View();
            }

            HttpContext.Session.SetInt32("UserID", Convert.ToInt32(reader["UserID"]));
            HttpContext.Session.SetString("Username", reader["Username"]?.ToString() ?? "");
            HttpContext.Session.SetString("FullName", reader["FullName"]?.ToString() ?? "");
            HttpContext.Session.SetString("RoleName", reader["RoleName"]?.ToString() ?? "Viewer");

            return RedirectToAction("Index", "Portal");
        }

        [HttpGet]
        public IActionResult Register()
        {
            if (!string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
                return RedirectToAction("Index", "Portal");

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(
            string fullName,
            string username,
            string email,
            string password,
            string confirmPassword)
        {
            fullName = (fullName ?? "").Trim();
            username = (username ?? "").Trim();
            email = (email ?? "").Trim();
            password = password ?? "";
            confirmPassword = confirmPassword ?? "";

            if (string.IsNullOrWhiteSpace(fullName) ||
                string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Нэр, нэвтрэх нэр, нууц үгээ бүрэн оруулна уу.";
                return View();
            }

            if (username.Length < 3)
            {
                ViewBag.Error = "Нэвтрэх нэр хамгийн багадаа 3 тэмдэгт байх ёстой.";
                return View();
            }

            if (password.Length < 6)
            {
                ViewBag.Error = "Нууц үг хамгийн багадаа 6 тэмдэгт байх ёстой.";
                return View();
            }

            if (password != confirmPassword)
            {
                ViewBag.Error = "Нууц үг давталт таарахгүй байна.";
                return View();
            }

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var checkSql = "SELECT COUNT(*) FROM dbo.SystemUsers WHERE Username = @Username;";
            await using (var checkCmd = new SqlCommand(checkSql, con))
            {
                checkCmd.CommandTimeout = 180;
                checkCmd.Parameters.AddWithValue("@Username", username);
                var exists = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());

                if (exists > 0)
                {
                    ViewBag.Error = "Энэ нэвтрэх нэр аль хэдийн бүртгэлтэй байна.";
                    return View();
                }
            }

            var salt = CreateSalt();
            var hash = HashPassword(password, salt);
            var emailValue = string.IsNullOrWhiteSpace(email) ? (object)DBNull.Value : email;

            var insertSql = @"
INSERT INTO dbo.SystemUsers
    (Username, PasswordText, FullName, RoleName, Status, Email, PasswordHash, PasswordSalt)
VALUES
    (@Username, N'', @FullName, N'Viewer', N'Active', @Email, @PasswordHash, @PasswordSalt);
";

            await using var cmd = new SqlCommand(insertSql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@Username", username);
            cmd.Parameters.AddWithValue("@FullName", fullName);
            cmd.Parameters.AddWithValue("@Email", emailValue);
            cmd.Parameters.AddWithValue("@PasswordHash", hash);
            cmd.Parameters.AddWithValue("@PasswordSalt", salt);

            await cmd.ExecuteNonQueryAsync();

            TempData["Success"] = "Бүртгэл амжилттай. Одоо нэвтэрнэ үү.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Index");
        }

        private static string CreateSalt()
        {
            var saltBytes = RandomNumberGenerator.GetBytes(16);
            return Convert.ToBase64String(saltBytes);
        }

        private static string HashPassword(string password, string salt)
        {
            var saltBytes = Convert.FromBase64String(salt);

            using var pbkdf2 = new Rfc2898DeriveBytes(
                password,
                saltBytes,
                100000,
                HashAlgorithmName.SHA256);

            return Convert.ToBase64String(pbkdf2.GetBytes(32));
        }

        private static bool VerifyPassword(string password, string salt, string expectedHash)
        {
            var actualHash = HashPassword(password, salt);

            return CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(actualHash),
                Convert.FromBase64String(expectedHash));
        }
    }
}


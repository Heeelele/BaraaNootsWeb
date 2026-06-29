using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace BaraaNootsWeb.Controllers
{
    public class ChatbotController : Controller
    {
        private readonly IConfiguration _configuration;

        public ChatbotController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        [HttpPost]
        public async Task<IActionResult> Ask([FromBody] JsonElement request)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Эхлээд системд нэвтэрнэ үү."
                });
            }

            var message = ReadString(request, "message").Trim();

            if (string.IsNullOrWhiteSpace(message))
            {
                return Json(new
                {
                    success = true,
                    reply = "Асуух зүйлээ бичээрэй. Жишээ нь: нийт бараа хэд вэ, бага нөөцтэй бараа харуул, barcode 890000000009 хай."
                });
            }

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var lower = message.ToLowerInvariant();

            if (ContainsAny(lower, "нийт", "total", "хэдэн бараа", "тоо"))
            {
                var reply = await GetSummaryReply(con);
                return Json(new { success = true, reply });
            }

            if (ContainsAny(lower, "бага нөөц", "low stock", "дуусах", "дуусах гэж"))
            {
                var reply = await GetLowStockReply(con);
                return Json(new { success = true, reply });
            }

            if (ContainsAny(lower, "critical", "дууссан", "үлдэгдэл 0", "0 үлдэгдэл"))
            {
                var reply = await GetCriticalReply(con);
                return Json(new { success = true, reply });
            }

            if (ContainsAny(lower, "Үнийн алдаа", "алдагдал", "price risk", "үнэ буруу", "ашиггүй"))
            {
                var reply = await GetPriceIssueReply(con);
                return Json(new { success = true, reply });
            }

            if (ContainsAny(lower, "smart", "ухаалаг"))
            {
                return Json(new
                {
                    success = true,
                    reply = "Smart Dashboard нь бага нөөц, critical үлдэгдэл, алдагдалтай үнэ зэргийг илрүүлж admin-д засах боломж өгдөг хэсэг."
                });
            }

            if (ContainsAny(lower, "grid", "gridcontrol", "бараа засах", "бараа нэмэх"))
            {
                return Json(new
                {
                    success = true,
                    reply = "GridControl хэсэгт барааны жагсаалт харагдана. Admin эрхтэй хэрэглэгч бараа нэмэх, засах, устгах боломжтой. Viewer эрхтэй хэрэглэгч зөвхөн харна."
                });
            }

            if (ContainsAny(lower, "admin", "viewer", "эрх"))
            {
                return Json(new
                {
                    success = true,
                    reply = "Admin хэрэглэгч бараа нэмэх, засах, устгах эрхтэй. Viewer хэрэглэгч системд нэвтэрч мэдээлэл харах эрхтэй."
                });
            }

            var searchReply = await SearchProductReply(con, message);
            return Json(new { success = true, reply = searchReply });
        }

        private static bool ContainsAny(string text, params string[] words)
        {
            return words.Any(word => text.Contains(word.ToLowerInvariant()));
        }

        private static string ReadString(JsonElement element, string propertyName)
        {
            if (element.ValueKind != JsonValueKind.Object)
                return "";

            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                    return property.Value.ToString() ?? "";
            }

            return "";
        }

        private static async Task<string> GetSummaryReply(SqlConnection con)
        {
            var sql = @"
SELECT
    COUNT(*) AS TotalProducts,
    ISNULL(SUM(CAST(StockQty AS BIGINT)), 0) AS TotalStockQty,
    ISNULL(SUM(CAST(StockQty AS DECIMAL(18,2)) * SalePrice), 0) AS TotalStockValue,
    SUM(CASE WHEN StockQty > 0 AND StockQty <= MinStockQty THEN 1 ELSE 0 END) AS LowStockCount,
    SUM(CASE WHEN StockQty <= 0 THEN 1 ELSE 0 END) AS CriticalCount,
    SUM(CASE WHEN CostPrice > 0 AND SalePrice < CostPrice THEN 1 ELSE 0 END) AS PriceIssueCount
FROM dbo.Products;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return "Одоогоор dashboard мэдээлэл уншиж чадсангүй.";

            var totalProducts = Convert.ToInt32(reader["TotalProducts"]);
            var totalStockQty = Convert.ToInt64(reader["TotalStockQty"]);
            var totalStockValue = Convert.ToDecimal(reader["TotalStockValue"]);
            var lowStock = Convert.ToInt32(reader["LowStockCount"]);
            var critical = Convert.ToInt32(reader["CriticalCount"]);
            var priceIssue = Convert.ToInt32(reader["PriceIssueCount"]);

            return
                $"Одоогийн байдлаар {totalProducts:N0} төрлийн бараа бүртгэлтэй байна. " +
                $"Нийт үлдэгдэл {totalStockQty:N0} ширхэг, нийт нөөцийн үнэ {totalStockValue:N0}₮ байна. " +
                $"Бага нөөцтэй {lowStock:N0}, critical {critical:N0}, Үнийн алдаатай {priceIssue:N0} бараа байна.";
        }

        private static async Task<string> GetLowStockReply(SqlConnection con)
        {
            var sql = @"
SELECT TOP 5 ProductName, StockQty, MinStockQty
FROM dbo.Products
WHERE StockQty > 0 AND StockQty <= MinStockQty
ORDER BY StockQty ASC, ProductID DESC;
";

            return await BuildProductListReply(
                con,
                sql,
                "Бага нөөцтэй top бараанууд:",
                "Бага нөөцтэй бараа одоогоор олдсонгүй.");
        }

        private static async Task<string> GetCriticalReply(SqlConnection con)
        {
            var sql = @"
SELECT TOP 5 ProductName, StockQty, MinStockQty
FROM dbo.Products
WHERE StockQty <= 0
ORDER BY ProductID DESC;
";

            return await BuildProductListReply(
                con,
                sql,
                "Critical буюу үлдэгдэл 0 болсон top бараанууд:",
                "Critical үлдэгдэлтэй бараа одоогоор олдсонгүй.");
        }

        private static async Task<string> GetPriceIssueReply(SqlConnection con)
        {
            var sql = @"
SELECT TOP 5 ProductName, StockQty, MinStockQty, CostPrice, SalePrice
FROM dbo.Products
WHERE CostPrice > 0 AND SalePrice < CostPrice
ORDER BY CostPrice - SalePrice DESC, ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var lines = new List<string>();

            while (await reader.ReadAsync())
            {
                var name = reader["ProductName"]?.ToString() ?? "";
                var cost = Convert.ToDecimal(reader["CostPrice"]);
                var sale = Convert.ToDecimal(reader["SalePrice"]);
                var loss = cost - sale;

                lines.Add($"• {name}: авах үнэ {cost:N0}₮, зарах үнэ {sale:N0}₮, алдагдал {loss:N0}₮");
            }

            if (lines.Count == 0)
                return "Үнийн алдаатай бараа одоогоор олдсонгүй.";

            return "Үнийн алдаатай top бараанууд:\n" + string.Join("\n", lines);
        }

        private static async Task<string> BuildProductListReply(
            SqlConnection con,
            string sql,
            string title,
            string emptyMessage)
        {
            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var lines = new List<string>();

            while (await reader.ReadAsync())
            {
                var name = reader["ProductName"]?.ToString() ?? "";
                var stock = Convert.ToInt32(reader["StockQty"]);
                var min = Convert.ToInt32(reader["MinStockQty"]);

                lines.Add($"• {name}: үлдэгдэл {stock:N0}, доод нөөц {min:N0}");
            }

            if (lines.Count == 0)
                return emptyMessage;

            return title + "\n" + string.Join("\n", lines);
        }

        private static async Task<string> SearchProductReply(SqlConnection con, string keyword)
        {
            keyword = keyword.Trim();

            var sql = @"
SELECT TOP 5
    p.ProductID,
    ISNULL(p.Barcode, '') AS Barcode,
    p.ProductName,
    ISNULL(c.CategoryName, N'') AS CategoryName,
    ISNULL(s.SupplierName, N'') AS SupplierName,
    p.SalePrice,
    p.StockQty
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
WHERE p.ProductName LIKE @Search
   OR p.Barcode LIKE @Search
   OR c.CategoryName LIKE @Search
   OR s.SupplierName LIKE @Search
ORDER BY p.ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@Search", "%" + keyword + "%");

            await using var reader = await cmd.ExecuteReaderAsync();

            var lines = new List<string>();

            while (await reader.ReadAsync())
            {
                var id = Convert.ToInt32(reader["ProductID"]);
                var barcode = reader["Barcode"]?.ToString() ?? "";
                var name = reader["ProductName"]?.ToString() ?? "";
                var category = reader["CategoryName"]?.ToString() ?? "";
                var supplier = reader["SupplierName"]?.ToString() ?? "";
                var sale = Convert.ToDecimal(reader["SalePrice"]);
                var stock = Convert.ToInt32(reader["StockQty"]);

                lines.Add($"• #{id} {name} | Barcode: {barcode} | {category} | {supplier} | Үнэ: {sale:N0}₮ | Үлдэгдэл: {stock:N0}");
            }

            if (lines.Count == 0)
            {
                return
                    "Тэр асуултад яг тохирох бараа олдсонгүй. Ингэж асууж болно:\n" +
                    "• нийт бараа хэд вэ\n" +
                    "• бага нөөцтэй бараа харуул\n" +
                    "• Үнийн алдаатай бараа харуул\n" +
                    "• barcode эсвэл барааны нэр бичиж хайх";
            }

            return "Хайлтын үр дүн:\n" + string.Join("\n", lines);
        }
    }
}



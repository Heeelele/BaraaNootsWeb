using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace BaraaNootsWeb.Controllers
{
    public class AnomalyFixController : Controller
    {
        private readonly IConfiguration _configuration;

        public AnomalyFixController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        private bool IsAdmin =>
            (HttpContext.Session.GetString("RoleName") ?? "")
                .Equals("Admin", StringComparison.OrdinalIgnoreCase);

        [HttpPost]
        public async Task<IActionResult> SavePrice([FromBody] JsonElement request)
        {
            if (!IsAdmin)
                return StatusCode(403, new { success = false, message = "Зөвхөн Admin засах эрхтэй." });

            var productId = ReadInt(request, "productID");
            var newSalePrice = ReadDecimal(request, "newSalePrice");

            if (productId <= 0)
                return BadRequest(new { success = false, message = "Бараа буруу байна." });

            if (newSalePrice <= 0)
                return BadRequest(new { success = false, message = "Шинэ үнэ зөв оруулна уу." });

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            decimal costPrice;

            await using (var checkCmd = new SqlCommand(
                "SELECT TOP 1 CostPrice FROM dbo.Products WHERE ProductID = @ProductID;",
                con))
            {
                checkCmd.Parameters.AddWithValue("@ProductID", productId);

                var value = await checkCmd.ExecuteScalarAsync();

                if (value == null)
                    return NotFound(new { success = false, message = "Бараа олдсонгүй." });

                costPrice = Convert.ToDecimal(value);
            }

            if (newSalePrice <= costPrice)
            {
                return BadRequest(new
                {
                    success = false,
                    message = $"Зарах үнэ авах үнээс их байх ёстой. Авах үнэ: {costPrice:N0}₮"
                });
            }

            var updateSql = @"
UPDATE dbo.Products
SET SalePrice = @NewSalePrice,
    UpdatedAt = GETDATE()
WHERE ProductID = @ProductID;
";

            await using var updateCmd = new SqlCommand(updateSql, con);
            updateCmd.Parameters.AddWithValue("@ProductID", productId);
            updateCmd.Parameters.AddWithValue("@NewSalePrice", newSalePrice);

            await updateCmd.ExecuteNonQueryAsync();

            return Json(new
            {
                success = true,
                message = "Үнэ амжилттай хадгалагдлаа."
            });
        }

        [HttpPost]
        public async Task<IActionResult> AddStock([FromBody] JsonElement request)
        {
            if (!IsAdmin)
                return StatusCode(403, new { success = false, message = "Зөвхөн Admin үлдэгдэл нэмэх эрхтэй." });

            var productId = ReadInt(request, "productID");
            var addQty = ReadInt(request, "addStockQty");

            if (productId <= 0)
                return BadRequest(new { success = false, message = "Бараа буруу байна." });

            if (addQty <= 0)
                return BadRequest(new { success = false, message = "Нэмэх ширхэгээ зөв оруулна уу." });

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var sql = @"
UPDATE dbo.Products
SET StockQty = StockQty + @AddStockQty,
    UpdatedAt = GETDATE()
WHERE ProductID = @ProductID;

SELECT StockQty
FROM dbo.Products
WHERE ProductID = @ProductID;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@ProductID", productId);
            cmd.Parameters.AddWithValue("@AddStockQty", addQty);

            var newStockValue = await cmd.ExecuteScalarAsync();

            if (newStockValue == null)
                return NotFound(new { success = false, message = "Бараа олдсонгүй." });

            var newStock = Convert.ToInt32(newStockValue);

            return Json(new
            {
                success = true,
                message = $"{addQty:N0} ширхэг нэмэгдлээ. Шинэ үлдэгдэл: {newStock:N0}"
            });
        }

        private static int ReadInt(JsonElement element, string propertyName)
        {
            if (element.ValueKind != JsonValueKind.Object)
                return 0;

            foreach (var property in element.EnumerateObject())
            {
                if (!property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (property.Value.ValueKind == JsonValueKind.Number &&
                    property.Value.TryGetInt32(out var number))
                    return number;

                if (int.TryParse(property.Value.ToString(), out var parsed))
                    return parsed;
            }

            return 0;
        }

        private static decimal ReadDecimal(JsonElement element, string propertyName)
        {
            if (element.ValueKind != JsonValueKind.Object)
                return 0;

            foreach (var property in element.EnumerateObject())
            {
                if (!property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (property.Value.ValueKind == JsonValueKind.Number &&
                    property.Value.TryGetDecimal(out var number))
                    return number;

                if (decimal.TryParse(property.Value.ToString(), out var parsed))
                    return parsed;
            }

            return 0;
        }
    }
}

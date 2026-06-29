using BaraaNootsWeb.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace BaraaNootsWeb.Controllers
{
    public class ProductsController : Controller
    {
        private readonly IConfiguration _configuration;

        public ProductsController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        private bool IsAdmin =>
            (HttpContext.Session.GetString("RoleName") ?? "")
                .Equals("Admin", StringComparison.OrdinalIgnoreCase);

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
                return RedirectToAction("Index", "Login");

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var model = new ProductPagedViewModel
            {
                Categories = await LoadOptions(con, "dbo.Categories", "CategoryID", "CategoryName"),
                Suppliers = await LoadOptions(con, "dbo.Suppliers", "SupplierID", "SupplierName")
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GridData(int skip = 0, int take = 100, string? searchValue = null, string? sort = null)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
                return Unauthorized(new { message = "Нэвтрээгүй байна." });

            skip = Math.Max(0, skip);
            take = take <= 0 ? 100 : Math.Min(take, 300);

            searchValue = (searchValue ?? "").Trim();
            var hasSearch = !string.IsNullOrWhiteSpace(searchValue);

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var whereSql = hasSearch
                ? @"WHERE 
                        p.ProductName LIKE @Search OR
                        p.Barcode LIKE @Search OR
                        c.CategoryName LIKE @Search OR
                        s.SupplierName LIKE @Search"
                : "";

            var countSql = $@"
SELECT COUNT(*)
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
{whereSql};
";

            await using var countCmd = new SqlCommand(countSql, con);
            countCmd.CommandTimeout = 180;

            if (hasSearch)
                countCmd.Parameters.AddWithValue("@Search", "%" + searchValue + "%");

            var totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync());

            var dataSql = $@"
SELECT
    p.ProductID,
    ISNULL(p.Barcode, '') AS Barcode,
    p.ProductName,
    p.CategoryID,
    ISNULL(c.CategoryName, N'') AS CategoryName,
    p.SupplierID,
    ISNULL(s.SupplierName, N'') AS SupplierName,
    p.SalePrice,
    p.CostPrice,
    p.StockQty,
    p.MinStockQty,
    ISNULL(p.Status, N'Active') AS Status
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
{whereSql}
ORDER BY p.ProductID
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
";

            await using var cmd = new SqlCommand(dataSql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@Skip", skip);
            cmd.Parameters.AddWithValue("@Take", take);

            if (hasSearch)
                cmd.Parameters.AddWithValue("@Search", "%" + searchValue + "%");

            var rows = new List<ProductRow>();

            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                rows.Add(new ProductRow
                {
                    ProductID = Convert.ToInt32(reader["ProductID"]),
                    Barcode = reader["Barcode"]?.ToString() ?? "",
                    ProductName = reader["ProductName"]?.ToString() ?? "",
                    CategoryID = Convert.ToInt32(reader["CategoryID"]),
                    CategoryName = reader["CategoryName"]?.ToString() ?? "",
                    SupplierID = Convert.ToInt32(reader["SupplierID"]),
                    SupplierName = reader["SupplierName"]?.ToString() ?? "",
                    SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                    CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                    StockQty = Convert.ToInt32(reader["StockQty"]),
                    MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                    Status = reader["Status"]?.ToString() ?? "Active"
                });
            }

            return Json(new
            {
                data = rows,
                totalCount
            });
        }

        [HttpPost]
        public async Task<IActionResult> GridInsert([FromBody] JsonElement request)
        {
            if (!IsAdmin)
                return StatusCode(403, new { message = "Энэ үйлдлийг хийх эрх зөвхөн Admin хэрэглэгчид байна." });

            var values = ParseProductValues(request);

            var barcode = string.IsNullOrWhiteSpace(values.Barcode)
                ? "AUTO-" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                : values.Barcode.Trim();

            var productName = string.IsNullOrWhiteSpace(values.ProductName)
                ? "Шинэ бараа"
                : values.ProductName.Trim();

            var categoryId = values.CategoryID ?? 1;
            var supplierId = values.SupplierID ?? 1;
            var salePrice = values.SalePrice ?? 0;
            var costPrice = values.CostPrice ?? 0;
            var stockQty = values.StockQty ?? 0;
            var minStockQty = values.MinStockQty ?? 10;
            var status = string.IsNullOrWhiteSpace(values.Status) ? "Active" : values.Status.Trim();

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var sql = @"
INSERT INTO dbo.Products
    (Barcode, ProductName, CategoryID, SupplierID, SalePrice, CostPrice, StockQty, MinStockQty, Status, CreatedAt, UpdatedAt)
VALUES
    (@Barcode, @ProductName, @CategoryID, @SupplierID, @SalePrice, @CostPrice, @StockQty, @MinStockQty, @Status, GETDATE(), GETDATE());

SELECT CAST(SCOPE_IDENTITY() AS INT);
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@Barcode", barcode);
            cmd.Parameters.AddWithValue("@ProductName", productName);
            cmd.Parameters.AddWithValue("@CategoryID", categoryId);
            cmd.Parameters.AddWithValue("@SupplierID", supplierId);
            cmd.Parameters.AddWithValue("@SalePrice", salePrice);
            cmd.Parameters.AddWithValue("@CostPrice", costPrice);
            cmd.Parameters.AddWithValue("@StockQty", stockQty);
            cmd.Parameters.AddWithValue("@MinStockQty", minStockQty);
            cmd.Parameters.AddWithValue("@Status", status);

            var newId = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            return Json(new { success = true, ProductID = newId });
        }

        [HttpPost]
        public async Task<IActionResult> GridUpdate([FromBody] JsonElement request)
        {
            if (!IsAdmin)
                return StatusCode(403, new { message = "Энэ үйлдлийг хийх эрх зөвхөн Admin хэрэглэгчид байна." });

            if (!TryReadInt(request, "key", out var productId) &&
                !TryReadInt(request, "ProductID", out productId))
            {
                return BadRequest(new { message = "ProductID олдсонгүй." });
            }

            var changedValues = ParseGridUpdateValues(request);

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var existing = await LoadProductForEdit(con, productId);

            if (existing == null)
                return NotFound(new { message = "Бараа олдсонгүй." });

            var barcode = changedValues.Barcode ?? existing.Barcode ?? "";
            var productName = changedValues.ProductName ?? existing.ProductName ?? "";
            var categoryId = changedValues.CategoryID ?? existing.CategoryID ?? 1;
            var supplierId = changedValues.SupplierID ?? existing.SupplierID ?? 1;
            var salePrice = changedValues.SalePrice ?? existing.SalePrice ?? 0;
            var costPrice = changedValues.CostPrice ?? existing.CostPrice ?? 0;
            var stockQty = changedValues.StockQty ?? existing.StockQty ?? 0;
            var minStockQty = changedValues.MinStockQty ?? existing.MinStockQty ?? 10;
            var status = changedValues.Status ?? existing.Status ?? "Active";

            var sql = @"
UPDATE dbo.Products
SET
    Barcode = @Barcode,
    ProductName = @ProductName,
    CategoryID = @CategoryID,
    SupplierID = @SupplierID,
    SalePrice = @SalePrice,
    CostPrice = @CostPrice,
    StockQty = @StockQty,
    MinStockQty = @MinStockQty,
    Status = @Status,
    UpdatedAt = GETDATE()
WHERE ProductID = @ProductID;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@ProductID", productId);
            cmd.Parameters.AddWithValue("@Barcode", barcode);
            cmd.Parameters.AddWithValue("@ProductName", productName);
            cmd.Parameters.AddWithValue("@CategoryID", categoryId);
            cmd.Parameters.AddWithValue("@SupplierID", supplierId);
            cmd.Parameters.AddWithValue("@SalePrice", salePrice);
            cmd.Parameters.AddWithValue("@CostPrice", costPrice);
            cmd.Parameters.AddWithValue("@StockQty", stockQty);
            cmd.Parameters.AddWithValue("@MinStockQty", minStockQty);
            cmd.Parameters.AddWithValue("@Status", status);

            await cmd.ExecuteNonQueryAsync();

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> GridDelete([FromBody] JsonElement request)
        {
            if (!IsAdmin)
                return StatusCode(403, new { message = "Энэ үйлдлийг хийх эрх зөвхөн Admin хэрэглэгчид байна." });

            if (!TryReadInt(request, "key", out var productId) &&
                !TryReadInt(request, "ProductID", out productId))
            {
                return BadRequest(new { message = "ProductID олдсонгүй." });
            }

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            var sql = @"
UPDATE dbo.Products
SET Status = N'Deleted',
    UpdatedAt = GETDATE()
WHERE ProductID = @ProductID;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@ProductID", productId);

            await cmd.ExecuteNonQueryAsync();

            return Json(new { success = true });
        }

        private static async Task<List<OptionItem>> LoadOptions(
            SqlConnection con,
            string tableName,
            string idColumn,
            string nameColumn)
        {
            var sql = $@"
SELECT {idColumn} AS Id, {nameColumn} AS Name
FROM {tableName}
ORDER BY {nameColumn};
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            var list = new List<OptionItem>();

            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                list.Add(new OptionItem
                {
                    Id = Convert.ToInt32(reader["Id"]),
                    Name = reader["Name"]?.ToString() ?? ""
                });
            }

            return list;
        }

        private static async Task<ProductEditValues?> LoadProductForEdit(SqlConnection con, int productId)
        {
            var sql = @"
SELECT TOP 1
    ProductID,
    Barcode,
    ProductName,
    CategoryID,
    SupplierID,
    SalePrice,
    CostPrice,
    StockQty,
    MinStockQty,
    Status
FROM dbo.Products
WHERE ProductID = @ProductID;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;
            cmd.Parameters.AddWithValue("@ProductID", productId);

            await using var reader = await cmd.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return null;

            return new ProductEditValues
            {
                Barcode = reader["Barcode"]?.ToString(),
                ProductName = reader["ProductName"]?.ToString(),
                CategoryID = Convert.ToInt32(reader["CategoryID"]),
                SupplierID = Convert.ToInt32(reader["SupplierID"]),
                SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                StockQty = Convert.ToInt32(reader["StockQty"]),
                MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                Status = reader["Status"]?.ToString()
            };
        }

        private static ProductEditValues ParseGridUpdateValues(JsonElement request)
        {
            if (TryGetPropertyIgnoreCase(request, "values", out var valuesElement))
            {
                if (valuesElement.ValueKind == JsonValueKind.String)
                {
                    var json = valuesElement.GetString();

                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        using var document = JsonDocument.Parse(json);
                        return ParseProductValues(document.RootElement);
                    }
                }

                if (valuesElement.ValueKind == JsonValueKind.Object)
                {
                    return ParseProductValues(valuesElement);
                }
            }

            return ParseProductValues(request);
        }

        private static ProductEditValues ParseProductValues(JsonElement element)
        {
            var values = new ProductEditValues();

            if (TryReadString(element, "Barcode", out var barcode))
                values.Barcode = barcode;

            if (TryReadString(element, "ProductName", out var productName))
                values.ProductName = productName;

            if (TryReadInt(element, "CategoryID", out var categoryId))
                values.CategoryID = categoryId;

            if (TryReadInt(element, "SupplierID", out var supplierId))
                values.SupplierID = supplierId;

            if (TryReadDecimal(element, "SalePrice", out var salePrice))
                values.SalePrice = salePrice;

            if (TryReadDecimal(element, "CostPrice", out var costPrice))
                values.CostPrice = costPrice;

            if (TryReadInt(element, "StockQty", out var stockQty))
                values.StockQty = stockQty;

            if (TryReadInt(element, "MinStockQty", out var minStockQty))
                values.MinStockQty = minStockQty;

            if (TryReadString(element, "Status", out var status))
                values.Status = status;

            return values;
        }

        private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement value)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                    {
                        value = property.Value;
                        return true;
                    }
                }
            }

            value = default;
            return false;
        }

        private static bool TryReadString(JsonElement element, string propertyName, out string? value)
        {
            value = null;

            if (!TryGetPropertyIgnoreCase(element, propertyName, out var property))
                return false;

            if (property.ValueKind == JsonValueKind.Null || property.ValueKind == JsonValueKind.Undefined)
                return false;

            value = property.ToString();
            return true;
        }

        private static bool TryReadInt(JsonElement element, string propertyName, out int value)
        {
            value = 0;

            if (!TryGetPropertyIgnoreCase(element, propertyName, out var property))
                return false;

            if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out value))
                return true;

            if (property.ValueKind == JsonValueKind.String &&
                int.TryParse(property.GetString(), out value))
                return true;

            return false;
        }

        private static bool TryReadDecimal(JsonElement element, string propertyName, out decimal value)
        {
            value = 0;

            if (!TryGetPropertyIgnoreCase(element, propertyName, out var property))
                return false;

            if (property.ValueKind == JsonValueKind.Number && property.TryGetDecimal(out value))
                return true;

            if (property.ValueKind == JsonValueKind.String &&
                decimal.TryParse(property.GetString(), out value))
                return true;

            return false;
        }

        private class ProductEditValues
        {
            public string? Barcode { get; set; }
            public string? ProductName { get; set; }
            public int? CategoryID { get; set; }
            public int? SupplierID { get; set; }
            public decimal? SalePrice { get; set; }
            public decimal? CostPrice { get; set; }
            public int? StockQty { get; set; }
            public int? MinStockQty { get; set; }
            public string? Status { get; set; }
        }
    }
}

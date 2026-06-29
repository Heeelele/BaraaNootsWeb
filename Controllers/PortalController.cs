using BaraaNootsWeb.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace BaraaNootsWeb.Controllers
{
    public class PortalController : Controller
    {
        private readonly IConfiguration _configuration;

        public PortalController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
            {
                return RedirectToAction("Index", "Login");
            }

            var model = new PortalViewModel
            {
                Username = HttpContext.Session.GetString("Username") ?? "",
                RoleName = HttpContext.Session.GetString("RoleName") ?? "Viewer"
            };

            try
            {
                await using var con = new SqlConnection(ConnectionString);
                await con.OpenAsync();

                model.Summary = await LoadSummary(con);
                model.Products = await LoadProductPreview(con);
                model.SmartAlerts = await LoadSmartAlerts(con);
            }
            catch (Exception ex)
            {
                model.ErrorMessage = ex.Message;
            }

            return View(model);
        }

        private static async Task<PortalSummary> LoadSummary(SqlConnection con)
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

            var summary = new PortalSummary();

            if (await reader.ReadAsync())
            {
                summary.TotalProducts = Convert.ToInt32(reader["TotalProducts"]);
                summary.TotalStockQty = Convert.ToInt64(reader["TotalStockQty"]);
                summary.TotalStockValue = Convert.ToDecimal(reader["TotalStockValue"]);
                summary.LowStockCount = Convert.ToInt32(reader["LowStockCount"]);
                summary.CriticalCount = Convert.ToInt32(reader["CriticalCount"]);
                summary.PriceIssueCount = Convert.ToInt32(reader["PriceIssueCount"]);
            }

            return summary;
        }

        private static async Task<List<PortalProductPreview>> LoadProductPreview(SqlConnection con)
        {
            var sql = @"
SELECT TOP 12
    p.ProductID,
    ISNULL(p.Barcode, '') AS Barcode,
    p.ProductName,
    ISNULL(c.CategoryName, N'') AS CategoryName,
    ISNULL(s.SupplierName, N'') AS SupplierName,
    p.SalePrice,
    p.StockQty,
    CASE
        WHEN p.StockQty <= 0 THEN N'Critical'
        WHEN p.StockQty <= p.MinStockQty THEN N'Low Stock'
        WHEN p.CostPrice > 0 AND p.SalePrice < p.CostPrice THEN N'Price Risk'
        ELSE N'Normal'
    END AS RiskLevel
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
ORDER BY p.ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<PortalProductPreview>();

            while (await reader.ReadAsync())
            {
                list.Add(new PortalProductPreview
                {
                    ProductID = Convert.ToInt32(reader["ProductID"]),
                    Barcode = reader["Barcode"]?.ToString() ?? "",
                    ProductName = reader["ProductName"]?.ToString() ?? "",
                    CategoryName = reader["CategoryName"]?.ToString() ?? "",
                    SupplierName = reader["SupplierName"]?.ToString() ?? "",
                    SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                    StockQty = Convert.ToInt32(reader["StockQty"]),
                    RiskLevel = reader["RiskLevel"]?.ToString() ?? ""
                });
            }

            return list;
        }

        private static async Task<List<PortalSmartAlert>> LoadSmartAlerts(SqlConnection con)
        {
            var sql = @"
SELECT TOP 8
    p.ProductName,
    ISNULL(s.SupplierName, N'') AS SupplierName,
    p.StockQty,
    p.MinStockQty,
    CASE
        WHEN p.StockQty < p.MinStockQty THEN (p.MinStockQty * 3) - p.StockQty
        ELSE 0
    END AS SuggestedOrderQty,
    CASE
        WHEN p.StockQty <= 0 THEN N'Үлдэгдэл дууссан'
        WHEN p.StockQty <= p.MinStockQty THEN N'Дахин захиалах шаардлагатай'
        WHEN p.CostPrice > 0 AND p.SalePrice < p.CostPrice THEN N'Үнэний эрсдэлтэй'
        ELSE N'Хэвийн'
    END AS Reason
FROM dbo.Products p
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
WHERE p.StockQty <= p.MinStockQty
   OR p.StockQty <= 0
   OR p.CostPrice > 0 AND p.SalePrice < p.CostPrice
ORDER BY p.ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<PortalSmartAlert>();

            while (await reader.ReadAsync())
            {
                list.Add(new PortalSmartAlert
                {
                    ProductName = reader["ProductName"]?.ToString() ?? "",
                    SupplierName = reader["SupplierName"]?.ToString() ?? "",
                    StockQty = Convert.ToInt32(reader["StockQty"]),
                    MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                    SuggestedOrderQty = Convert.ToInt32(reader["SuggestedOrderQty"]),
                    Reason = reader["Reason"]?.ToString() ?? ""
                });
            }

            return list;
        }
    }
}


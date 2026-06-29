using BaraaNootsWeb.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace BaraaNootsWeb.Controllers
{
    public class SmartController : Controller
    {
        private readonly IConfiguration _configuration;

        public SmartController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection") ?? "";

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("Username")))
                return RedirectToAction("Index", "Login");

            var model = new SmartDashboardViewModel();

            await using var con = new SqlConnection(ConnectionString);
            await con.OpenAsync();

            model.Summary = await GetSummary(con);
            model.Suggestions = await GetReorderSuggestions(con);
            model.RiskDistribution = await GetRiskDistribution(con);
            model.PriceIssues = await GetPriceIssues(con);

            return View(model);
        }

        private static async Task<SmartSummary> GetSummary(SqlConnection con)
        {
            var sql = @"
SELECT
    COUNT(*) AS TotalProducts,
    ISNULL(SUM(CAST(StockQty AS BIGINT)), 0) AS TotalStockQty,
    ISNULL(SUM(CAST(StockQty AS DECIMAL(18,2)) * SalePrice), 0) AS TotalStockValue,
    SUM(CASE WHEN StockQty > 0 AND StockQty <= MinStockQty THEN 1 ELSE 0 END) AS LowStockCount,
    SUM(CASE WHEN StockQty <= 0 THEN 1 ELSE 0 END) AS CriticalStockCount,
    SUM(CASE WHEN CostPrice > 0 AND SalePrice < CostPrice THEN 1 ELSE 0 END) AS PriceIssueCount,
    (
        SELECT COUNT(*)
        FROM (
            SELECT Barcode
            FROM dbo.Products
            WHERE Barcode IS NOT NULL AND LTRIM(RTRIM(Barcode)) <> ''
            GROUP BY Barcode
            HAVING COUNT(*) > 1
        ) d
    ) AS DuplicateBarcodeCount
FROM dbo.Products;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var summary = new SmartSummary();

            if (await reader.ReadAsync())
            {
                summary.TotalProducts = Convert.ToInt32(reader["TotalProducts"]);
                summary.TotalStockQty = Convert.ToInt64(reader["TotalStockQty"]);
                summary.TotalStockValue = Convert.ToDecimal(reader["TotalStockValue"]);
                summary.LowStockCount = Convert.ToInt32(reader["LowStockCount"]);
                summary.CriticalStockCount = Convert.ToInt32(reader["CriticalStockCount"]);
                summary.PriceIssueCount = Convert.ToInt32(reader["PriceIssueCount"]);
                summary.DuplicateBarcodeCount = Convert.ToInt32(reader["DuplicateBarcodeCount"]);
            }

            return summary;
        }

        private static async Task<List<ReorderSuggestion>> GetReorderSuggestions(SqlConnection con)
        {
            var sql = @"
SELECT TOP 30
    p.ProductID,
    ISNULL(p.Barcode, '') AS Barcode,
    p.ProductName,
    ISNULL(c.CategoryName, N'') AS CategoryName,
    ISNULL(s.SupplierName, N'') AS SupplierName,
    p.StockQty,
    p.MinStockQty,
    p.SalePrice,
    p.CostPrice,
    p.SalePrice - p.CostPrice AS ProfitMargin,
    CASE
        WHEN p.StockQty <= 0 THEN N'Critical'
        WHEN p.StockQty <= p.MinStockQty THEN N'Low Stock'
        WHEN p.CostPrice > 0 AND p.SalePrice < p.CostPrice THEN N'Price Risk'
        ELSE N'Normal'
    END AS RiskLevel,
    CASE
        WHEN p.StockQty < p.MinStockQty THEN (p.MinStockQty * 3) - p.StockQty
        ELSE 0
    END AS SuggestedOrderQty,
    CASE
        WHEN p.StockQty <= 0 THEN 1
        WHEN p.StockQty <= p.MinStockQty THEN 2
        WHEN p.CostPrice > 0 AND p.SalePrice < p.CostPrice THEN 3
        ELSE 4
    END AS RiskSort
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
LEFT JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
WHERE p.StockQty <= p.MinStockQty
   OR p.StockQty <= 0
   OR (p.CostPrice > 0 AND p.SalePrice < p.CostPrice)
ORDER BY RiskSort ASC, SuggestedOrderQty DESC, p.ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<ReorderSuggestion>();

            while (await reader.ReadAsync())
            {
                list.Add(new ReorderSuggestion
                {
                    ProductID = Convert.ToInt32(reader["ProductID"]),
                    Barcode = reader["Barcode"]?.ToString() ?? "",
                    ProductName = reader["ProductName"]?.ToString() ?? "",
                    CategoryName = reader["CategoryName"]?.ToString() ?? "",
                    SupplierName = reader["SupplierName"]?.ToString() ?? "",
                    StockQty = Convert.ToInt32(reader["StockQty"]),
                    MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                    SuggestedOrderQty = Convert.ToInt32(reader["SuggestedOrderQty"]),
                    RiskLevel = reader["RiskLevel"]?.ToString() ?? "",
                    SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                    CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                    ProfitMargin = Convert.ToDecimal(reader["ProfitMargin"])
                });
            }

            return list;
        }

        private static async Task<List<RiskDistributionItem>> GetRiskDistribution(SqlConnection con)
        {
            var sql = @"
SELECT RiskLevel, COUNT(*) AS CountItems
FROM (
    SELECT
        CASE
            WHEN StockQty <= 0 THEN N'Critical'
            WHEN StockQty <= MinStockQty THEN N'Low Stock'
            WHEN CostPrice > 0 AND SalePrice < CostPrice THEN N'Price Risk'
            ELSE N'Normal'
        END AS RiskLevel
    FROM dbo.Products
) x
GROUP BY RiskLevel
ORDER BY
    CASE RiskLevel
        WHEN N'Critical' THEN 1
        WHEN N'Low Stock' THEN 2
        WHEN N'Price Risk' THEN 3
        ELSE 4
    END;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<RiskDistributionItem>();

            while (await reader.ReadAsync())
            {
                list.Add(new RiskDistributionItem
                {
                    RiskLevel = reader["RiskLevel"]?.ToString() ?? "",
                    CountItems = Convert.ToInt32(reader["CountItems"])
                });
            }

            return list;
        }

        private static async Task<List<PriceIssueItem>> GetPriceIssues(SqlConnection con)
        {
            var sql = @"
SELECT TOP 30
    ProductID,
    ISNULL(Barcode, '') AS Barcode,
    ProductName,
    CostPrice,
    SalePrice,
    CostPrice - SalePrice AS MarginLoss
FROM dbo.Products
WHERE CostPrice > 0 AND SalePrice < CostPrice
ORDER BY MarginLoss DESC, ProductID DESC;
";

            await using var cmd = new SqlCommand(sql, con);
            cmd.CommandTimeout = 180;

            await using var reader = await cmd.ExecuteReaderAsync();

            var list = new List<PriceIssueItem>();

            while (await reader.ReadAsync())
            {
                list.Add(new PriceIssueItem
                {
                    ProductID = Convert.ToInt32(reader["ProductID"]),
                    Barcode = reader["Barcode"]?.ToString() ?? "",
                    ProductName = reader["ProductName"]?.ToString() ?? "",
                    CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                    SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                    MarginLoss = Convert.ToDecimal(reader["MarginLoss"])
                });
            }

            return list;
        }
    }
}




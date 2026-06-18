using BaraaNootsWeb.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace BaraaNootsWeb.Controllers;

public class ProductsController : Controller
{
    private readonly string _connectionString;

    public ProductsController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }

    public async Task<IActionResult> Index()
    {
        var model = new ProductPagedViewModel();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await LoadOptions(connection, model);
        await LoadDashboard(connection, model);

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> GridData(int skip = 0, int take = 60000, string? searchValue = null, string? sort = null)
    {
        if (skip < 0) skip = 0;
        if (take < 1) take = 60000;
        if (take > 60000) take = 60000;

        var orderColumn = "p.ProductID";
        var orderDirection = "ASC";

        if (!string.IsNullOrWhiteSpace(sort))
        {
            try
            {
                using var document = JsonDocument.Parse(sort);
                var firstSort = document.RootElement.EnumerateArray().FirstOrDefault();

                if (firstSort.ValueKind == JsonValueKind.Object)
                {
                    var selector = firstSort.TryGetProperty("selector", out var selectorElement)
                        ? selectorElement.GetString()
                        : null;

                    var desc = firstSort.TryGetProperty("desc", out var descElement)
                        && descElement.ValueKind == JsonValueKind.True;

                    orderColumn = selector switch
                    {
                        "ProductID" => "p.ProductID",
                        "Barcode" => "p.Barcode",
                        "ProductName" => "p.ProductName",
                        "CategoryID" => "c.CategoryName",
                        "SupplierID" => "s.SupplierName",
                        "SalePrice" => "p.SalePrice",
                        "CostPrice" => "p.CostPrice",
                        "StockQty" => "p.StockQty",
                        "MinStockQty" => "p.MinStockQty",
                        "Status" => "p.Status",
                        _ => "p.ProductID"
                    };

                    orderDirection = desc ? "DESC" : "ASC";
                }
            }
            catch
            {
                orderColumn = "p.ProductID";
                orderDirection = "ASC";
            }
        }

        var rows = new List<ProductRow>();
        var totalCount = 0;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var sql = $"""
            SELECT COUNT(*) AS TotalCount
            FROM dbo.Products p
            INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
            INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
            WHERE
                p.Status = N'Active'
                AND (
                    @SearchValue IS NULL
                    OR p.Barcode LIKE N'%' + @SearchValue + N'%'
                    OR p.ProductName LIKE N'%' + @SearchValue + N'%'
                    OR c.CategoryName LIKE N'%' + @SearchValue + N'%'
                    OR s.SupplierName LIKE N'%' + @SearchValue + N'%'
                );

            SELECT
                p.ProductID,
                p.Barcode,
                p.ProductName,
                p.CategoryID,
                c.CategoryName,
                p.SupplierID,
                s.SupplierName,
                p.SalePrice,
                p.CostPrice,
                p.StockQty,
                p.MinStockQty,
                p.Status
            FROM dbo.Products p
            INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
            INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
            WHERE
                p.Status = N'Active'
                AND (
                    @SearchValue IS NULL
                    OR p.Barcode LIKE N'%' + @SearchValue + N'%'
                    OR p.ProductName LIKE N'%' + @SearchValue + N'%'
                    OR c.CategoryName LIKE N'%' + @SearchValue + N'%'
                    OR s.SupplierName LIKE N'%' + @SearchValue + N'%'
                )
            ORDER BY {orderColumn} {orderDirection}
            OFFSET @Skip ROWS
            FETCH NEXT @Take ROWS ONLY;
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Skip", skip);
        command.Parameters.AddWithValue("@Take", take);
        command.Parameters.AddWithValue("@SearchValue", string.IsNullOrWhiteSpace(searchValue) ? DBNull.Value : searchValue);

        await using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            totalCount = Convert.ToInt32(reader["TotalCount"]);
        }

        await reader.NextResultAsync();

        while (await reader.ReadAsync())
        {
            rows.Add(new ProductRow
            {
                ProductID = Convert.ToInt32(reader["ProductID"]),
                Barcode = Convert.ToString(reader["Barcode"]) ?? "",
                ProductName = Convert.ToString(reader["ProductName"]) ?? "",
                CategoryID = Convert.ToInt32(reader["CategoryID"]),
                CategoryName = Convert.ToString(reader["CategoryName"]) ?? "",
                SupplierID = Convert.ToInt32(reader["SupplierID"]),
                SupplierName = Convert.ToString(reader["SupplierName"]) ?? "",
                SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                StockQty = Convert.ToInt32(reader["StockQty"]),
                MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                Status = Convert.ToString(reader["Status"]) ?? ""
            });
        }

        return Json(new
        {
            data = rows,
            totalCount
        });
    }

    [HttpPost]
    public async Task<IActionResult> GridInsert([FromBody] Dictionary<string, JsonElement> values)
    {
        if (HttpContext.Session.GetString("RoleName") != "Admin")
        {
            return StatusCode(403, new { message = "Зөвхөн Admin бараа нэмэх эрхтэй." });
        }
        var barcode = GetString(values, "Barcode", "");
        var productName = GetString(values, "ProductName", "");
        var categoryId = GetInt(values, "CategoryID", 1);
        var supplierId = GetInt(values, "SupplierID", 1);
        var salePrice = GetDecimal(values, "SalePrice", 0);
        var costPrice = GetDecimal(values, "CostPrice", 0);
        var stockQty = GetInt(values, "StockQty", 0);
        var minStockQty = GetInt(values, "MinStockQty", 10);

        if (string.IsNullOrWhiteSpace(barcode))
        {
            return BadRequest(new { message = "Barcode хоосон байна" });
        }

        if (string.IsNullOrWhiteSpace(productName))
        {
            return BadRequest(new { message = "Барааны нэр хоосон байна" });
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var checkCommand = new SqlCommand("""
            SELECT COUNT(*)
            FROM dbo.Products
            WHERE Barcode = @Barcode
            """, connection);

        checkCommand.Parameters.AddWithValue("@Barcode", barcode);

        var duplicateCount = Convert.ToInt32(await checkCommand.ExecuteScalarAsync());

        if (duplicateCount > 0)
        {
            return BadRequest(new { message = "Энэ barcode бүртгэлтэй байна" });
        }

        await using var command = new SqlCommand("""
            INSERT INTO dbo.Products (
                Barcode,
                ProductName,
                CategoryID,
                SupplierID,
                SalePrice,
                CostPrice,
                StockQty,
                MinStockQty,
                Status
            )
            VALUES (
                @Barcode,
                @ProductName,
                @CategoryID,
                @SupplierID,
                @SalePrice,
                @CostPrice,
                @StockQty,
                @MinStockQty,
                N'Active'
            );

            DECLARE @ProductID INT = SCOPE_IDENTITY();

            INSERT INTO dbo.StockMovements (
                ProductID,
                MovementType,
                Quantity,
                OldStockQty,
                NewStockQty,
                ReferenceTable,
                ReferenceID,
                CreatedBy
            )
            VALUES (
                @ProductID,
                N'INITIAL',
                @StockQty,
                0,
                @StockQty,
                N'Products',
                @ProductID,
                1
            );

            INSERT INTO dbo.AuditLogs (UserID, ActionName, TableName, RecordID, Description)
            VALUES (1, N'Бараа нэмсэн', N'Products', @ProductID, N'DevExpress grid дээрээс бараа нэмсэн.');
            """, connection);

        command.Parameters.AddWithValue("@Barcode", barcode);
        command.Parameters.AddWithValue("@ProductName", productName);
        command.Parameters.AddWithValue("@CategoryID", categoryId);
        command.Parameters.AddWithValue("@SupplierID", supplierId);
        command.Parameters.AddWithValue("@SalePrice", salePrice);
        command.Parameters.AddWithValue("@CostPrice", costPrice);
        command.Parameters.AddWithValue("@StockQty", stockQty);
        command.Parameters.AddWithValue("@MinStockQty", minStockQty);

        await command.ExecuteNonQueryAsync();

        return Json(new { success = true });
    }

    [HttpPost]
    public async Task<IActionResult> GridUpdate([FromBody] GridUpdateRequest request)
    {
        if (HttpContext.Session.GetString("RoleName") != "Admin")
        {
            return StatusCode(403, new { message = "Зөвхөн Admin бараа засах эрхтэй." });
        }
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        ProductRow? current = null;

        await using var selectCommand = new SqlCommand("""
            SELECT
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
            WHERE ProductID = @ProductID
            AND Status = N'Active'
            """, connection);

        selectCommand.Parameters.AddWithValue("@ProductID", request.Key);

        await using var reader = await selectCommand.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            current = new ProductRow
            {
                ProductID = Convert.ToInt32(reader["ProductID"]),
                Barcode = Convert.ToString(reader["Barcode"]) ?? "",
                ProductName = Convert.ToString(reader["ProductName"]) ?? "",
                CategoryID = Convert.ToInt32(reader["CategoryID"]),
                SupplierID = Convert.ToInt32(reader["SupplierID"]),
                SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                CostPrice = Convert.ToDecimal(reader["CostPrice"]),
                StockQty = Convert.ToInt32(reader["StockQty"]),
                MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                Status = Convert.ToString(reader["Status"]) ?? ""
            };
        }

        await reader.CloseAsync();

        if (current == null)
        {
            return NotFound(new { message = "Бараа олдсонгүй" });
        }

        var barcode = GetString(request.Values, "Barcode", current.Barcode);
        var productName = GetString(request.Values, "ProductName", current.ProductName);
        var categoryId = GetInt(request.Values, "CategoryID", current.CategoryID);
        var supplierId = GetInt(request.Values, "SupplierID", current.SupplierID);
        var salePrice = GetDecimal(request.Values, "SalePrice", current.SalePrice);
        var costPrice = GetDecimal(request.Values, "CostPrice", current.CostPrice);
        var stockQty = GetInt(request.Values, "StockQty", current.StockQty);
        var minStockQty = GetInt(request.Values, "MinStockQty", current.MinStockQty);

        if (string.IsNullOrWhiteSpace(barcode))
        {
            return BadRequest(new { message = "Barcode хоосон байна" });
        }

        if (string.IsNullOrWhiteSpace(productName))
        {
            return BadRequest(new { message = "Барааны нэр хоосон байна" });
        }

        await using var checkCommand = new SqlCommand("""
            SELECT COUNT(*)
            FROM dbo.Products
            WHERE Barcode = @Barcode
            AND ProductID <> @ProductID
            """, connection);

        checkCommand.Parameters.AddWithValue("@Barcode", barcode);
        checkCommand.Parameters.AddWithValue("@ProductID", request.Key);

        var duplicateCount = Convert.ToInt32(await checkCommand.ExecuteScalarAsync());

        if (duplicateCount > 0)
        {
            return BadRequest(new { message = "Энэ barcode өөр бараанд бүртгэлтэй байна" });
        }

        await using var updateCommand = new SqlCommand("""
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
                UpdatedAt = GETDATE()
            WHERE ProductID = @ProductID
            AND Status = N'Active';

            INSERT INTO dbo.AuditLogs (UserID, ActionName, TableName, RecordID, Description)
            VALUES (1, N'Бараа зассан', N'Products', @ProductID, N'DevExpress grid дээрээс барааны мэдээлэл зассан.');
            """, connection);

        updateCommand.Parameters.AddWithValue("@ProductID", request.Key);
        updateCommand.Parameters.AddWithValue("@Barcode", barcode);
        updateCommand.Parameters.AddWithValue("@ProductName", productName);
        updateCommand.Parameters.AddWithValue("@CategoryID", categoryId);
        updateCommand.Parameters.AddWithValue("@SupplierID", supplierId);
        updateCommand.Parameters.AddWithValue("@SalePrice", salePrice);
        updateCommand.Parameters.AddWithValue("@CostPrice", costPrice);
        updateCommand.Parameters.AddWithValue("@StockQty", stockQty);
        updateCommand.Parameters.AddWithValue("@MinStockQty", minStockQty);

        await updateCommand.ExecuteNonQueryAsync();

        return Json(new { success = true });
    }

    [HttpPost]
    public async Task<IActionResult> GridDelete([FromBody] GridDeleteRequest request)
    {
        if (HttpContext.Session.GetString("RoleName") != "Admin")
        {
            return StatusCode(403, new { message = "Зөвхөн Admin бараа устгах эрхтэй." });
        }
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            UPDATE dbo.Products
            SET
                Status = N'Deleted',
                UpdatedAt = GETDATE()
            WHERE ProductID = @ProductID;

            INSERT INTO dbo.AuditLogs (UserID, ActionName, TableName, RecordID, Description)
            VALUES (1, N'Бараа устгасан', N'Products', @ProductID, N'DevExpress grid дээрээс бараа устгасан.');
            """, connection);

        command.Parameters.AddWithValue("@ProductID", request.ProductID);

        await command.ExecuteNonQueryAsync();

        return Json(new { success = true });
    }

    [HttpGet]
    public async Task<IActionResult> InsightSummary()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                COUNT(*) AS TotalProducts,
                ISNULL(SUM(StockQty), 0) AS TotalStockQty,
                ISNULL(SUM(StockQty * SalePrice), 0) AS TotalStockValue,
                SUM(CASE WHEN StockQty <= MinStockQty THEN 1 ELSE 0 END) AS LowStockCount,
                SUM(CASE WHEN SalePrice <= CostPrice THEN 1 ELSE 0 END) AS PriceIssueCount,
                SUM(CASE WHEN StockQty = 0 THEN 1 ELSE 0 END) AS OutOfStockCount,
                SUM(CASE WHEN StockQty < 0 THEN 1 ELSE 0 END) AS NegativeStockCount
            FROM dbo.Products
            WHERE Status = N'Active'
            """, connection);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return Json(new { });
        }

        return Json(new
        {
            totalProducts = Convert.ToInt32(reader["TotalProducts"]),
            totalStockQty = Convert.ToInt32(reader["TotalStockQty"]),
            totalStockValue = Convert.ToDecimal(reader["TotalStockValue"]),
            lowStockCount = Convert.ToInt32(reader["LowStockCount"]),
            priceIssueCount = Convert.ToInt32(reader["PriceIssueCount"]),
            outOfStockCount = Convert.ToInt32(reader["OutOfStockCount"]),
            negativeStockCount = Convert.ToInt32(reader["NegativeStockCount"])
        });
    }

    [HttpGet]
    public async Task<IActionResult> CategoryInsight()
    {
        var rows = new List<object>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                c.CategoryName,
                COUNT(p.ProductID) AS ProductCount,
                ISNULL(SUM(p.StockQty), 0) AS TotalStockQty,
                ISNULL(SUM(p.StockQty * p.SalePrice), 0) AS TotalStockValue
            FROM dbo.Categories c
            INNER JOIN dbo.Products p ON c.CategoryID = p.CategoryID
            WHERE p.Status = N'Active'
            GROUP BY c.CategoryName
            ORDER BY TotalStockValue DESC
            """, connection);

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            rows.Add(new
            {
                CategoryName = Convert.ToString(reader["CategoryName"]) ?? "",
                ProductCount = Convert.ToInt32(reader["ProductCount"]),
                TotalStockQty = Convert.ToInt32(reader["TotalStockQty"]),
                TotalStockValue = Convert.ToDecimal(reader["TotalStockValue"])
            });
        }

        return Json(rows);
    }

    [HttpGet]
    public async Task<IActionResult> AnomalyData(int skip = 0, int take = 100, string? searchValue = null)
    {
        if (skip < 0) skip = 0;
        if (take < 1) take = 100;
        if (take > 500) take = 500;

        var rows = new List<AnomalyRow>();
        var totalCount = 0;

        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            await using var command = new SqlCommand("""
                CREATE TABLE #Anomalies (
                    AnomalyKey NVARCHAR(100) NOT NULL,
                    ProductID INT NOT NULL,
                    Barcode NVARCHAR(200) NOT NULL,
                    ProductName NVARCHAR(500) NOT NULL,
                    CategoryName NVARCHAR(200) NOT NULL,
                    SupplierName NVARCHAR(300) NOT NULL,
                    AnomalyType NVARCHAR(100) NOT NULL,
                    Severity NVARCHAR(50) NOT NULL,
                    Description NVARCHAR(1000) NOT NULL,
                    StockQty INT NOT NULL,
                    MinStockQty INT NOT NULL,
                    SalePrice DECIMAL(18,2) NOT NULL,
                    CostPrice DECIMAL(18,2) NOT NULL
                );

                INSERT INTO #Anomalies
                SELECT
                    CONVERT(NVARCHAR(30), p.ProductID) + N'-LOW',
                    p.ProductID,
                    p.Barcode,
                    p.ProductName,
                    c.CategoryName,
                    s.SupplierName,
                    N'Бага үлдэгдэл',
                    CASE WHEN p.StockQty = 0 THEN N'High' ELSE N'Medium' END,
                    N'Барааны үлдэгдэл доод хэмжээнээс бага буюу тэнцүү байна.',
                    p.StockQty,
                    p.MinStockQty,
                    p.SalePrice,
                    p.CostPrice
                FROM dbo.Products p
                INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
                INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
                WHERE p.Status = N'Active'
                AND p.StockQty <= p.MinStockQty;

                INSERT INTO #Anomalies
                SELECT
                    CONVERT(NVARCHAR(30), p.ProductID) + N'-PRICE',
                    p.ProductID,
                    p.Barcode,
                    p.ProductName,
                    c.CategoryName,
                    s.SupplierName,
                    N'Үнэний алдаа',
                    N'High',
                    N'Борлуулах үнэ өртгөөс бага эсвэл тэнцүү байна.',
                    p.StockQty,
                    p.MinStockQty,
                    p.SalePrice,
                    p.CostPrice
                FROM dbo.Products p
                INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
                INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
                WHERE p.Status = N'Active'
                AND p.SalePrice <= p.CostPrice;

                INSERT INTO #Anomalies
                SELECT
                    CONVERT(NVARCHAR(30), p.ProductID) + N'-NEGATIVE',
                    p.ProductID,
                    p.Barcode,
                    p.ProductName,
                    c.CategoryName,
                    s.SupplierName,
                    N'Сөрөг үлдэгдэл',
                    N'Critical',
                    N'Барааны үлдэгдэл 0-ээс бага байна.',
                    p.StockQty,
                    p.MinStockQty,
                    p.SalePrice,
                    p.CostPrice
                FROM dbo.Products p
                INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
                INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
                WHERE p.Status = N'Active'
                AND p.StockQty < 0;

                INSERT INTO #Anomalies
                SELECT
                    CONVERT(NVARCHAR(30), p.ProductID) + N'-DUPLICATE',
                    p.ProductID,
                    p.Barcode,
                    p.ProductName,
                    c.CategoryName,
                    s.SupplierName,
                    N'Duplicate barcode',
                    N'High',
                    N'Ижил barcode өөр бараанд давхар бүртгэгдсэн байна.',
                    p.StockQty,
                    p.MinStockQty,
                    p.SalePrice,
                    p.CostPrice
                FROM dbo.Products p
                INNER JOIN dbo.Categories c ON p.CategoryID = c.CategoryID
                INNER JOIN dbo.Suppliers s ON p.SupplierID = s.SupplierID
                INNER JOIN (
                    SELECT Barcode
                    FROM dbo.Products
                    WHERE Status = N'Active'
                    GROUP BY Barcode
                    HAVING COUNT(*) > 1
                ) d ON p.Barcode = d.Barcode
                WHERE p.Status = N'Active';

                SELECT COUNT(*) AS TotalCount
                FROM #Anomalies
                WHERE
                    @SearchValue IS NULL
                    OR Barcode LIKE N'%' + @SearchValue + N'%'
                    OR ProductName LIKE N'%' + @SearchValue + N'%'
                    OR CategoryName LIKE N'%' + @SearchValue + N'%'
                    OR SupplierName LIKE N'%' + @SearchValue + N'%'
                    OR AnomalyType LIKE N'%' + @SearchValue + N'%'
                    OR Severity LIKE N'%' + @SearchValue + N'%';

                SELECT
                    AnomalyKey,
                    ProductID,
                    Barcode,
                    ProductName,
                    CategoryName,
                    SupplierName,
                    AnomalyType,
                    Severity,
                    Description,
                    StockQty,
                    MinStockQty,
                    SalePrice,
                    CostPrice
                FROM #Anomalies
                WHERE
                    @SearchValue IS NULL
                    OR Barcode LIKE N'%' + @SearchValue + N'%'
                    OR ProductName LIKE N'%' + @SearchValue + N'%'
                    OR CategoryName LIKE N'%' + @SearchValue + N'%'
                    OR SupplierName LIKE N'%' + @SearchValue + N'%'
                    OR AnomalyType LIKE N'%' + @SearchValue + N'%'
                    OR Severity LIKE N'%' + @SearchValue + N'%'
                ORDER BY
                    CASE Severity
                        WHEN N'Critical' THEN 1
                        WHEN N'High' THEN 2
                        WHEN N'Medium' THEN 3
                        ELSE 4
                    END,
                    ProductID
                OFFSET @Skip ROWS
                FETCH NEXT @Take ROWS ONLY;
                """, connection);

            command.Parameters.AddWithValue("@Skip", skip);
            command.Parameters.AddWithValue("@Take", take);
            command.Parameters.AddWithValue("@SearchValue", string.IsNullOrWhiteSpace(searchValue) ? DBNull.Value : searchValue);

            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                totalCount = Convert.ToInt32(reader["TotalCount"]);
            }

            await reader.NextResultAsync();

            while (await reader.ReadAsync())
            {
                rows.Add(new AnomalyRow
                {
                    AnomalyKey = Convert.ToString(reader["AnomalyKey"]) ?? "",
                    ProductID = Convert.ToInt32(reader["ProductID"]),
                    Barcode = Convert.ToString(reader["Barcode"]) ?? "",
                    ProductName = Convert.ToString(reader["ProductName"]) ?? "",
                    CategoryName = Convert.ToString(reader["CategoryName"]) ?? "",
                    SupplierName = Convert.ToString(reader["SupplierName"]) ?? "",
                    AnomalyType = Convert.ToString(reader["AnomalyType"]) ?? "",
                    Severity = Convert.ToString(reader["Severity"]) ?? "",
                    Description = Convert.ToString(reader["Description"]) ?? "",
                    StockQty = Convert.ToInt32(reader["StockQty"]),
                    MinStockQty = Convert.ToInt32(reader["MinStockQty"]),
                    SalePrice = Convert.ToDecimal(reader["SalePrice"]),
                    CostPrice = Convert.ToDecimal(reader["CostPrice"])
                });
            }

            return Json(new
            {
                data = rows,
                totalCount
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                message = ex.Message
            });
        }
    }

    private static async Task LoadOptions(SqlConnection connection, ProductPagedViewModel model)
    {
        await using var categoryCommand = new SqlCommand("""
            SELECT CategoryID, CategoryName
            FROM dbo.Categories
            ORDER BY CategoryName
            """, connection);

        await using var categoryReader = await categoryCommand.ExecuteReaderAsync();

        while (await categoryReader.ReadAsync())
        {
            model.Categories.Add(new OptionItem
            {
                Id = Convert.ToInt32(categoryReader["CategoryID"]),
                Name = Convert.ToString(categoryReader["CategoryName"]) ?? ""
            });
        }

        await categoryReader.CloseAsync();

        await using var supplierCommand = new SqlCommand("""
            SELECT SupplierID, SupplierName
            FROM dbo.Suppliers
            ORDER BY SupplierName
            """, connection);

        await using var supplierReader = await supplierCommand.ExecuteReaderAsync();

        while (await supplierReader.ReadAsync())
        {
            model.Suppliers.Add(new OptionItem
            {
                Id = Convert.ToInt32(supplierReader["SupplierID"]),
                Name = Convert.ToString(supplierReader["SupplierName"]) ?? ""
            });
        }
    }

    private static async Task LoadDashboard(SqlConnection connection, ProductPagedViewModel model)
    {
        await using var command = new SqlCommand("""
            SELECT
                COUNT(*) AS TotalRows,
                ISNULL(SUM(StockQty), 0) AS TotalStockQty,
                ISNULL(SUM(StockQty * SalePrice), 0) AS TotalStockValue
            FROM dbo.Products
            WHERE Status = N'Active'
            """, connection);

        await using var reader = await command.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            model.TotalRows = Convert.ToInt32(reader["TotalRows"]);
            model.TotalStockQty = Convert.ToInt32(reader["TotalStockQty"]);
            model.TotalStockValue = Convert.ToDecimal(reader["TotalStockValue"]);
        }
    }

    private static string GetString(Dictionary<string, JsonElement> values, string name, string defaultValue)
    {
        if (!values.TryGetValue(name, out var value)) return defaultValue;
        if (value.ValueKind == JsonValueKind.Null) return defaultValue;
        return value.ToString();
    }

    private static int GetInt(Dictionary<string, JsonElement> values, string name, int defaultValue)
    {
        if (!values.TryGetValue(name, out var value)) return defaultValue;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var result)) return result;
        if (int.TryParse(value.ToString(), out result)) return result;
        return defaultValue;
    }

    private static decimal GetDecimal(Dictionary<string, JsonElement> values, string name, decimal defaultValue)
    {
        if (!values.TryGetValue(name, out var value)) return defaultValue;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var result)) return result;
        if (decimal.TryParse(value.ToString(), out result)) return result;
        return defaultValue;
    }
}

public class GridUpdateRequest
{
    public int Key { get; set; }
    public Dictionary<string, JsonElement> Values { get; set; } = new();
}

public class GridDeleteRequest
{
    public int ProductID { get; set; }
}

public class AnomalyRow
{
    public string AnomalyKey { get; set; } = "";
    public int ProductID { get; set; }
    public string Barcode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string SupplierName { get; set; } = "";
    public string AnomalyType { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Description { get; set; } = "";
    public int StockQty { get; set; }
    public int MinStockQty { get; set; }
    public decimal SalePrice { get; set; }
    public decimal CostPrice { get; set; }
}




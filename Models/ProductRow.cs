namespace BaraaNootsWeb.Models;

public class ProductRow
{
    public int ProductID { get; set; }
    public string Barcode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int CategoryID { get; set; }
    public string CategoryName { get; set; } = "";
    public int SupplierID { get; set; }
    public string SupplierName { get; set; } = "";
    public decimal SalePrice { get; set; }
    public decimal CostPrice { get; set; }
    public int StockQty { get; set; }
    public int MinStockQty { get; set; }
    public string Status { get; set; } = "";
}

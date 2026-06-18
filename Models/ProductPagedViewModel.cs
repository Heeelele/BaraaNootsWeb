namespace BaraaNootsWeb.Models;

public class ProductPagedViewModel
{
    public List<ProductRow> Products { get; set; } = new();
    public List<OptionItem> Categories { get; set; } = new();
    public List<OptionItem> Suppliers { get; set; } = new();

    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalRows { get; set; }
    public int TotalPages { get; set; }

    public string? Keyword { get; set; }
    public int? CategoryID { get; set; }
    public int? SupplierID { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool OnlyLowStock { get; set; }

    public int TotalStockQty { get; set; }
    public decimal TotalStockValue { get; set; }
}

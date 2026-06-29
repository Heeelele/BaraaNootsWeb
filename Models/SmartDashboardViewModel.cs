namespace BaraaNootsWeb.Models
{
    public class SmartDashboardViewModel
    {
        public SmartSummary Summary { get; set; } = new();
        public List<ReorderSuggestion> Suggestions { get; set; } = new();
        public List<RiskDistributionItem> RiskDistribution { get; set; } = new();
        public List<PriceIssueItem> PriceIssues { get; set; } = new();
    }

    public class SmartSummary
    {
        public int TotalProducts { get; set; }
        public long TotalStockQty { get; set; }
        public decimal TotalStockValue { get; set; }
        public int LowStockCount { get; set; }
        public int CriticalStockCount { get; set; }
        public int PriceIssueCount { get; set; }
        public int DuplicateBarcodeCount { get; set; }
    }

    public class ReorderSuggestion
    {
        public int ProductID { get; set; }
        public string Barcode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public string CategoryName { get; set; } = "";
        public string SupplierName { get; set; } = "";
        public int StockQty { get; set; }
        public int MinStockQty { get; set; }
        public int SuggestedOrderQty { get; set; }
        public string RiskLevel { get; set; } = "";
        public decimal SalePrice { get; set; }
        public decimal CostPrice { get; set; }
        public decimal ProfitMargin { get; set; }
    }

    public class RiskDistributionItem
    {
        public string RiskLevel { get; set; } = "";
        public int CountItems { get; set; }
    }

    public class PriceIssueItem
    {
        public int ProductID { get; set; }
        public string Barcode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public decimal CostPrice { get; set; }
        public decimal SalePrice { get; set; }
        public decimal MarginLoss { get; set; }
    }
}

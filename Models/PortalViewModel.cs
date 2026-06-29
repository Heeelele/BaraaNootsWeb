using System.Collections.Generic;

namespace BaraaNootsWeb.Models
{
    public class PortalViewModel
    {
        public string Username { get; set; } = "";
        public string RoleName { get; set; } = "";
        public string? ErrorMessage { get; set; }

        public PortalSummary Summary { get; set; } = new();
        public List<PortalProductPreview> Products { get; set; } = new();
        public List<PortalSmartAlert> SmartAlerts { get; set; } = new();
    }

    public class PortalSummary
    {
        public int TotalProducts { get; set; }
        public long TotalStockQty { get; set; }
        public decimal TotalStockValue { get; set; }
        public int LowStockCount { get; set; }
        public int CriticalCount { get; set; }
        public int PriceIssueCount { get; set; }
    }

    public class PortalProductPreview
    {
        public int ProductID { get; set; }
        public string Barcode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public string CategoryName { get; set; } = "";
        public string SupplierName { get; set; } = "";
        public decimal SalePrice { get; set; }
        public int StockQty { get; set; }
        public string RiskLevel { get; set; } = "";
    }

    public class PortalSmartAlert
    {
        public string ProductName { get; set; } = "";
        public string SupplierName { get; set; } = "";
        public int StockQty { get; set; }
        public int MinStockQty { get; set; }
        public int SuggestedOrderQty { get; set; }
        public string Reason { get; set; } = "";
    }
}

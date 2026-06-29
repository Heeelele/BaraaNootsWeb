namespace BaraaNootsWeb.Models
{
    public class FixAnomalyRequest
    {
        public int ProductID { get; set; }
        public string AnomalyType { get; set; } = "";

        public decimal? NewSalePrice { get; set; }
        public int? AddStockQty { get; set; }
    }
}

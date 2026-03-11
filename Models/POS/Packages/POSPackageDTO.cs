namespace teltripAPI.Models.POS.Packages
{
    public class POSPackageDTO
    {
        public int Id { get; set; }
        public string PrepaidPackageTemplateId { get; set; }
        public string PrepaidPackageTemplateName { get; set; }
        public decimal Cost { get; set; }
        public long DataByte { get; set; }
        public int PeriodDays { get; set; }
        public bool Deleted { get; set; } = false;
        public decimal AdjustedValue { get; set; } = 1M;
        public decimal? reseller_discount_percent { get; set; }
    }
}

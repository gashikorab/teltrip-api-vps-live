namespace teltripAPI.Models.POS.Requests
{
    public class PackageAdjustedValue
    {
        public string PackageId { get; set; }
        public decimal AdjustedValue { get; set; }

        public decimal? ResellerDiscountPercent {get; set;} //adjust price/cost with percentage
    }
}

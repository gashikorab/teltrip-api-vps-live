namespace teltripAPI.Models.POS.Reseller
{
    public class SimAssignPackageRequest
    {
        public string Iccid { get; set; }
        public int PackageId { get; set; }
        public decimal cost { get; set; }

        // 🔥 REQUIRED for topup email
        public string Email { get; set; }

        // Optional email branding: "teltrip" | "generik" (case-insensitive). null => teltrip
        public string? EmailBrand { get; set; }
    }
}

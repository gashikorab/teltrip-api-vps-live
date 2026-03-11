namespace teltripAPI.Models.POS.Reseller
{
    public class ESimAssignPackage
    {
        public int PackageId { get;set; }
        public string? Email {  get; set; }
        public string? CustomerEmail { get; set; }
        public string DeliveryMode { get; set; } = "AUTO";
        public string? PhoneNumber { get; set; }
        //public int? SubscriberId { get; set; }
        public string iccid { get; set; } = string.Empty;
        public decimal cost { get;set;}
    }
}

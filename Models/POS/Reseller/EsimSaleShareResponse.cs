namespace teltripAPI.Models.POS.Reseller
{
    public class EsimSaleShareResponse
    {
        public int SaleId { get; set; }
        public string DeliveryStatus { get; set; } = "PENDING";
        public string? DeliveredVia { get; set; }
        public long? PackageId { get; set; }
        public string? Iccid { get; set; }
        public int? SubscriberId { get; set; }
        public string? PackageName { get; set; }
        public string? ActivationCode { get; set; }
        public string? SmdpServer { get; set; }
        public string? QrCodeValue { get; set; }
        public string? CloudLink { get; set; }
        public string? AccessCode { get; set; }
        public string? CustomerEmail { get; set; }
    }
}

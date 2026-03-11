using teltripAPI.Models.Order;

namespace teltripAPI.Models.POS.Reseller
{
    public class EsimSendEmailRequest
    {
        public string? ToEmail { get; set; }
        public string? Email { get; set; }
        public string? CustomerEmail { get; set; }
        public string? UserEmail { get; set; }

        public string? EmailType { get; set; }
        public string? EmailTemplate { get; set; }
        public string? Type { get; set; }
        public string? Template { get; set; }

        public string? Provider { get; set; }
        public string? EmailBrand { get; set; }
        public string? Brand { get; set; }

        public AffectPackageResponse.AffectResult? EsimDetails { get; set; }
        public AffectPackageResponse.AffectResult? Esim { get; set; }

        public int? SubscriberId { get; set; }
        public string? Iccid { get; set; }
        public string? Imsi { get; set; }
        public string? ActivationCode { get; set; }
        public string? SmdpServer { get; set; }
        public string? UrlQrCode { get; set; }
        public string? QrCodeUrl { get; set; }
        public string? QrCodeValue { get; set; }

        public string? PackageName { get; set; }
        public string? DataAdded { get; set; }
        public string? ExpiryDate { get; set; }
    }
}

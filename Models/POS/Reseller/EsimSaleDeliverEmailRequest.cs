namespace teltripAPI.Models.POS.Reseller
{
    public class EsimSaleDeliverEmailRequest
    {
        public string ToEmail { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string? Subject { get; set; }
        public string? Message { get; set; }
        public bool IncludePdf { get; set; }
        public bool IncludeUrl { get; set; }
    }
}

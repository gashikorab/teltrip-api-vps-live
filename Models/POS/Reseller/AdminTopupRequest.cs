namespace teltripAPI.Models.POS.Reseller
{
    public class AdminTopupRequest
    {
        public int ResellerId { get; set; }
        public decimal Amount { get; set; }
        public string? Note { get; set; }
        public string? Method { get; set; } = "manual";
        public string? Reference { get; set; }
    }
}

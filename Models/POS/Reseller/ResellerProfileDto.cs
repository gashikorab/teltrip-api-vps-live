namespace teltripAPI.Models.POS.Reseller
{
    public class ResellerProfileDto
    {
        public int ResellerId { get; set; }
        public string? BusinessName { get; set; }
        public string? RegistrationNumber { get; set; }
        public string? VatNumber { get; set; }
        public string? Country { get; set; }
        public string? City { get; set; }
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Website { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;

namespace teltripAPI.Models.POS.User
{
    public class RegisterOrUpdateUserRequest
    {
        public int? UserId { get; set; }
        public string FirstName { get; set; } = string.Empty;

        public string LastName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string Username { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        public int? ResellerId { get; set; }

        public bool IsAdmin { get; set; } = false;
        public bool IsEsimReseller { get; set; } = true;

        public int? StockAccountId { get; set; }
        public int? SalesAccountId { get; set; }
        public decimal? Balance { get; set; }
    }
}

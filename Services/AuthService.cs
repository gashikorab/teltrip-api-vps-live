using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using teltripAPI.Models.POS.User;
using teltripAPI.Repository.POS;

namespace teltripAPI.Services
{
    public class AuthService
    {
        private readonly UserRepository _userRepository;
        private readonly IConfiguration _configuration;

        public AuthService(UserRepository userRepository, IConfiguration configuration)
        {
            _userRepository = userRepository;
            _configuration = configuration;
        }

        public async Task<User?> ValidateUserAsync(string username, string password)
        {
            var user = await _userRepository.GetByUsernameAsync(username);
            if (user == null || string.IsNullOrEmpty(user.Password))
                return null;

            try
            {
                bool isPasswordValid = BCrypt.Net.BCrypt.Verify(password, user.Password);
                return isPasswordValid ? user : null;
            }
            catch (Exception)
            {
                // If there's an issue with the password verification, return null
                return null;
            }
        }

        public string GenerateJwtToken(User user)
        {
            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT key is not configured")));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

            var userId = user.UserId ?? 0;
            if (userId == 0)
                throw new InvalidOperationException("UserId is missing for JWT generation");

            var isReseller = !user.IsAdmin;
            if (isReseller && !user.ResellerId.HasValue)
                throw new InvalidOperationException("ResellerId is missing for reseller JWT generation");

            var resellerIdValue = user.ResellerId ?? 0;

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim("userId", userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim("firstName", user.FirstName),
                new Claim("lastName", user.LastName),
                new Claim("email", user.Email),
                new Claim("isAdmin", user.IsAdmin.ToString()),
                new Claim("resellerId", resellerIdValue.ToString()),
                new Claim("stockAccountId", user.StockAccountId?.ToString() ?? string.Empty),
                new Claim("salesAccountId", user.SalesAccountId?.ToString() ?? string.Empty),
                new Claim("isEsimReseller", user.IsEsimReseller.ToString()),
                new Claim("showPrices", user.ShowPrices.ToString()),
                new Claim("role", user.IsAdmin ? "Admin" : "Seller"),
                new Claim(ClaimTypes.Role, user.IsAdmin ? "Admin" : "Reseller")
            };

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: DateTime.Now.AddHours(24),
                signingCredentials: credentials
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public string HashPassword(string password)
        {
            return BCrypt.Net.BCrypt.HashPassword(password);
        }
    }
}

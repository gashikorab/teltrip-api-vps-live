using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using teltripAPI.Models.POS.User;
using teltripAPI.Repository.POS;
using teltripAPI.Services;
using static teltripAPI.Models.ResellerAccount.ResellerAccountResponse;

namespace teltripAPI.Controllers.POS
{
    [Route("api/[controller]")]
    [ApiController]
    public class UserController : ControllerBase
    {
        private readonly UserRepository _userRepository;
        private readonly POSPackageRepository _packageRepository;
        private readonly AuthService _authService;

        public UserController(
            UserRepository userRepository,
            AuthService authService,
            POSPackageRepository packageRepository)
        {
            _userRepository = userRepository;
            _authService = authService;
            _packageRepository = packageRepository;
        }

        // =========================
        // LOGIN
        // =========================
        [HttpPost("login")]
        public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
        {
            try
            {
                var user = await _authService.ValidateUserAsync(request.Username, request.Password);

                if (user == null)
                {
                    return Unauthorized(new AuthResponse
                    {
                        Success = false,
                        Message = "Invalid username or password"
                    });
                }

                var token = _authService.GenerateJwtToken(user);

                return Ok(new AuthResponse
                {
                    Success = true,
                    Message = "Authentication successful",
                    Token = token,
                    User = new User
                    {
                        UserId = user.UserId,
                        FirstName = user.FirstName,
                        LastName = user.LastName,
                        Username = user.Username,
                        Email = user.Email,
                        ResellerId = user.ResellerId,
                        IsAdmin = user.IsAdmin,
                        ForcePasswordChange = user.ForcePasswordChange,
                    }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // =========================
        // REGISTER / UPDATE
        // =========================
        [HttpPost("register")]
        public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterOrUpdateUserRequest request)
        {
            try
            {
                string hashedPassword = string.Empty;

                if (!string.IsNullOrEmpty(request.Password))
                {
                    hashedPassword = _authService.HashPassword(request.Password);
                }

                var newUser = new User
                {
                    UserId = request.UserId,
                    FirstName = request.FirstName,
                    LastName = request.LastName,
                    Username = request.Username,
                    Password = hashedPassword,
                    Email = request.Email,
                    ResellerId = request.ResellerId,
                    IsAdmin = request.IsAdmin,
                    StockAccountId = request.StockAccountId,
                    SalesAccountId = request.SalesAccountId,
                    Balance = request.Balance,
                    IsEsimReseller = request.IsEsimReseller
                };

                if (newUser.UserId != null && newUser.UserId != 0)
                {
                    await _userRepository.UpdateUserAsync(newUser);
                    return Ok();
                }
                else
                {
                    var userId = await _userRepository.CreateUserAsync(newUser);
                    newUser.UserId = userId;

                    var token = _authService.GenerateJwtToken(newUser);

                    return Ok(new AuthResponse
                    {
                        Success = true,
                        Message = "Registration successful",
                        Token = token,
                        User = new User
                        {
                            UserId = newUser.UserId,
                            FirstName = newUser.FirstName,
                            LastName = newUser.LastName,
                            Username = newUser.Username,
                            Email = newUser.Email,
                            ResellerId = newUser.ResellerId,
                            IsAdmin = newUser.IsAdmin
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // =========================
        // CURRENT USER
        // =========================
        [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
        [HttpGet("me")]
        public async Task<ActionResult<User>> GetCurrentUser()
        {
            var username = User.Identity?.Name;
            if (string.IsNullOrEmpty(username))
            {
                return Unauthorized(new { message = "Not authenticated" });
            }

            var user = await _userRepository.GetByUsernameAsync(username);
            if (user == null)
            {
                return NotFound(new { message = "User not found" });
            }

            user.Password = string.Empty;
            return Ok(user);
        }

        // =========================
// =========================
// CHANGE PASSWORD (FINAL)
// =========================
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[HttpPost("change-password")]
public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
{
    if (request == null)
        return BadRequest(new { message = "Invalid request" });

    if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
        string.IsNullOrWhiteSpace(request.NewPassword) ||
        string.IsNullOrWhiteSpace(request.ConfirmNewPassword))
        return BadRequest(new { message = "All password fields are required" });

    if (request.NewPassword != request.ConfirmNewPassword)
        return BadRequest(new { message = "Passwords do not match" });

    if (request.NewPassword.Length < 8)
        return BadRequest(new { message = "New password must be at least 8 characters" });

    // ✅ SAME AUTH LOGIC AS /me
    var username = User.Identity?.Name;
    if (string.IsNullOrEmpty(username))
        return Unauthorized(new { message = "Not authenticated" });

    var user = await _userRepository.GetByUsernameAsync(username);
    if (user == null || !user.UserId.HasValue || user.UserId.Value <= 0)
        return Unauthorized(new { message = "Not authenticated" });

    var userId = user.UserId.Value;

    var currentHash = await _userRepository.GetPasswordHashByUserIdAsync(userId);
    if (string.IsNullOrWhiteSpace(currentHash))
        return Unauthorized(new { message = "Not authenticated" });

    if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, currentHash))
        return BadRequest(new { message = "Current password is incorrect" });

    var newHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
    await _userRepository.UpdatePasswordHashByUserIdAsync(userId, newHash);
    await _userRepository.SetForcePasswordChangeAsync(userId, false);


    return Ok(new { success = true });
}



        

        // =========================
        // ADMIN / HELPERS
        // =========================
        [HttpGet("getResellers")]
        public async Task<ActionResult<IEnumerable<User>>> GetResellers()
        {
            var resellers = await _userRepository.GetResellers();
            if (resellers == null || !resellers.Any())
            {
                return NotFound(new { message = "No resellers found" });
            }

            return Ok(resellers);
        }

        [HttpGet("getAccounts")]
        public async Task<ActionResult<IEnumerable<Account>>> GetAccounts()
        {
            var accounts = await _userRepository.GetAccounts();
            if (accounts == null || !accounts.Any())
            {
                return NotFound(new { message = "No accounts found" });
            }

            return Ok(accounts);
        }
    }
}

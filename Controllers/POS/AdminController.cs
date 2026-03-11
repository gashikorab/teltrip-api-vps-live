using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using teltripAPI.Repository.POS;

namespace teltripAPI.Controllers.POS
{
    [Route("api/pos/[controller]")]
    [ApiController]
    [Authorize]
    public class AdminController : ControllerBase
    {
        private readonly ResellerRepository _resellerRepository;
        private readonly UserRepository _userRepository;

        public AdminController(
            ResellerRepository resellerRepository,
            UserRepository userRepository
        )
        {
            _resellerRepository = resellerRepository;
            _userRepository = userRepository;
        }

        public class ResellerTopupRequest
        {
            public int ResellerId { get; set; }
            public decimal Amount { get; set; }
            public string? Method { get; set; }
            public string? Reference { get; set; }
            public string? Note { get; set; }
        }

        // ✅ NEW DTO
        public class ResetResellerPasswordRequest
        {
            public int ResellerId { get; set; }   // resellers.id
            public string NewPassword { get; set; } = "";
        }

        private bool IsAdmin()
        {
            return string.Equals(User.FindFirst("role")?.Value, "Admin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(User.FindFirst("isAdmin")?.Value, "True", StringComparison.OrdinalIgnoreCase);
        }


        // =========================================================
// ✅ GET RESELLERS LIST (admin)
// GET /api/pos/Admin/resellers
// Returns: [{ id, name, balance, email }]
// =========================================================
[HttpGet("resellers")]
public async Task<IActionResult> GetResellers()
{
    try
    {
        if (!IsAdmin()) return Forbid();

        var list = await _resellerRepository.GetResellersForAdminAsync();
        return Ok(list);
    }
    catch (Exception ex)
    {
        return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
    }
}


        // =========================================================
        // ✅ GET RESELLER BALANCE (admin)
        // GET /api/pos/Admin/balance?resellerId=123
        // =========================================================
        [HttpGet("balance")]
        public async Task<IActionResult> GetResellerBalance([FromQuery] int resellerId)
        {
            try
            {
                if (!IsAdmin()) return Forbid();
                if (resellerId <= 0) return BadRequest("resellerId is required.");

                var balance = await _resellerRepository.GetResellerBalance(resellerId);
                return Ok(balance); // plain number (decimal)
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ ADD / REMOVE FUNDS (admin)
        // POST /api/pos/Admin/topup
        // Amount > 0 => add funds
        // Amount < 0 => remove funds
        // =========================================================
        [HttpPost("topup")]
        public async Task<IActionResult> Topup([FromBody] ResellerTopupRequest request)
        {
            try
            {
                if (!IsAdmin()) return Forbid();

                if (request == null) return BadRequest("Invalid request.");
                if (request.ResellerId <= 0) return BadRequest("ResellerId is required.");
                if (request.Amount == 0) return BadRequest("Amount cannot be 0.");

                // ✅ Prevent going below 0
                var currentBalance = await _resellerRepository.GetResellerBalance(request.ResellerId);
                if (currentBalance + request.Amount < 0)
                    return BadRequest("Cannot remove funds: reseller balance would go below 0.");

                var userIdRaw = User.FindFirst("userId")?.Value;
                int createdByUserId = int.TryParse(userIdRaw, out var uid) ? uid : 0;

                // fallback for Admin tokens that don’t carry userId
                if (createdByUserId == 0)
                    createdByUserId = 1; // admin user id

                Console.WriteLine($"✅ FUNDS request resellerId={request.ResellerId} amount={request.Amount} createdByUserIdRaw='{userIdRaw}' parsed={createdByUserId}");

                await _resellerRepository.TopupResellerAsync(
                    resellerId: request.ResellerId,
                    amount: request.Amount, // ✅ can be negative
                    method: request.Method,
                    reference: request.Reference,
                    note: request.Note,
                    createdByUserId: createdByUserId
                );

                var action = request.Amount > 0 ? "added" : "removed";
                return Ok(new { message = $"Funds {action} and balance updated." });
            }
            catch (Exception ex)
            {
                Console.WriteLine("🔥 FUNDS EXCEPTION:");
                Console.WriteLine(ex.ToString());

                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }
                // =========================================================
        // ✅ FORCE RESET RESELLER PASSWORD (admin)
        // POST /api/pos/Admin/resellers/reset-password
        // =========================================================
        [HttpPost("resellers/reset-password")]
        public async Task<IActionResult> ResetResellerPassword([FromBody] ResetResellerPasswordRequest request)
        {
            try
            {
                if (!IsAdmin()) return Forbid();

                if (request == null)
                    return BadRequest("Invalid request.");

                if (request.ResellerId <= 0)
                    return BadRequest("ResellerId is required.");

                if (string.IsNullOrWhiteSpace(request.NewPassword))
                    return BadRequest("NewPassword is required.");

                if (request.NewPassword.Length < 8)
                    return BadRequest("New password must be at least 8 characters.");

                // 1️⃣ find users.id via resellers table
                var userId = await _resellerRepository.GetUserIdByResellerIdAsync(request.ResellerId);
                if (userId <= 0)
                    return NotFound(new { message = "Reseller not found" });

                // 2️⃣ hash password (same logic as login/change-password)
                var newHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);

                // 3️⃣ update users.password
                var updated = await _userRepository.UpdatePasswordHashByUserIdAsync(userId, newHash);
if (!updated)
    return NotFound(new { message = "User not found" });

// ✅ force reseller to change it after login
await _userRepository.SetForcePasswordChangeAsync(userId, true);

return Ok(new { success = true });}

            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message });
            }
        }


        // =========================================================
        // ✅ GET TOPUP HISTORY (admin)
        // GET /api/pos/Admin/topups?resellerId=&from=&to=&limit=&offset=
        // =========================================================
        [HttpGet("topups")]
        public async Task<IActionResult> GetTopups(
            [FromQuery] int? resellerId,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] int limit = 100,
            [FromQuery] int offset = 0)
        {
            try
            {
                if (!IsAdmin()) return Forbid();

                Console.WriteLine($"✅ GET TOPUPS resellerId={resellerId} from={from} to={to} limit={limit} offset={offset}");

                var list = await _resellerRepository.GetResellerTopupsAsync(
                    resellerId: resellerId,
                    from: from,
                    to: to,
                    limit: limit,
                    offset: offset
                );

                return Ok(list);
            }
            catch (Exception ex)
            {
                Console.WriteLine("🔥 GET TOPUPS EXCEPTION:");
                Console.WriteLine(ex.ToString());

                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ GET SALES HISTORY (admin)
        // GET /api/pos/Admin/sales?resellerId=1&from=&to=&limit=&offset=
        // =========================================================
        [HttpGet("sales")]
        public async Task<IActionResult> GetSales(
            [FromQuery] int resellerId,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] int limit = 100,
            [FromQuery] int offset = 0)
        {
            try
            {
                if (!IsAdmin()) return Forbid();

                if (resellerId <= 0)
                    return BadRequest("resellerId is required.");

                Console.WriteLine($"✅ GET SALES resellerId={resellerId} from={from} to={to} limit={limit} offset={offset}");

                var list = await _resellerRepository.GetResellerSalesAsync(
                    resellerId: resellerId,
                    from: from,
                    to: to,
                    limit: limit,
                    offset: offset
                );

                return Ok(list);
            }
            catch (Exception ex)
            {
                Console.WriteLine("🔥 GET SALES EXCEPTION:");
                Console.WriteLine(ex.ToString());

                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }
    }
}

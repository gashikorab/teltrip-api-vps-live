using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using teltripAPI.Repository.POS;

namespace teltripAPI.Controllers.POS
{
    [ApiController]
    [Route("api/pos/notifications")]
    [Authorize]
    public class NotificationsController : ControllerBase
    {
        private readonly NotificationRepository _repo;

        public NotificationsController(NotificationRepository repo)
        {
            _repo = repo;
        }

        private int? GetUserId()
        {
            var sub = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(sub, out var id) ? id : null;
        }

        // GET /api/pos/notifications/has-new
        [HttpGet("has-new")]
        public async Task<IActionResult> HasNew()
        {
            var userId = GetUserId();
            if (userId == null)
                return Unauthorized(new { success = false, message = "Invalid token user id" });

            var hasNew = await _repo.HasNewNotifications(userId.Value);
            return Ok(new { success = true, hasNew });
        }

        // GET /api/pos/notifications?limit=50
        [HttpGet]
        public async Task<IActionResult> List([FromQuery] int limit = 50)
        {
            if (limit < 1) limit = 1;
            if (limit > 200) limit = 200;

            var items = await _repo.GetLatest(limit);
            return Ok(new { success = true, items });
        }

        // POST /api/pos/notifications/seen
        [HttpPost("seen")]
        public async Task<IActionResult> Seen()
        {
            var userId = GetUserId();
            if (userId == null)
                return Unauthorized(new { success = false, message = "Invalid token user id" });

            await _repo.MarkSeen(userId.Value);
            return Ok(new { success = true });
        }
    }
}

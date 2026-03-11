using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using teltripAPI.Repository.POS;

namespace teltripAPI.Controllers.Admin
{
    [ApiController]
    [Route("api/admin/notifications")]
    [Authorize]
    public class NotificationsAdminController : ControllerBase
    {
        private readonly NotificationRepository _repo;

        public NotificationsAdminController(NotificationRepository repo)
        {
            _repo = repo;
        }

        private bool IsAdmin()
        {
            var isAdmin = User.FindFirst("isAdmin")?.Value;
            return string.Equals(isAdmin, "true", System.StringComparison.OrdinalIgnoreCase);
        }

        public class CreateNotificationRequest
        {
            public string Title { get; set; } = "";
            public string Body { get; set; } = "";
            public string Type { get; set; } = "info";
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateNotificationRequest req)
        {
            if (!IsAdmin())
                return Forbid();

            if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Body))
                return BadRequest(new { success = false, message = "Title and body are required" });

            var id = await _repo.Create(req.Title.Trim(), req.Body.Trim(),
                string.IsNullOrWhiteSpace(req.Type) ? "info" : req.Type.Trim());

            return Ok(new { success = true, id });
        }
    }
}

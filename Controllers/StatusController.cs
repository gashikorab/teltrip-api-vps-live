using Microsoft.AspNetCore.Mvc;
using Serilog;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class StatusController : ControllerBase
    {
        [HttpGet]
        public IActionResult GetStatus()
        {
            Log.Information("Checking status ...");
            return Ok("true");
        }

        [HttpGet("version")]
        public IActionResult PostStatus()
        {
            Log.Information("Checking version ...");
            return Ok("0.12");
        }

    }
}

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using teltripAPI.Models.Mail;
using teltripAPI.Models.Order;
using teltripAPI.Services;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]/[action]")]
    public class MailController : ControllerBase
    {
        private readonly IMailService _emailService;

        public MailController(IMailService emailService)
        {
            _emailService = emailService;
        }

        [HttpPost]
        public async Task<IActionResult> SendTestEmail([FromQuery] string to)
        {
            await _emailService.SendEmailAsync(to, "Test", "<h3>Test 1234 test</h3>");
            return Ok("Email sent!");
        }
        [HttpPost]
        public async Task<IActionResult> SendWelcomeEmail(WelcomeUser user)
        {
            var dummyEsimDetails = new AffectPackageResponse.AffectResult
            {
                subscriberId = 12345,
                iccid = "8901234567890123456",
                imsi = "310260123456789",
                activationCode = "ACT123456789",
                urlQrCode = "LPA:1$teltrip.com$ABCDEFGH12345678",
                smdpServer = "smdp.teltrip.com"
            };

            await _emailService.SendWelcomeEmailAsync(user.Email, dummyEsimDetails);
            return Ok("Email sent!");
        }

        [HttpPost]
        public async Task<IActionResult> SendQrAndThankYouEmail(string email)
        {
            var dummyEsimDetails = new AffectPackageResponse.AffectResult
            {
                subscriberId = 12345,
                iccid = "8901234567890123456",
                imsi = "310260123456789",
                activationCode = "ACT123456789",
                urlQrCode = "LPA:1$teltrip.com$ABCDEFGH12345678",
                smdpServer = "smdp.teltrip.com"
            };

            await _emailService.SendQrCodeAndThankYouEmailAsync(email, dummyEsimDetails);
            return Ok("Email sent!");
        }

    }
}

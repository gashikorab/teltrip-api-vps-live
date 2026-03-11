using Dapper;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using System.Data;
using System.Text.Json.Serialization;
using teltripAPI.Services;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ResellerLeadsController : ControllerBase
    {
        private readonly IDbConnection _db;
        private readonly IMailService _mailService;

        public ResellerLeadsController(IDbConnection db, IMailService mailService)
        {
            _db = db;
            _mailService = mailService;
        }

        public class CreateResellerLeadRequest
        {
            [JsonPropertyName("firstName")]
            public string FirstName { get; set; } = "";
            [JsonPropertyName("lastName")]
            public string LastName { get; set; } = "";
            [JsonPropertyName("email")]
            public string Email { get; set; } = "";
            [JsonPropertyName("phone")]
            public string? Phone { get; set; }
            [JsonPropertyName("country")]
            public string? Country { get; set; }
            [JsonPropertyName("companyName")]
            public string? CompanyName { get; set; }
            [JsonPropertyName("message")]
            public string? Message { get; set; }
            [JsonPropertyName("source")]
            public string? Source { get; set; }
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateResellerLeadRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.FirstName) ||
                string.IsNullOrWhiteSpace(req.LastName) ||
                string.IsNullOrWhiteSpace(req.Email))
            {
                Log.Warning(
                    "Reseller lead payload missing required fields. ContentType: {ContentType}. HasFirstName: {HasFirstName}. HasLastName: {HasLastName}. HasEmail: {HasEmail}.",
                    Request.ContentType,
                    !string.IsNullOrWhiteSpace(req.FirstName),
                    !string.IsNullOrWhiteSpace(req.LastName),
                    !string.IsNullOrWhiteSpace(req.Email)
                );

                return BadRequest(new { success = false, message = "firstName, lastName, email are required" });
            }

            const string sql = @"
INSERT INTO reseller_leads
(first_name, last_name, email, phone, country, company_name, message, source)
VALUES
(@FirstName, @LastName, @Email, @Phone, @Country, @CompanyName, @Message, @Source)
RETURNING id;
";

            long id;
            try
            {
                id = await _db.ExecuteScalarAsync<long>(sql, new
                {
                    FirstName = req.FirstName.Trim(),
                    LastName = req.LastName.Trim(),
                    Email = req.Email.Trim(),
                    Phone = req.Phone,
                    Country = req.Country,
                    CompanyName = req.CompanyName,
                    Message = req.Message,
                    Source = req.Source
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to insert reseller lead.");
                throw;
            }

            try
            {
                await _mailService.SendB2BLeadAutoReplyAsync(req.Email, req.FirstName);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "B2B auto-reply failed for {LeadEmail}", req.Email);
            }

            return Ok(new { success = true, id });
        }

        // ✅ ADMIN LIST ENDPOINT
        [HttpGet]
        public async Task<IActionResult> List(
            [FromQuery] string? status = null,
            [FromQuery] int limit = 100,
            [FromQuery] int offset = 0)
        {
            if (limit <= 0) limit = 100;
            if (limit > 500) limit = 500;
            if (offset < 0) offset = 0;

            const string sql = @"
SELECT
  id,
  first_name,
  last_name,
  email,
  phone,
  country,
  company_name,
  message,
  source,
  status,
  created_at
FROM reseller_leads
WHERE (@status IS NULL OR status = @status)
ORDER BY created_at DESC, id DESC
LIMIT @limit OFFSET @offset;
";

            var rows = await _db.QueryAsync(sql, new { status, limit, offset });
            return Ok(rows);
        }
    }
}

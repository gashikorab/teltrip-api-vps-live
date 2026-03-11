using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/upay-orders")]
    public class UPayOrdersController : ControllerBase
    {
        [HttpPost("create")]
        public async Task<IActionResult> Create()
        {
            using var reader = new StreamReader(Request.Body);
            var rawBody = await reader.ReadToEndAsync();

            using var doc = System.Text.Json.JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            var resellerId = root.GetProperty("resellerId").GetInt64();
            var packageId = root.GetProperty("packageId").GetInt64();
            var packageTemplateId = root.GetProperty("packageTemplateId").GetInt64();
            var customerName = root.GetProperty("customerName").GetString() ?? "";
            var customerEmail = root.GetProperty("customerEmail").GetString() ?? "";
            var customerPhone = root.TryGetProperty("customerPhone", out var phoneProp)
                ? phoneProp.GetString() ?? ""
                : "";
            var amount = root.GetProperty("amount").GetDecimal();

            var localOrderId = $"UPAY-{DateTime.UtcNow:yyyyMMddHHmmssfff}";

            using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Username=teltrip;Password=Teltrip123..??;Database=korabteltrip_staging;");
            await conn.OpenAsync();

            var sql = @"
                INSERT INTO upay_orders
                (
                    reseller_id,
                    package_id,
                    package_template_id,
                    customer_name,
                    customer_email,
                    customer_phone,
                    local_order_id,
                    amount
                )
                VALUES
                (
                    @reseller_id,
                    @package_id,
                    @package_template_id,
                    @customer_name,
                    @customer_email,
                    @customer_phone,
                    @local_order_id,
                    @amount
                );";

            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("reseller_id", resellerId);
            cmd.Parameters.AddWithValue("package_id", packageId);
            cmd.Parameters.AddWithValue("package_template_id", packageTemplateId);
            cmd.Parameters.AddWithValue("customer_name", customerName);
            cmd.Parameters.AddWithValue("customer_email", customerEmail);
            cmd.Parameters.AddWithValue("customer_phone", customerPhone);
            cmd.Parameters.AddWithValue("local_order_id", localOrderId);
            cmd.Parameters.AddWithValue("amount", amount);

            await cmd.ExecuteNonQueryAsync();

            return Ok(new
            {
                success = true,
                localOrderId = localOrderId
            });
        }
    }
}

using Microsoft.AspNetCore.Mvc;
using Npgsql;
using System.Text.Json;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/upay")]
    public class UPayController : ControllerBase
    {
        [HttpPost("validate")]
        public async Task<IActionResult> ValidateOrder()
        {
            using var reader = new StreamReader(Request.Body);
            var rawBody = await reader.ReadToEndAsync();

            using var doc = JsonDocument.Parse(rawBody);

            if (!doc.RootElement.TryGetProperty("orderId", out var orderIdProp))
                return BadRequest(new { valid = false });

            var orderId = orderIdProp.GetString();

            if (string.IsNullOrWhiteSpace(orderId))
                return BadRequest(new { valid = false });

            using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Username=teltrip;Password=Teltrip123..??;Database=korabteltrip_staging;");
            await conn.OpenAsync();

            var sql = "SELECT COUNT(*) FROM upay_orders WHERE local_order_id = @orderId";

            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("orderId", orderId);

            var count = (long)(await cmd.ExecuteScalarAsync() ?? 0);

            if (count > 0)
                return Ok(new { valid = true });

            return Ok(new { valid = false });
        }


        [HttpPost("token")]
        public async Task<IActionResult> GetToken()
        {
            try
            {
                using var http = new HttpClient();

                var payload = new
                {
                    clientId = "2L4NXTPMjT",
                    clientSecret = "u/1HXHPuIOiDhG7Kk+Bo1JUI2G70LjvrVmdDCUGbu2PZgZnNhs"
                };

                var json = JsonSerializer.Serialize(payload);

                using var request = new HttpRequestMessage(HttpMethod.Post, "https://merchant.upay.al/token/api/auth/login");
                request.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

                using var response = await http.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();

                response.EnsureSuccessStatusCode();

                using var doc = JsonDocument.Parse(body);
                var token = doc.RootElement.GetProperty("data").GetProperty("token").GetString();

                if (string.IsNullOrWhiteSpace(token))
                    return BadRequest(new { success = false, message = "UPay token missing" });

                return Ok(new { success = true, token });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }


        [HttpPost("create-cash-order")]
        public async Task<IActionResult> CreateCashOrder()
        {
            try
            {
                using var reader = new StreamReader(Request.Body);
                var rawBody = await reader.ReadToEndAsync();

                using var requestDoc = JsonDocument.Parse(rawBody);
                var root = requestDoc.RootElement;

                var orderId = root.GetProperty("orderId").GetString();

                if (string.IsNullOrWhiteSpace(orderId))
                    return BadRequest(new { success = false, message = "orderId is required" });

                using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Username=teltrip;Password=Teltrip123..??;Database=korabteltrip_staging;");
                await conn.OpenAsync();

                string customerEmail = "";
                string customerName = "";
                decimal amount = 0;

                var sql = @"SELECT customer_email, customer_name, amount
                            FROM upay_orders
                            WHERE local_order_id = @orderId
                            LIMIT 1";

                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("orderId", orderId);

                    using var dbReader = await cmd.ExecuteReaderAsync();

                    if (!await dbReader.ReadAsync())
                        return NotFound(new { success = false, message = "Order not found" });

                    customerEmail = dbReader.GetString(0);
                    customerName = dbReader.GetString(1);
                    amount = dbReader.GetDecimal(2);
                }

                using var http = new HttpClient();

                // STEP 1 - GET TOKEN
                var loginPayload = new
                {
                    clientId = "2L4NXTPMjT",
                    clientSecret = "u/1HXHPuIOiDhG7Kk+Bo1JUI2G70LjvrVmdDCUGbu2PZgZnNhs"
                };

                var loginJson = JsonSerializer.Serialize(loginPayload);

                using var loginRequest = new HttpRequestMessage(HttpMethod.Post, "https://merchant.upay.al/token/api/auth/login");
                loginRequest.Content = new StringContent(loginJson, System.Text.Encoding.UTF8, "application/json");

                using var loginResponse = await http.SendAsync(loginRequest);
                var loginBody = await loginResponse.Content.ReadAsStringAsync();

                loginResponse.EnsureSuccessStatusCode();

                using var loginDoc = JsonDocument.Parse(loginBody);
                var token = loginDoc.RootElement.GetProperty("data").GetProperty("token").GetString();

                if (string.IsNullOrWhiteSpace(token))
                    return BadRequest(new { success = false, message = "UPay token missing" });

                // STEP 2 - CREATE CASH ORDER
                var cashPayload = new
                {
                    MerchantName = "NETLYNK CO LLC",
                    MerchantID = 363,
                    Code = "632321250",
                    MerchantNipt = "812290758",
                    Expire = "20",
                    Amount = amount,
                    Description = $"Teltrip eSIM - {customerName}",
                    Email = customerEmail,
                    OrderID = orderId,
                    CashType = 1
                };

                var cashJson = JsonSerializer.Serialize(cashPayload);

                using var cashRequest = new HttpRequestMessage(HttpMethod.Post, "https://merchant.upay.al/pay/cashorderapi");
                cashRequest.Headers.Add("Authorization", token);
                cashRequest.Content = new StringContent(cashJson, System.Text.Encoding.UTF8, "application/json");

		                using var cashResponse = await http.SendAsync(cashRequest);
                var cashBody = await cashResponse.Content.ReadAsStringAsync();

                string? kodUpay = null;
                string? expireAt = null;
                string? resultMessage = null;
                bool result = false;

                using (var cashDoc = JsonDocument.Parse(cashBody))
                {
                    var cashRoot = cashDoc.RootElement;

                    if (cashRoot.TryGetProperty("KodUpay", out var kodProp) && kodProp.ValueKind != JsonValueKind.Null)
                        kodUpay = kodProp.GetString();

                    if (cashRoot.TryGetProperty("Expire", out var expireProp) && expireProp.ValueKind != JsonValueKind.Null)
                        expireAt = expireProp.GetString();

                    if (cashRoot.TryGetProperty("Result", out var resultProp) &&
                        (resultProp.ValueKind == JsonValueKind.True || resultProp.ValueKind == JsonValueKind.False))
                        result = resultProp.GetBoolean();

                    if (cashRoot.TryGetProperty("ResultMessage", out var msgProp) && msgProp.ValueKind != JsonValueKind.Null)
                        resultMessage = msgProp.GetString();
                }

                return Ok(new
                {
                    success = cashResponse.IsSuccessStatusCode && result,
                    transactionCode = kodUpay,
                    expireAt = expireAt,
                    resultMessage = resultMessage,
                    raw = cashBody
                });

            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
    }
}

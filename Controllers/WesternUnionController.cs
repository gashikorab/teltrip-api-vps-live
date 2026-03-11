using Microsoft.AspNetCore.Mvc;
using Serilog;
using System.Text;
using System.Text.Json;
using Npgsql;
using teltripAPI.Services;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class WesternUnionController : ControllerBase
    {
        private readonly EsimService _esimService;

        public WesternUnionController(EsimService esimService)
        {
            _esimService = esimService;
        }

        [HttpPost("callback")]
        public async Task<IActionResult> Callback()
        {
            using var reader = new StreamReader(Request.Body, Encoding.UTF8);
            var rawBody = await reader.ReadToEndAsync();

            Log.Information("UPay callback received. Raw body: {RawBody}", rawBody);

            try
            {
                using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Username=teltrip;Password=Teltrip123..??;Database=korabteltrip_staging;");
                await conn.OpenAsync();

                string? status = null;
                string? orderId = null;
                string? transactionCode = null;

                using (var doc = JsonDocument.Parse(rawBody))
                {
                    var root = doc.RootElement;

                    if (root.TryGetProperty("Status", out var statusProp) && statusProp.ValueKind != JsonValueKind.Null)
                        status = statusProp.GetString();

                    if (root.TryGetProperty("OrderID", out var orderIdProp) && orderIdProp.ValueKind != JsonValueKind.Null)
                        orderId = orderIdProp.GetString();

                    if (root.TryGetProperty("TransactionCode", out var txProp) && txProp.ValueKind != JsonValueKind.Null)
                        transactionCode = txProp.GetString();
                }

                if (string.IsNullOrWhiteSpace(orderId))
                {
                    Log.Warning("UPay callback missing OrderID. Raw body: {RawBody}", rawBody);
                    return Ok(new { received = true });
                }

                var saveSql = @"
                    UPDATE upay_orders
                    SET callback_raw_body = @body
                    WHERE local_order_id = @orderId";

                using (var saveCmd = new NpgsqlCommand(saveSql, conn))
                {
                    saveCmd.Parameters.AddWithValue("body", rawBody);
                    saveCmd.Parameters.AddWithValue("orderId", orderId);
                    await saveCmd.ExecuteNonQueryAsync();
                }

                if (!string.Equals(status, "PAID", StringComparison.OrdinalIgnoreCase))
                {
                    Log.Information(
                        "UPay callback received but status is not PAID. orderId={OrderId}, status={Status}, transactionCode={TransactionCode}",
                        orderId, status, transactionCode
                    );

                    return Ok(new { received = true });
                }

                var getOrderSql = @"
                    SELECT package_template_id, customer_email, payment_status, delivery_status
                    FROM upay_orders
                    WHERE local_order_id = @orderId
                    LIMIT 1";

                int templatePackedId = 0;
                string subscriberEmail = "";
                string paymentStatus = "";
                string deliveryStatus = "";

                using (var getCmd = new NpgsqlCommand(getOrderSql, conn))
                {
                    getCmd.Parameters.AddWithValue("orderId", orderId);

                    using var dbReader = await getCmd.ExecuteReaderAsync();

                    if (!await dbReader.ReadAsync())
                    {
                        Log.Warning("UPay callback order not found. orderId={OrderId}", orderId);
                        return Ok(new { received = true });
                    }

                    templatePackedId = dbReader.GetInt32(0);
                    subscriberEmail = dbReader.GetString(1);
                    paymentStatus = dbReader.GetString(2);
                    deliveryStatus = dbReader.GetString(3);
                }

                if (string.Equals(deliveryStatus, "SENT", StringComparison.OrdinalIgnoreCase))
                {
                    Log.Information("UPay callback ignored because order already delivered. orderId={OrderId}", orderId);
                    return Ok(new { received = true });
                }

                var paidSql = @"
                    UPDATE upay_orders
                    SET payment_status = 'PAID',
                        verified_at = now()
                    WHERE local_order_id = @orderId";

                using (var paidCmd = new NpgsqlCommand(paidSql, conn))
                {
                    paidCmd.Parameters.AddWithValue("orderId", orderId);
                    await paidCmd.ExecuteNonQueryAsync();
                }

                Log.Information(
                    "UPay payment marked as PAID for orderId={OrderId}, transactionCode={TransactionCode}",
                    orderId, transactionCode
                );

                var result = await _esimService.AssignPackageToSubscriberAsync(
                    templatePackedId,
                    subscriberEmail,
                    "",
                    null
                );

                var deliveredSql = @"
                    UPDATE upay_orders
                    SET delivery_status = 'SENT',
                        delivered_at = now()
                    WHERE local_order_id = @orderId";

                using (var deliveredCmd = new NpgsqlCommand(deliveredSql, conn))
                {
                    deliveredCmd.Parameters.AddWithValue("orderId", orderId);
                    await deliveredCmd.ExecuteNonQueryAsync();
                }

                Log.Information("eSIM delivered successfully for orderId={OrderId}", orderId);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error processing UPay callback");
            }

            return Ok(new { received = true });
        }
    }
}

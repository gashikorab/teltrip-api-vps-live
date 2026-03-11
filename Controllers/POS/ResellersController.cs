using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QRCoder;
using System.Net.Mail;
using teltripAPI.Models.Order;
using teltripAPI.Models.POS.Reseller;
using teltripAPI.Repository.POS;
using System.Security.Claims;
using teltripAPI.Services;
using Npgsql;

namespace teltripAPI.Controllers.POS
{
    [Route("api/pos/[controller]")]
    [ApiController]
    [Authorize]
    public class ResellersController : ControllerBase
    {
        private readonly ResellerRepository repository;
        private readonly IMailService _mailService;

        public ResellersController(ResellerRepository repository, IMailService mailService)
        {
            this.repository = repository;
            _mailService = mailService;
        }

        private async Task<int> GetResellerIdFromTokenAsync()
        {
            var raw = User.FindFirst("resellerId")?.Value ?? "0";
            if (int.TryParse(raw, out var rid) && rid > 0)
                return rid;

            // Fallback for older tokens without resellerId: use userId/sub to resolve resellerId from DB
            var userIdRaw = User.FindFirst("userId")?.Value
                ?? User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
                ?? "0";

            if (int.TryParse(userIdRaw, out var userId) && userId > 0)
            {
                var resellerIdFromDb = await repository.GetResellerIdByUserIdAsync(userId);
                return resellerIdFromDb ?? 0;
            }

            return 0;
        }

        private int GetStockAccountIdFromToken()
        {
            var raw = User.FindFirst("stockAccountId")?.Value ?? "0";
            return int.TryParse(raw, out var id) ? id : 0;
        }

        private int GetSalesAccountIdFromToken()
        {
            var raw = User.FindFirst("salesAccountId")?.Value ?? "0";
            return int.TryParse(raw, out var id) ? id : 0;
        }

        [HttpGet("getStockSalesSims")]
        public async Task<IActionResult> GetStockSalesSims()
        {
            try
            {
                int stockAccountId = GetStockAccountIdFromToken();
                int salesAccountId = GetSalesAccountIdFromToken();

                var data = await repository.GetStockAndSalesAccount(stockAccountId, salesAccountId);
                return Ok(data);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("esim/assingPackage")]
        [HttpPost("esim/assignPackage")]
        public async Task<IActionResult> EsimAssignPackage([FromBody] ESimAssignPackage request)
        {
            try
            {
                int stockAccountId = GetStockAccountIdFromToken();
                int salesAccountId = GetSalesAccountIdFromToken();
                int resellerId = await GetResellerIdFromTokenAsync();

                if (stockAccountId == 0)
                    return StatusCode(500, "Stock account is invalid, please log out and log in again to refresh user token");

                if (salesAccountId == 0)
                    return StatusCode(500, "Sales account is invalid, please log out and log in again to refresh user token");

                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var data = await repository.AssingESimPackageToSubscriber(request, stockAccountId, salesAccountId, resellerId);
                return Ok(data);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("sim/assignPackage")]
        public async Task<IActionResult> SimAssignPackage([FromBody] SimAssignPackageRequest request)
        {
            try
            {
                int stockAccountId = GetStockAccountIdFromToken();
                int salesAccountId = GetSalesAccountIdFromToken();
                int resellerId = await GetResellerIdFromTokenAsync();

                if (stockAccountId == 0)
                    return StatusCode(500, "Stock account is invalid, please log out and log in again to refresh user token");

                if (salesAccountId == 0)
                    return StatusCode(500, "Sales account is invalid, please log out and log in again to refresh user token");

                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var data = await repository.AssignSimPackageToSubscriber(request, stockAccountId, salesAccountId, resellerId);
                return Ok(data);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpGet("esim/sales/{saleId}/share")]
        public async Task<IActionResult> GetEsimSaleShare(int saleId)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                return Ok(share);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpGet("esim/sales/{saleId}/qr.png")]
        public async Task<IActionResult> GetEsimSaleQrPng(int saleId)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                if (string.IsNullOrWhiteSpace(share.QrCodeValue))
                    return BadRequest(new { message = "QR code value not available for this sale" });

                var pngBytes = GenerateQrPngBytes(share.QrCodeValue);
                return File(pngBytes, "image/png");
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("esim/sendEmail")]
        public async Task<IActionResult> SendEsimEmail([FromBody] EsimSendEmailRequest request)
        {
            try
            {
                var toEmail = ResolveEmail(request);
                if (string.IsNullOrWhiteSpace(toEmail))
                    return BadRequest(new { message = "email is required" });

                toEmail = toEmail.Trim();

                if (!IsValidEmail(toEmail))
                    return BadRequest(new { message = "email is invalid" });

                var emailType = NormalizeEmailType(
                    request.EmailType ?? request.EmailTemplate ?? request.Type ?? request.Template);

                if (string.IsNullOrWhiteSpace(emailType))
                    return BadRequest(new { message = "emailType must be WELCOME, QR, or TOPUP" });

                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var esimDetails = BuildEsimDetails(request);

                if (emailType != "TOPUP" && string.IsNullOrWhiteSpace(esimDetails.urlQrCode))
                    return BadRequest(new { message = "qrCode is required for WELCOME or QR emails" });

                var emailBrand = ResolveEmailBrand(request) ?? "teltrip";

                if (emailType == "WELCOME")
                {
                    await _mailService.SendWelcomeEmailAsync(toEmail, esimDetails, emailBrand);
                }
                else if (emailType == "QR")
                {
                    await _mailService.SendQrCodeAndThankYouEmailAsync(toEmail, esimDetails, emailBrand);
                }
                else
                {
                    await _mailService.SendTopupConfirmationEmailAsync(
                        toEmail,
                        esimDetails,
                        NormalizeOptional(request.PackageName),
                        NormalizeOptional(request.DataAdded),
                        NormalizeOptional(request.ExpiryDate));
                }

                return Ok(new
                {
                    success = true,
                    emailType,
                    toEmail
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("esim/sales/{saleId}/deliver/email")]
        public async Task<IActionResult> DeliverEsimSaleByEmail(
            int saleId,
            [FromBody] EsimSaleDeliverEmailRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.ToEmail))
                    return BadRequest(new { message = "toEmail is required" });

                var toEmail = request.ToEmail.Trim();

                if (!IsValidEmail(toEmail))
                    return BadRequest(new { message = "toEmail is invalid" });

                if (string.IsNullOrWhiteSpace(request.Provider))
                    return BadRequest(new { message = "provider is required" });

                var provider = request.Provider.Trim().ToUpperInvariant();
                if (provider != "TELTRIP" && provider != "GENERIC")
                    return BadRequest(new { message = "provider must be TELTRIP or GENERIC" });

                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                if (request.IncludePdf)
                    return StatusCode(501, "PDF delivery not implemented");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                if (share.SubscriberId == null || share.SubscriberId == 0)
                    return StatusCode(500, new { message = "Subscriber id missing for this sale" });

                var deliveredVia = provider == "TELTRIP" ? "TELTRIP_EMAIL" : "GENERIC_EMAIL";
                var emailBrand = provider == "GENERIC" ? "generik" : "teltrip";

                await _mailService.SendEsimDeliveryEmailAsync(
                    toEmail,
                    share,
                    request.Subject,
                    request.Message,
                    request.IncludeUrl,
                    emailBrand);

                var updated = await repository.UpdateSubscriberContactInfoAsync(share.SubscriberId.Value, toEmail);
                if (!updated)
                    return StatusCode(500, new { message = "Failed to update subscriber email in OCS" });

                var saved = await repository.UpdateSaleDeliveryAsync(
                    saleId,
                    resellerId,
                    "DELIVERED",
                    deliveredVia,
                    DateTimeOffset.UtcNow,
                    null,
                    toEmail);

                if (!saved)
                    return StatusCode(500, new { message = "Failed to update sale delivery status" });

                return Ok(new
                {
                    success = true,
                    saleId,
                    deliveryStatus = "DELIVERED",
                    deliveredVia
                });
            }
            catch (InvalidOperationException ex)
            {
                return StatusCode(500, new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("esim/sales/{saleId}/deliver/manual")]
        public async Task<IActionResult> DeliverEsimSaleManual(
            int saleId,
            [FromBody] EsimSaleDeliverManualRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.Method))
                    return BadRequest(new { message = "method is required" });

                var method = request.Method.Trim().ToUpperInvariant();
                if (method != "PRINT" && method != "WHATSAPP" && method != "MANUAL" && method != "OTHER")
                    return BadRequest(new { message = "method must be PRINT, WHATSAPP, MANUAL, or OTHER" });

                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                DateTimeOffset? whatsappSharedAt =
    method == "WHATSAPP" ? DateTimeOffset.UtcNow : (DateTimeOffset?)null;


                var saved = await repository.UpdateSaleDeliveryAsync(
                    saleId,
                    resellerId,
                    "DELIVERED",
                    method,
                    null,
                    whatsappSharedAt);

                if (!saved)
                    return StatusCode(500, new { message = "Failed to update sale delivery status" });

                return Ok(new
                {
                    success = true,
                    saleId,
                    deliveryStatus = "DELIVERED",
                    deliveredVia = method
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpPost("esim/sales/{saleId}/deliver/whatsapp")]
        public async Task<IActionResult> DeliverEsimSaleByWhatsapp(
            int saleId,
            [FromBody] EsimSaleDeliverWhatsAppRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.PhoneNumber))
                    return BadRequest(new { message = "phoneNumber is required" });

                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                var text = BuildWhatsAppText(share, request.IncludeUrl);
                var waLink = "https://wa.me/?text=" + Uri.EscapeDataString(text);

                await repository.UpdateSaleDeliveryAsync(
                    saleId,
                    resellerId,
                    "DELIVERED",
                    "WHATSAPP",
                    null,
                    DateTimeOffset.UtcNow);

                return Ok(new
                {
                    text,
                    waLink
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpGet("esim/sales/{saleId}/pdf")]
        public async Task<IActionResult> GetEsimSalePdf(int saleId)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var share = await repository.GetResellerSaleShareAsync(saleId, resellerId);
                if (share == null)
                    return NotFound(new { message = "Sale not found" });

                return StatusCode(501, "PDF delivery not implemented");
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        private static string BuildWhatsAppText(EsimSaleShareResponse share, bool includeUrl)
        {
            var lines = new List<string>
            {
                "Your eSIM details:",
                $"ICCID: {share.Iccid ?? "-"}",
                $"Activation Code: {share.ActivationCode ?? "-"}",
                $"SMDP Server: {share.SmdpServer ?? "-"}"
            };

            if (includeUrl && !string.IsNullOrWhiteSpace(share.QrCodeValue))
                lines.Add($"QR: {share.QrCodeValue}");

            return string.Join("\n", lines);
        }

        private static string? ResolveEmail(EsimSendEmailRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.ToEmail))
                return request.ToEmail;
            if (!string.IsNullOrWhiteSpace(request.Email))
                return request.Email;
            if (!string.IsNullOrWhiteSpace(request.CustomerEmail))
                return request.CustomerEmail;
            if (!string.IsNullOrWhiteSpace(request.UserEmail))
                return request.UserEmail;

            return null;
        }

        private static string? ResolveEmailBrand(EsimSendEmailRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.EmailBrand))
                return request.EmailBrand;
            if (!string.IsNullOrWhiteSpace(request.Provider))
                return request.Provider;
            if (!string.IsNullOrWhiteSpace(request.Brand))
                return request.Brand;

            return null;
        }

        private static string? NormalizeEmailType(string? rawType)
        {
            if (string.IsNullOrWhiteSpace(rawType))
                return null;

            var normalized = new string(rawType
                .Where(char.IsLetterOrDigit)
                .ToArray())
                .ToUpperInvariant();

            return normalized switch
            {
                "WELCOME" or "WELCOMEEMAIL" or "WELCOMEUSER" => "WELCOME",
                "QR" or "QRCODE" or "QRCODETHANKYOU" or "THANKYOU" => "QR",
                "TOPUP" or "TOPUPCONFIRMATION" or "TOPUPCONFIRMATIONEMAIL" => "TOPUP",
                _ => null
            };
        }

        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static AffectPackageResponse.AffectResult BuildEsimDetails(EsimSendEmailRequest request)
        {
            var source = request.EsimDetails ?? request.Esim;

            var activationCode = FirstNonEmpty(source?.activationCode, request.ActivationCode);
            var smdpServer = FirstNonEmpty(source?.smdpServer, request.SmdpServer);

            var qrCode = FirstNonEmpty(
                source?.urlQrCode,
                request.UrlQrCode,
                request.QrCodeUrl,
                request.QrCodeValue);

            if (string.IsNullOrWhiteSpace(qrCode)
                && !string.IsNullOrWhiteSpace(activationCode)
                && !string.IsNullOrWhiteSpace(smdpServer))
            {
                qrCode = $"LPA:1${smdpServer}${activationCode}";
            }

            return new AffectPackageResponse.AffectResult
            {
                subscriberId = source?.subscriberId ?? request.SubscriberId ?? 0,
                iccid = FirstNonEmpty(source?.iccid, request.Iccid),
                imsi = FirstNonEmpty(source?.imsi, request.Imsi),
                activationCode = activationCode,
                urlQrCode = qrCode,
                smdpServer = smdpServer
            };
        }

        private static string FirstNonEmpty(params string?[] values)
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }

            return string.Empty;
        }

        private static bool IsValidEmail(string email)
        {
            try
            {
                _ = new MailAddress(email);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static byte[] GenerateQrPngBytes(string qrValue)
        {
            var generator = new QRCodeGenerator();
            var data = generator.CreateQrCode(qrValue, QRCodeGenerator.ECCLevel.Q);
            var pngQrCode = new PngByteQRCode(data);
            return pngQrCode.GetGraphic(20);
        }

        [HttpGet("moveIMSItoStockAccount")]
        public async Task<IActionResult> MoveIMSItoStockAccount([FromQuery] string iccid)
        {
            try
            {
                int stockAccountId = GetStockAccountIdFromToken();

                if (stockAccountId == 0)
                    return StatusCode(500, "Stock account is invalid, please log out and log in again to refresh user token");

                await repository.TransferSubscriberAsync(iccid, stockAccountId);
                return Ok();
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        [HttpGet("getBalance")]
        public async Task<IActionResult> GetBalance()
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var balance = await repository.GetResellerBalance(resellerId);
                return Ok(balance);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ GET TOPUP HISTORY (reseller sees ONLY his own resellerId)
        // GET /api/pos/Resellers/topups?from=&to=&limit=&offset=
        // =========================================================
        [HttpGet("topups")]
        public async Task<IActionResult> GetMyTopups(
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] int limit = 100,
            [FromQuery] int offset = 0)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var list = await repository.GetResellerTopupsAsync(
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
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ GET SALES HISTORY (reseller sees ONLY his own resellerId)
        // GET /api/pos/Resellers/sales?from=&to=&limit=&offset=
        // =========================================================
        [HttpGet("sales")]
        public async Task<IActionResult> GetMySales(
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] int limit = 100,
            [FromQuery] int offset = 0)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var list = await repository.GetResellerSalesAsync(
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
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ GET UPAY ORDERS (reseller sees ONLY his own resellerId)
        // GET /api/pos/Resellers/upay-orders?limit=&offset=
        // =========================================================
        [HttpGet("upay-orders")]
        public async Task<IActionResult> GetUpayOrders(
            [FromQuery] int limit = 50,
            [FromQuery] int offset = 0)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                await using var conn = new NpgsqlConnection("Host=127.0.0.1;Port=5432;Username=teltrip;Password=Teltrip123..??;Database=korabteltrip_staging;");
                await conn.OpenAsync();

                var sql = @"
                    SELECT
                        id,
                        local_order_id,
                        customer_email,
                        amount,
                        payment_status,
                        delivery_status,
                        created_at
                    FROM upay_orders
                    WHERE reseller_id = @resellerId
                    ORDER BY created_at DESC
                    LIMIT @limit OFFSET @offset";

                var rows = new List<object>();

                await using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("resellerId", resellerId);
                cmd.Parameters.AddWithValue("limit", limit);
                cmd.Parameters.AddWithValue("offset", offset);

                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    rows.Add(new
                    {
                        id = reader.GetInt32(0),
                        local_order_id = reader.GetString(1),
                        customer_email = reader.IsDBNull(2) ? "" : reader.GetString(2),
                        amount = reader.GetDecimal(3),
                        payment_status = reader.GetString(4),
                        delivery_status = reader.GetString(5),
                        created_at = reader.GetDateTime(6)
                    });
                }

                return Ok(rows);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ MY CLIENTS (reseller only, from JWT)
        // GET /api/pos/Resellers/myclients?limit=20&offset=0
        // Returns required columns only
        // =========================================================
        [HttpGet("myclients")]
        public async Task<IActionResult> GetMyClients(
            [FromQuery] int limit = 20,
            [FromQuery] int offset = 0)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var list = await repository.GetMyClientsAsync(
                    resellerId: resellerId,
                    limit: limit,
                    offset: offset
                );

                return Ok(list);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

                // =========================================================
        // ✅ GET RESELLER PROFILE (reseller edits his own business info)
        // GET /api/pos/Resellers/profile
        // =========================================================
        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile()
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                var profile = await repository.GetResellerProfileAsync(resellerId);

                return Ok(profile ?? new ResellerProfileDto { ResellerId = resellerId });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

        // =========================================================
        // ✅ UPSERT RESELLER PROFILE (create or update)
        // PUT /api/pos/Resellers/profile
        // =========================================================
        [HttpPut("profile")]
        public async Task<IActionResult> UpsertProfile([FromBody] UpsertResellerProfileRequest req)
        {
            try
            {
                int resellerId = await GetResellerIdFromTokenAsync();
                if (resellerId == 0)
                    return StatusCode(500, "Reseller id is invalid, please log out and log in again to refresh user token");

                await repository.UpsertResellerProfileAsync(resellerId, req);
                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = ex.Message, type = ex.GetType().FullName });
            }
        }

    }
}

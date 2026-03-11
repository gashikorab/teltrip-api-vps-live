using Microsoft.Extensions.Options;
using System.Net.Mail;
using System.Net;
using teltripAPI.Models.Order;
using teltripAPI.Models.POS.Reseller;
using QRCoder;
using System.Net.Mime;

namespace teltripAPI.Services
{
    public class MailService : IMailService
    {
        private const string TeltripBrand = "teltrip";
        private const string GenerikBrand = "generik";
        private const string GenerikDefaultSubject = "Your eSIM – QR Code & Setup Info";

        private readonly TeltripSmtpSettings _teltripSmtpSettings;
        private readonly GenerikSmtpSettings _generikSmtpSettings;
        private readonly B2BSmtpSettings _b2bSmtpSettings;

        public MailService(
            IOptions<TeltripSmtpSettings> teltripSmtpSettings,
            IOptions<GenerikSmtpSettings> generikSmtpSettings,
            IOptions<B2BSmtpSettings> b2bSmtpSettings)
        {
            _teltripSmtpSettings = teltripSmtpSettings.Value;
            _generikSmtpSettings = generikSmtpSettings.Value;
            _b2bSmtpSettings = b2bSmtpSettings.Value;
        }

        public async Task SendB2BLeadAutoReplyAsync(string leadEmail, string? firstName)
        {
            var safeName = string.IsNullOrWhiteSpace(firstName)
                ? "there"
                : WebUtility.HtmlEncode(firstName.Trim());

            var htmlBody = $@"<html>
  <body style=""font-family:Arial, sans-serif; color:#111; line-height:1.5;"">
    <div style=""max-width:600px;margin:0 auto;"">
      <div style=""margin-bottom:16px;"">
        <img src=""cid:B2BLogo"" alt=""Teltrip"" style=""max-width:160px;height:auto;"" />
      </div>
      <p>Hi {safeName},</p>
      <p>Thank you for contacting Teltrip. Our business team will reach out shortly. &mdash; Teltrip B2B Team</p>
    </div>
  </body>
</html>";

            var logoAttachment = EmailTemplateLoader.LoadLogoAttachment();
            logoAttachment.ContentId = "B2BLogo";
            logoAttachment.ContentDisposition.Inline = true;
            logoAttachment.ContentDisposition.DispositionType = DispositionTypeNames.Inline;

            await SendEmailAsyncWithB2BSettingsAsync(
                leadEmail,
                "Thanks for contacting Teltrip",
                htmlBody,
                isHtml: true,
                attachments: new[] { logoAttachment });
        }

        public async Task SendWelcomeEmailAsync(
            string userEmail,
            AffectPackageResponse.AffectResult esimDetails,
            string emailBrand = TeltripBrand)
        {
            string tempQrFilePath = null;
            var normalizedBrand = NormalizeEmailBrand(emailBrand);

            try
            {
                var templateName = normalizedBrand == GenerikBrand ? "WelcomeUser_Generik" : "WelcomeUser";
                var template = EmailTemplateLoader.LoadTemplate(templateName);

                tempQrFilePath = GenerateTemporaryQrCodeImage(esimDetails.urlQrCode);

                var activationCode = esimDetails.activationCode ?? string.Empty;
                var smdpServer = esimDetails.smdpServer ?? string.Empty;
                var (iosLink, androidLink, lpaString) = BuildInstallLinks(esimDetails, activationCode, smdpServer);

                var qrCodeUrl = !string.IsNullOrWhiteSpace(lpaString)
                    ? lpaString
                    : esimDetails.urlQrCode ?? string.Empty;

                var htmlBody = EmailTemplateLoader.PopulateTemplate(template, new Dictionary<string, string>
                {
                    { "UserEmail", userEmail },
                    { "ICCID", esimDetails.iccid ?? string.Empty },
                    { "IMSI", esimDetails.imsi ?? string.Empty },
                    { "ActivationCode", activationCode },
                    { "ACTIVATION_CODE", activationCode },
                    { "SMDPServer", smdpServer },
                    { "SmdpServer", smdpServer },
                    { "SMDP", smdpServer },
                    { "QrCodeImageName", "QrCodeImage" },
                    { "QrCodeUrl", qrCodeUrl },
                    { "IosInstallLink", iosLink },
                    { "AndroidInstallLink", androidLink },
                    { "LpaString", lpaString },
                    { "LPA", lpaString },
                    { "APPLE_INSTALL_LINK", iosLink },
                    { "ANDROID_INSTALL_LINK", androidLink }
                });

                var qrAttachment = new Attachment(tempQrFilePath);
                qrAttachment.ContentId = "QrCodeImage";
                qrAttachment.ContentDisposition.Inline = true;
                qrAttachment.ContentDisposition.DispositionType = DispositionTypeNames.Inline;
                qrAttachment.ContentType.MediaType = MediaTypeNames.Image.Png;

                var attachments = BuildTeltripInlineAttachments(normalizedBrand, qrAttachment);

                var subject = normalizedBrand == GenerikBrand
                    ? GenerikDefaultSubject
                    : "Welcome to TelTrip – Activate Your eSIM";

                await SendEmailAsync(
                    userEmail,
                    subject,
                    htmlBody,
                    isHtml: true,
                    attachments: attachments,
                    emailBrand: normalizedBrand);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send welcome email: {ex.Message}");
                throw;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempQrFilePath) && File.Exists(tempQrFilePath))
                    File.Delete(tempQrFilePath);
            }
        }

        public async Task SendQrCodeAndThankYouEmailAsync(
            string userEmail,
            AffectPackageResponse.AffectResult esimDetails,
            string emailBrand = TeltripBrand)
        {
            string tempQrFilePath = null;
            var normalizedBrand = NormalizeEmailBrand(emailBrand);

            try
            {
                var templateName = normalizedBrand == GenerikBrand ? "QrCodeThankYou_Generik" : "QrCodeThankYou";
                var template = EmailTemplateLoader.LoadTemplate(templateName);

                tempQrFilePath = GenerateTemporaryQrCodeImage(esimDetails.urlQrCode);

                var activationCode = esimDetails.activationCode ?? string.Empty;
                var smdpServer = esimDetails.smdpServer ?? string.Empty;
                var (iosLink, androidLink, lpaString) = BuildInstallLinks(esimDetails, activationCode, smdpServer);

                var qrCodeUrl = !string.IsNullOrWhiteSpace(lpaString)
                    ? lpaString
                    : esimDetails.urlQrCode ?? string.Empty;

                var htmlBody = EmailTemplateLoader.PopulateTemplate(template, new Dictionary<string, string>
                {
                    { "UserEmail", userEmail },
                    { "ICCID", esimDetails.iccid ?? string.Empty },
                    { "IMSI", esimDetails.imsi ?? string.Empty },
                    { "ActivationCode", activationCode },
                    { "ACTIVATION_CODE", activationCode },
                    { "SMDPServer", smdpServer },
                    { "SmdpServer", smdpServer },
                    { "SMDP", smdpServer },
                    { "QrCodeImageName", "QrCodeImage" },
                    { "QrCodeUrl", qrCodeUrl },
                    { "IosInstallLink", iosLink },
                    { "AndroidInstallLink", androidLink },
                    { "LpaString", lpaString },
                    { "LPA", lpaString },
                    { "APPLE_INSTALL_LINK", iosLink },
                    { "ANDROID_INSTALL_LINK", androidLink }
                });

                var qrAttachment = new Attachment(tempQrFilePath);
                qrAttachment.ContentId = "QrCodeImage";
                qrAttachment.ContentDisposition.Inline = true;
                qrAttachment.ContentDisposition.DispositionType = DispositionTypeNames.Inline;
                qrAttachment.ContentType.MediaType = MediaTypeNames.Image.Png;

                var attachments = BuildTeltripInlineAttachments(normalizedBrand, qrAttachment);

                var subject = normalizedBrand == GenerikBrand
                    ? GenerikDefaultSubject
                    : "Your Teltrip eSIM – QR Code & Setup Info";

                await SendEmailAsync(
                    userEmail,
                    subject,
                    htmlBody,
                    isHtml: true,
                    attachments: attachments,
                    emailBrand: normalizedBrand);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send QR code and thank you email: {ex}");
                throw;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempQrFilePath) && File.Exists(tempQrFilePath))
                    File.Delete(tempQrFilePath);
            }
        }

        public async Task SendTopupConfirmationEmailAsync(
            string userEmail,
            AffectPackageResponse.AffectResult esimDetails,
            string? packageName = null,
            string? dataAdded = null,
            string? expiryDate = null)
        {
            try
            {
                var template = EmailTemplateLoader.LoadTemplate("TopupConfirmation");

                var htmlBody = EmailTemplateLoader.PopulateTemplate(template, new Dictionary<string, string>
                {
                    { "ICCID", string.IsNullOrWhiteSpace(esimDetails.iccid) ? "-" : esimDetails.iccid },
                    { "PackageName", string.IsNullOrWhiteSpace(packageName) ? "-" : packageName },
                    { "DataAdded", string.IsNullOrWhiteSpace(dataAdded) ? "-" : dataAdded },
                    { "ExpiryDate", string.IsNullOrWhiteSpace(expiryDate) ? "-" : expiryDate }
                });

                await SendEmailAsync(
                    userEmail,
                    "Top-up confirmation",
                    htmlBody,
                    isHtml: true,
                    attachments: null);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send top-up confirmation email: {ex.Message}");
                throw;
            }
        }

        public async Task SendEsimDeliveryEmailAsync(
            string toEmail,
            EsimSaleShareResponse share,
            string? subject,
            string? message,
            bool includeUrl,
            string emailBrand = TeltripBrand)
        {
            var esimDetails = BuildEsimDetailsFromShare(share, includeUrl);
            await SendQrCodeAndThankYouEmailAsync(toEmail, esimDetails, emailBrand);
        }

        private static string NormalizeEmailBrand(string? emailBrand)
        {
            if (string.IsNullOrWhiteSpace(emailBrand))
                return TeltripBrand;

            var normalized = emailBrand.Trim().ToLowerInvariant();
            return normalized == GenerikBrand || normalized == "generic" ? GenerikBrand : TeltripBrand;
        }

        private static AffectPackageResponse.AffectResult BuildEsimDetailsFromShare(
            EsimSaleShareResponse share,
            bool includeUrl)
        {
            var qrValue = includeUrl ? share.QrCodeValue : null;
            if (string.IsNullOrWhiteSpace(qrValue)
                && !string.IsNullOrWhiteSpace(share.SmdpServer)
                && !string.IsNullOrWhiteSpace(share.ActivationCode))
            {
                qrValue = $"LPA:1${share.SmdpServer}${share.ActivationCode}";
            }

            return new AffectPackageResponse.AffectResult
            {
                subscriberId = share.SubscriberId ?? 0,
                iccid = share.Iccid ?? string.Empty,
                imsi = string.Empty,
                activationCode = share.ActivationCode ?? string.Empty,
                smdpServer = share.SmdpServer ?? string.Empty,
                urlQrCode = qrValue ?? string.Empty
            };
        }

        private (string ios, string android, string lpa) BuildInstallLinks(
            AffectPackageResponse.AffectResult esimDetails,
            string activationCode,
            string smdpServer)
        {
            var lpa = string.Empty;
            var qrValue = esimDetails.urlQrCode ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(qrValue)
                && qrValue.TrimStart().StartsWith("LPA:", StringComparison.OrdinalIgnoreCase))
            {
                lpa = qrValue.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(smdpServer) && !string.IsNullOrWhiteSpace(activationCode))
            {
                lpa = $"LPA:1${smdpServer}${activationCode}";
            }

            var encodedLpa = Uri.EscapeDataString(lpa);
            var ios = $"https://esimsetup.apple.com/esim_qrcode_provisioning?carddata={encodedLpa}";
            var android = $"https://esimsetup.android.com/esim_qrcode_provisioning?carddata={encodedLpa}";

            return (ios, android, lpa);
        }

        private async Task SendEmailAsyncWithB2BSettingsAsync(
            string to,
            string subject,
            string body,
            bool isHtml = true,
            IEnumerable<Attachment> attachments = null)
        {
            using var mailMessage = new MailMessage
            {
                From = new MailAddress(_b2bSmtpSettings.From),
                Subject = subject,
                Body = body,
                IsBodyHtml = isHtml
            };

            mailMessage.To.Add(to);

            if (attachments != null)
            {
                foreach (var attachment in attachments)
                    mailMessage.Attachments.Add(attachment);
            }

            using var smtpClient = new SmtpClient(_b2bSmtpSettings.Host, _b2bSmtpSettings.Port)
            {
                EnableSsl = _b2bSmtpSettings.EnableSsl,
                Credentials = new NetworkCredential(_b2bSmtpSettings.Username, _b2bSmtpSettings.Password)
            };

            await smtpClient.SendMailAsync(mailMessage);
        }

        public async Task SendEmailAsync(
            string to,
            string subject,
            string body,
            bool isHtml = true,
            IEnumerable<Attachment> attachments = null,
            string emailBrand = TeltripBrand)
        {
            var normalizedBrand = NormalizeEmailBrand(emailBrand);
            var isGenerik = normalizedBrand == GenerikBrand;

            var host = isGenerik ? _generikSmtpSettings.Host : _teltripSmtpSettings.Host;
            var port = isGenerik ? _generikSmtpSettings.Port : _teltripSmtpSettings.Port;
            var enableSsl = isGenerik ? _generikSmtpSettings.EnableSsl : _teltripSmtpSettings.EnableSsl;
            var username = isGenerik ? _generikSmtpSettings.Username : _teltripSmtpSettings.Username;
            var password = isGenerik ? _generikSmtpSettings.Password : _teltripSmtpSettings.Password;
            var from = isGenerik ? _generikSmtpSettings.From : _teltripSmtpSettings.From;

            using var mailMessage = new MailMessage
            {
                From = new MailAddress(from),
                Subject = subject,
                Body = body,
                IsBodyHtml = isHtml
            };

            mailMessage.To.Add(to);

            if (attachments != null)
            {
                foreach (var attachment in attachments)
                    mailMessage.Attachments.Add(attachment);
            }

            using var smtpClient = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                Credentials = new NetworkCredential(username, password)
            };

            await smtpClient.SendMailAsync(mailMessage);
        }

        private static IEnumerable<Attachment> BuildTeltripInlineAttachments(string normalizedBrand, Attachment qrAttachment)
        {
            // Always include QR
            var list = new List<Attachment> { qrAttachment };

            // Generik: do not attach branding assets
            if (normalizedBrand == GenerikBrand)
                return list;

            // Teltrip: logo + icons
            var logo = EmailTemplateLoader.LoadLogoAttachment();
            logo.ContentId = "LogoImage";
            logo.ContentDisposition.Inline = true;
            logo.ContentDisposition.DispositionType = DispositionTypeNames.Inline;
            logo.ContentType.MediaType = MediaTypeNames.Image.Png;
            list.Add(logo);

            list.Add(LoadInlinePng("apple.png", "AppleIcon"));
            list.Add(LoadInlinePng("android.png", "AndroidIcon"));
            list.Add(LoadInlinePng("whatsapp.png", "WaIcon"));
            list.Add(LoadInlinePng("instagram.png", "IgIcon"));
            list.Add(LoadInlinePng("facebook.png", "FbIcon"));
            list.Add(LoadInlinePng("tiktok.png", "TtIcon"));
            list.Add(LoadInlinePng("linkedin.png", "LiIcon"));

            return list;
        }

        private static Attachment LoadInlinePng(string fileName, string contentId)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var path = Path.Combine(baseDir, "MailTemplates", fileName);

            if (!File.Exists(path))
                throw new FileNotFoundException($"Inline image not found: {path}");

            var a = new Attachment(path);
            a.ContentId = contentId;
            a.ContentDisposition.Inline = true;
            a.ContentDisposition.DispositionType = DispositionTypeNames.Inline;
            a.ContentType.MediaType = MediaTypeNames.Image.Png;
            return a;
        }

        public string GenerateBase64QrCode(string text)
        {
            var generator = new QRCodeGenerator();
            var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
            var pngQrCode = new PngByteQRCode(data);
            byte[] qrCodeBytes = pngQrCode.GetGraphic(20);

            return Convert.ToBase64String(qrCodeBytes);
        }

        public string GenerateTemporaryQrCodeImage(string text)
        {
            var generator = new QRCodeGenerator();
            var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
            var pngQrCode = new PngByteQRCode(data);
            byte[] qrCodeBytes = pngQrCode.GetGraphic(20);

            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var tempQrDir = Path.Combine(baseDir, "TempQrCodes");

            if (!Directory.Exists(tempQrDir))
                Directory.CreateDirectory(tempQrDir);

            var tempFilePath = Path.Combine(tempQrDir, $"{Guid.NewGuid()}.png");
            File.WriteAllBytes(tempFilePath, qrCodeBytes);

            return tempFilePath;
        }
    }
}

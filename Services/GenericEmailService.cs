using Microsoft.Extensions.Options;
using QRCoder;
using System.Net;
using System.Net.Mail;
using teltripAPI.Models.POS.Reseller;

namespace teltripAPI.Services
{
    public class GenericEmailService : IGenericEmailService
    {
        private readonly GenericEmailSettings _settings;

        public GenericEmailService(IOptions<GenericEmailSettings> settings)
        {
            _settings = settings.Value;
        }

        public async Task SendEsimDeliveryEmailAsync(
            string toEmail,
            EsimSaleShareResponse share,
            string? subject,
            string? message,
            bool includeUrl)
        {
            EnsureConfigured();

            var mailSubject = string.IsNullOrWhiteSpace(subject)
                ? "Your eSIM details"
                : subject.Trim();

            var body = BuildBody(share, message, includeUrl);

            using var mailMessage = new MailMessage
            {
                From = BuildFromAddress(),
                Subject = mailSubject,
                Body = body,
                IsBodyHtml = true
            };

            mailMessage.To.Add(toEmail);

            using var smtpClient = new SmtpClient(_settings.Host, _settings.Port)
            {
                EnableSsl = _settings.EnableSsl,
                Credentials = new NetworkCredential(_settings.Username, _settings.Password)
            };

            await smtpClient.SendMailAsync(mailMessage);
        }

        private MailAddress BuildFromAddress()
        {
            if (!string.IsNullOrWhiteSpace(_settings.FromName))
                return new MailAddress(_settings.From, _settings.FromName);

            return new MailAddress(_settings.From);
        }

        private void EnsureConfigured()
        {
            if (string.IsNullOrWhiteSpace(_settings.Host) ||
                string.IsNullOrWhiteSpace(_settings.From))
            {
                throw new InvalidOperationException("GenericEmail SMTP not configured");
            }
        }

        private static string BuildBody(
            EsimSaleShareResponse share,
            string? message,
            bool includeUrl)
        {
            var safeMessage = string.IsNullOrWhiteSpace(message)
                ? string.Empty
                : $"<p>{WebUtility.HtmlEncode(message.Trim())}</p>";

            var qrValue = includeUrl ? share.QrCodeValue : null;
            var qrImage = BuildQrImage(qrValue);

            var details = $@"
<ul>
  <li>Package: {WebUtility.HtmlEncode(share.PackageName ?? "-")}</li>
  <li>ICCID: {WebUtility.HtmlEncode(share.Iccid ?? "-")}</li>
  <li>Activation Code: {WebUtility.HtmlEncode(share.ActivationCode ?? "-")}</li>
  <li>SMDP Server: {WebUtility.HtmlEncode(share.SmdpServer ?? "-")}</li>
</ul>";

            var qrSection = string.IsNullOrWhiteSpace(qrValue)
                ? string.Empty
                : $@"
<p>QR code value:</p>
<pre>{WebUtility.HtmlEncode(qrValue)}</pre>
{qrImage}";

            return $@"
<html>
  <body style=""font-family:Arial, sans-serif; color:#111; line-height:1.5;"">
    <div style=""max-width:600px;margin:0 auto;"">
      <p>Hello,</p>
      {safeMessage}
      <p>Here are your eSIM details:</p>
      {details}
      {qrSection}
      <p>If you have questions, reply to this email.</p>
    </div>
  </body>
</html>";
        }

        private static string BuildQrImage(string? qrValue)
        {
            if (string.IsNullOrWhiteSpace(qrValue))
                return string.Empty;

            var base64 = GenerateBase64QrCode(qrValue);
            return $@"<p><img src=""data:image/png;base64,{base64}"" alt=""QR Code"" /></p>";
        }

        private static string GenerateBase64QrCode(string text)
        {
            var generator = new QRCodeGenerator();
            var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
            var pngQrCode = new PngByteQRCode(data);
            var qrCodeBytes = pngQrCode.GetGraphic(20);
            return Convert.ToBase64String(qrCodeBytes);
        }
    }
}

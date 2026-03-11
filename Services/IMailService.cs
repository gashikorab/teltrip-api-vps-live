using System.Net.Mail;
using teltripAPI.Models.Order;
using teltripAPI.Models.POS.Reseller;

namespace teltripAPI.Services
{
    public interface IMailService
    {
        Task SendEmailAsync(
     string to,
     string subject,
     string body,
     bool isHtml = true,
     IEnumerable<Attachment> attachments = null,
     string emailBrand = "teltrip");
        Task SendB2BLeadAutoReplyAsync(string leadEmail, string? firstName);
        Task SendWelcomeEmailAsync(
     string userEmail,
     AffectPackageResponse.AffectResult esimDetails,
     string emailBrand = "teltrip");
        string GenerateBase64QrCode(string text);

        Task SendQrCodeAndThankYouEmailAsync(
    string userEmail,
    AffectPackageResponse.AffectResult esimDetails,
    string emailBrand = "teltrip");

        Task SendTopupConfirmationEmailAsync(
    string userEmail,
    AffectPackageResponse.AffectResult esimDetails,
    string? packageName = null,
    string? dataAdded = null,
    string? expiryDate = null);

        Task SendEsimDeliveryEmailAsync(
    string toEmail,
    EsimSaleShareResponse share,
    string? subject,
    string? message,
    bool includeUrl,
    string emailBrand = "teltrip");
    }
}

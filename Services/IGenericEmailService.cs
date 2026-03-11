using teltripAPI.Models.POS.Reseller;

namespace teltripAPI.Services
{
    public interface IGenericEmailService
    {
        Task SendEsimDeliveryEmailAsync(
            string toEmail,
            EsimSaleShareResponse share,
            string? subject,
            string? message,
            bool includeUrl);
    }
}

using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Serilog;
using System.Text.Json;
using teltripAPI.Models.Order;
using teltripAPI.Models.Subscribers;
using teltripAPI.Repository.Webhook;
using teltripAPI.Services;

namespace teltripAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class WebhookController : ControllerBase
    {
        private readonly IMailService _emailService;
        EsimService _esimService;
        public WebhookController(IMailService emailService, EsimService esimService)
        {
            _emailService = emailService;
            _esimService = esimService;
        }

        [HttpPost("order")]
        public async Task<IActionResult> Post()
        {
            using var reader = new StreamReader(Request.Body);
            var rawBody = await reader.ReadToEndAsync();

            try
            {
                var order = JsonSerializer.Deserialize<OrderRequest>(rawBody, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });

                Log.Information($"Request for esim from {order?.email}");

                if (await WebhookOrderRepository.OrderExistsAsync(order.Id.ToString()))
                {
                    try
                    {
                        Log.Information($"Order {order.Id} already exists in the database. Skipping processing.");
                        return Ok("Order already exists");
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"Error checking order existence: {ex.Message}");
                        //return StatusCode(500, "Internal server error");
                    }
                }
                else
                {
                    try
                    {
                        await WebhookOrderRepository.InsertOrderAsync(order.Id.ToString(), order.email);
                    }
                    catch(Exception ex)
                    {
                        Log.Error($"Error insertin order: {ex.Message}");
                    }
                }


                    Subscriber? subscriber = null;
                try
                {
                    var accountIds = await _esimService.GetAccountsByResellerAsync(834);

                    if (accountIds.Count != 0)
                    {
                        foreach (var account in accountIds)
                        {
                            subscriber = await _esimService.GetSubscriberByEmailAsync(order?.email, account) ?? null;

                            if (subscriber != null) break;

                        }
                    }
                }
                catch(Exception ex)
                {
                    //
                }

                try
                {
                    if(subscriber != null)
                    {
                        var didUserDeleteESIM = await _esimService.DidUserDeleteOrDisableESim(subscriber.sim.id);

                        if (didUserDeleteESIM)
                        {
                            await _esimService.UpdateSubscriberContactInfoAsync(subscriber.subscriberId, "", "");
                            subscriber = null;

                        }
                    }
                }
                catch (Exception ex)
                {
                    //
                }


                long templatePackedId = Convert.ToInt64(order?.line_items?.FirstOrDefault()?.sku);

                string subscriberEmail = order.email;

                var subscriberId = subscriber?.subscriberId ?? null;

                var result = await _esimService.AssignPackageToSubscriberAsync(templatePackedId, subscriberEmail, "", subscriberId);

                return Ok("OK");
            }
            catch (JsonException ex)
            {
                Console.WriteLine("❌ Failed to parse JSON: " + ex.Message);
                return BadRequest("Invalid JSON");
            }
            catch(Exception ex)
            {
                Log.Error($"Error processing webhook : {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }


        

    }
}

using System.Text;
using System.Text.Json;

namespace teltripAPI.Middlewares
{
    public class GlobalExceptionMiddleware
    {
        private readonly RequestDelegate _next;

        public GlobalExceptionMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                // Log to Firebase
                await LogExceptionToFirebase(ex);

                // Continue with normal error handling
                context.Response.StatusCode = 500;
                await context.Response.WriteAsync("Internal Server Error");
            }
        }

        public async Task LogExceptionToFirebase(Exception ex)
        {
            var clientId = Guid.NewGuid().ToString();
            var json = new
            {
                client_id = clientId,
                events = new[]
            {
                new {
                    name = "exception",
                    @params = new {
                        description = ex.Message,
                        fatal = true,
                        stack_trace = ex.StackTrace
                    }
                }
            }
            };


            var firebaseMeasurementId = "G-G1GHFBKBNH"; // from Firebase
            var firebaseApiSecret = "AIzaSyD3aDyhR_xIcdechlYpoiW96XJbnRAeaoc";  // from Firebase > Admin > Measurement Protocol API

            var url = $"https://www.google-analytics.com/mp/collect?measurement_id={firebaseMeasurementId}&api_secret={firebaseApiSecret}";

            using var httpClient = new HttpClient();
            var content = new StringContent(JsonSerializer.Serialize(json), Encoding.UTF8, "application/json");
            await httpClient.PostAsync(url, content);
        }

    }

}

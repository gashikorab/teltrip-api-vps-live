using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RestSharp;
using System.Text.RegularExpressions;
using teltripAPI.Models.Shopify;
using teltripAPI.Repository.Packages;

namespace teltripAPI.Services
{
    public class ShopifyService
    {
        private readonly RestClient _client;
        private readonly string token = AppConfigurations.ShopfiyToken;

        public ShopifyService()
        {
            var shopifyLink = $"https://{AppConfigurations.ShopifyShop}.myshopify.com/admin/api/{AppConfigurations.APIVersion}";
            _client = new RestClient(new RestClientOptions(shopifyLink));
        }

        public async Task<List<ShopifyCustomCollection>> GetCustomCollectionsAsync()
        {
            var request = new RestRequest("custom_collections.json", Method.Get);
            request.AddHeader("X-Shopify-Access-Token", token);
            request.AddHeader("Content-Type", "application/json");

            var response = await _client.ExecuteAsync(request);

            if (!response.IsSuccessful)
            {
                throw new Exception($"Error: {response.StatusCode} - {response.Content}");
            }

            var result = JsonConvert.DeserializeObject<ShopifyCollectionsResponse>(response.Content);
            return result.CustomCollections;
        }

        public async Task<ShopifyProduct> CreateProductAsync(string title, string bodyHtml, string vendor, string productType, List<string> tags, string packageTemplateId, string price)
        {
            var request = new RestRequest("products.json", Method.Post);
            request.AddHeader("X-Shopify-Access-Token", token);
            request.AddHeader("Content-Type", "application/json");

            var productPayload = new
            {
                product = new
                {
                    title,
                    body_html = bodyHtml,
                    vendor,
                    product_type = productType,
                    tags = string.Join(", ", tags),
                    variants = new[]
                    {
                        new {
                            sku = packageTemplateId,
                            price = price,
                            requires_shipping = false
                        }
                    }

                }
            };

            request.AddJsonBody(productPayload);

            var response = await _client.ExecuteAsync(request);

            if (!response.IsSuccessful)
            {
                throw new Exception($"Error: {response.StatusCode} - {response.Content}");
            }

            var result = JsonConvert.DeserializeObject<ShopifyProductResponse>(response.Content);
            return result.Product;
        }

        public async Task<bool> AssignProductToCollectionAsync(long productId, long collectionId)
        {
            var request = new RestRequest("collects.json", Method.Post);
            request.AddHeader("X-Shopify-Access-Token", token);
            request.AddHeader("Content-Type", "application/json");

            var collectPayload = new
            {
                collect = new
                {
                    product_id = productId,
                    collection_id = collectionId
                }
            };

            request.AddJsonBody(collectPayload);

            var response = await _client.ExecuteAsync(request);

            if (!response.IsSuccessful)
            {
                throw new Exception($"Gabim gjatë lidhjes së produktit me koleksionin: {response.StatusCode} - {response.Content}");
            }

            return true;
        }
        public async Task<long> CreateCustomCollectionAsync(string title, string bodyHtml = null)
        {
            var request = new RestRequest("custom_collections.json", Method.Post);
            request.AddHeader("X-Shopify-Access-Token", token);
            request.AddHeader("Content-Type", "application/json");

            var collectionPayload = new
            {
                custom_collection = new
                {
                    title = title,
                    body_html = bodyHtml
                }
            };

            request.AddJsonBody(collectionPayload);

            var response = await _client.ExecuteAsync(request);

            if (!response.IsSuccessful)
            {
                throw new Exception($"Error creating collection: {response.StatusCode} - {response.Content}");
            }

            var result = JsonConvert.DeserializeObject<ShopifyCustomCollectionResponse>(response.Content);
            return result.CustomCollection.Id;
        }

        public async Task<string?> SyncShopifyProductsWithDB()
        {
            string endpoint = "products.json?limit=250";
            string? nextPageInfo = null;
            PackageRepository _repo = new PackageRepository();

            do
            {
                var requestUrl = string.IsNullOrEmpty(nextPageInfo) ? endpoint : $"products.json?page_info={nextPageInfo}&limit=250";
                var request = new RestRequest(requestUrl, Method.Get);
                request.AddHeader("X-Shopify-Access-Token", token);
                request.AddHeader("Content-Type", "application/json");

                var response = await _client.ExecuteAsync(request);

                if (!response.IsSuccessful)
                {
                    Console.WriteLine($"Error fetching products: {response.StatusCode}");
                    return null;
                }

                var json = JObject.Parse(response.Content ?? "{}");
                var products = json["products"] as JArray;

                // ✅ Safeguard: break if no products are returned
                if (products == null || !products.Any())
                {
                    Console.WriteLine("No more products found.");
                    break;
                }

                foreach (var product in products)
                {
                    foreach (var variant in product["variants"] ?? new JArray())
                    {
                        var variantSku = Convert.ToInt64(variant["sku"]?.ToString() ?? "2");
                        var description = product["title"]?.ToString();
                        var productId = Convert.ToInt64(product["id"]?.ToString() ?? "1");
                        double price = Convert.ToDouble(variant["price"]?.ToString() ?? "0.00");
                        var handle = "products/" + product["handle"]?.ToString();

                        await _repo.InsertPackage(description ?? "", price, handle, productId, variantSku);
                    }
                }

                if (response.Headers.FirstOrDefault(h => h.Name.Equals("Link", StringComparison.OrdinalIgnoreCase))?.Value is string linkHeader)
                {
                    if (linkHeader.Contains("rel=\"next\""))
                    {
                        var match = Regex.Match(linkHeader, @"<[^>]*[?&]page_info=([^&>]*)[^>]*>;\s*rel=""next""");

                        nextPageInfo = match.Success ? match.Groups[1].Value : null;
                    }
                    else
                    {
                        nextPageInfo = null;
                    }
                }
                else
                {
                    nextPageInfo = null;
                }

            } while (!string.IsNullOrEmpty(nextPageInfo));

            return "Sync completed";
        }



    }
}

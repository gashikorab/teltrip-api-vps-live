using Newtonsoft.Json;

namespace teltripAPI.Models.Shopify
{
    public class ShopifyProduct
    {
        public long Id { get; set; }
        public string Title { get; set; }

        [JsonProperty("body_html")]
        public string BodyHtml { get; set; }

        public string Vendor { get; set; }

        [JsonProperty("product_type")]
        public string ProductType { get; set; }

        public string Tags { get; set; }
    }

    public class ShopifyProductResponse
    {
        [JsonProperty("product")]
        public ShopifyProduct Product { get; set; }
    }

}

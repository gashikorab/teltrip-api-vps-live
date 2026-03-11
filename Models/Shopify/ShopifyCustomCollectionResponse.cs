using Newtonsoft.Json;

namespace teltripAPI.Models.Shopify
{
    public class ShopifyCustomCollectionResponse
    {
        [JsonProperty("custom_collection")]
        public ShopifyCustomCollection CustomCollection { get; set; }
    }
}

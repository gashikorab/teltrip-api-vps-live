using Newtonsoft.Json;

namespace teltripAPI.Models.Shopify
{
    public class ShopifyCustomCollection
    {
        public long Id { get; set; }
        public string Title { get; set; }
        public string BodyHtml { get; set; }
        public string Handle { get; set; }
    }

    public class ShopifyCollectionsResponse
    {
        [JsonProperty("custom_collections")]
        public List<ShopifyCustomCollection> CustomCollections { get; set; }
    }

}

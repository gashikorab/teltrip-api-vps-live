using Microsoft.AspNetCore.Http;

namespace teltripAPI.Models.Order
{
    public class OrderRequest
    {
        public long Id { get; set; }
        public string email { get; set; } = string.Empty;
        public List<LineItem> line_items { get; set; }
    }

    public class LineItem
    {
        public long id { get; set; }
        public string sku { get; set; }
    }

    public class Customer
    {
        public long? id { get; set; }
        public string? email { get; set; } = string.Empty;
        public string? first_name { get; set; } = string.Empty;
        public string? last_name { get; set; } = string.Empty;
        public string state { get; set; } = string.Empty;
        public bool verified_email { get; set; }
    }
}

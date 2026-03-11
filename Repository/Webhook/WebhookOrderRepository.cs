using Npgsql;

namespace teltripAPI.Repository.Webhook
{
    public class WebhookOrderRepository
    {
        public static async Task<bool> OrderExistsAsync(string orderId)
        {
            using var conn = new NpgsqlConnection(AppConfigurations.PostgresDbConnectionString);
            await conn.OpenAsync();

            const string query = "SELECT 1 FROM shopify_orders WHERE id = @id LIMIT 1";

            using var cmd = new NpgsqlCommand(query, conn);
            cmd.Parameters.AddWithValue("id", orderId);

            var result = await cmd.ExecuteScalarAsync();
            return result != null;
        }

        public static async Task InsertOrderAsync(string id, string email)
        {
            using var conn = new NpgsqlConnection(AppConfigurations.PostgresDbConnectionString);
            await conn.OpenAsync();

            const string insertSql = @"
                INSERT INTO shopify_orders (id, email, created_at)
                VALUES (@id, @email, @created_at)";

            using var cmd = new NpgsqlCommand(insertSql, conn);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("email", email);
            cmd.Parameters.AddWithValue("created_at", DateTime.Now);

            await cmd.ExecuteNonQueryAsync();
        }
    }
}

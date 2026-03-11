using Dapper;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace teltripAPI.Repository.Packages
{
    public class PackageRepository
    {

        public PackageRepository() { }

        private NpgsqlConnection GetConnection()
        {
            return new NpgsqlConnection(AppConfigurations.PostgresDbConnectionString);
        }

        public async Task InsertPackage(string description, double cost, string link, long productId,long packageId)
        {
            try
            {

                using var connection = GetConnection();
                await connection.OpenAsync();

                // First: Check if a package with this PackageId already exists
                string checkQuery = @"SELECT 1 FROM ""Packages"" WHERE ""PackageId"" = @PackageId LIMIT 1";
                var exists = await connection.ExecuteScalarAsync<int?>(checkQuery, new { PackageId = packageId });

                if (exists.HasValue)
                {
                    // It already exists, so skip insertion
                    return;
                }

                string query = $@"INSERT INTO ""Packages""(""Description"",""Cost"",""Link"",""ProductId"",""PackageId"") VALUES (@Description, @Cost, @Link, @ProductId, @PackageId)";

                
                var id = await connection.ExecuteScalarAsync<int>(query, new { Description = description, Cost = cost, Link = link, ProductId = productId, PackageId = packageId });
            }
            catch(Exception ex)
            {

            }

        }

        public async Task<decimal?> GetValidity(int packageId)
        {
            try
            {
                string query = $"select perioddays from packages where prepaidpackagetemplateid = {packageId}";

                using var connection = GetConnection();
                await connection.OpenAsync();

                var days = await connection.QueryFirstOrDefaultAsync<decimal?>(query) ?? null;

                return days;
            }
            catch
            {
                return null;
            }
        }

        public async Task<string> GetProductLinkByPackageId(int packageId)
        {
            try
            {

                string query = $@"SELECT ""Link"" FROM ""Packages"" WHERE ""PackageId"" = {packageId}";

                using var connection = GetConnection();
                await connection.OpenAsync();

                var link = await connection.QueryFirstOrDefaultAsync<string>(query) ?? "";

                return link;

            }
            catch (Exception ex) { }

            return string.Empty;
        }

    }
}

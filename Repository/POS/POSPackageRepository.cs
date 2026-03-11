using RestSharp;
using System.Data;
using teltripAPI.Models.PackageTemplate;
using Dapper;
using teltripAPI.Models.POS.Packages;
using teltripAPI.Models.POS.Requests;

namespace teltripAPI.Repository.POS
{
    public class POSPackageRepository
    {
        private readonly IDbConnection _db;
        private readonly RestClient _client;
        public POSPackageRepository(IDbConnection db)
        {
            _db = db;
            _client = new RestClient(new RestClientOptions(AppConfigurations.ESIMVaultAPI));
        }

        public async Task SyncPackagesWithDatabase()
        {

            var packages = new List<PackageTemplateDto>();

            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                listPrepaidPackageTemplate = new { }
            });

            var response = await _client.ExecuteAsync<PackageTemplateRootResponse>(request);

            if (response.IsSuccessful && response.Data != null && response.Data.status.code == 0)
            {
                packages = response.Data.listPrepaidPackageTemplate.template;
            }

            if (packages.Count == 0)
                return;

            foreach (var item in packages)
            {
                var checkIfPackageExistsQuery = @"
                    SELECT id FROM packages WHERE prepaidpackagetemplateid = @templateId;
                ";

                var checkIfPackageExists = await _db.QueryFirstOrDefaultAsync<int?>(
                    checkIfPackageExistsQuery,
                    new { templateId = item.prepaidpackagetemplateid }
                );

                if (checkIfPackageExists == null)
                {
                    string insertQuery = @"
                        INSERT INTO packages (prepaidpackagetemplateid, prepaidpackagetemplatename, cost, databyte, perioddays, deleted)
                        VALUES (@templateId, @templateName, @cost, @dataByte, @periodDays, @deleted);
                    ";

                    var parameters = new DynamicParameters();
                    parameters.Add("templateId", item.prepaidpackagetemplateid);
                    parameters.Add("templateName", item.prepaidpackagetemplatename);
                    parameters.Add("cost", item.cost);
                    parameters.Add("dataByte", item.databyte);
                    parameters.Add("periodDays", item.perioddays);
                    parameters.Add("deleted", item.deleted);

                    await _db.ExecuteAsync(insertQuery, parameters);
                }
                else
                {
                    string updateQuery = @"
                        UPDATE packages
                        SET 
                            prepaidpackagetemplatename = @templateName,
                            cost = @cost,
                            databyte = @dataByte,
                            perioddays = @periodDays,
                            deleted = @deleted
                        WHERE prepaidpackagetemplateid = @templateId;
                    ";

                    var parameters = new DynamicParameters();
                    parameters.Add("templateId", item.prepaidpackagetemplateid);
                    parameters.Add("templateName", item.prepaidpackagetemplatename);
                    parameters.Add("cost", item.cost);
                    parameters.Add("dataByte", item.databyte);
                    parameters.Add("periodDays", item.perioddays);
                    parameters.Add("deleted", item.deleted);

                    await _db.ExecuteAsync(updateQuery, parameters);
                }
            }


        }

        public async Task AssignPackagesToReseller(List<PackageAdjustedValue> packagesId, int resellerId)
        {
            using var transaction = _db.BeginTransaction();

            try
            {
                var deleteExistingPackagesQuery = @"
                    DELETE FROM resellerpackages WHERE resellerid = @resellerId;
                ";

                await _db.ExecuteAsync(deleteExistingPackagesQuery, new { resellerId }, transaction);

                foreach (var package in packagesId)
                {
                    if (!long.TryParse(package.PackageId, out var templateIdLong))
                    {
                        throw new Exception($"Invalid template ID: {package.PackageId}");
                    }

                    var checkIfPackageExistsQuery = @"
                        SELECT id FROM packages WHERE prepaidpackagetemplateid = @templateId;
                    ";

                    var checkIfPackageExists = await _db.QueryFirstOrDefaultAsync<int?>(
                         checkIfPackageExistsQuery,
                         new { templateId = templateIdLong },
                         transaction
                    );

                    if (checkIfPackageExists == null)
                    {
                        throw new Exception($"Package not found in the database. Please sync the packages first. Package id: {package.PackageId}");
                    }

                    string insertQuery = @"
                        INSERT INTO resellerpackages (resellerid, packageid, adjustedvalue, reseller_discount_percent)
                        VALUES (@resellerId, @packageId, @AdjustedValue, @ResellerDiscountPercent);
                    ";

                    await _db.ExecuteAsync(insertQuery, new
                    {
                        resellerId,
                        packageId = checkIfPackageExists,
                         package.AdjustedValue,
                        ResellerDiscountPercent = package.ResellerDiscountPercent
                    }, transaction);
                }

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public async Task<List<POSPackageDTO>> GetPackagesByResellerId(int resellerId)
        {
            var sql = @"
                SELECT p.id, p.prepaidpackagetemplateid, p.prepaidpackagetemplatename, p.cost, p.databyte, p.perioddays, p.deleted,
                rp.adjustedvalue,
                rp.reseller_discount_percent

                FROM packages p
                JOIN resellerpackages rp ON p.id = rp.packageid
                WHERE rp.resellerid = @resellerId;
            ";

            var packages = await _db.QueryAsync<POSPackageDTO>(sql, new { resellerId });

            return packages.ToList();
        }

        public async Task<List<POSPackageDTO>> GetAllPackages()
        {
            var sql = @"
                SELECT id, prepaidpackagetemplateid, prepaidpackagetemplatename, cost, databyte, perioddays, deleted
                FROM packages;
            ";

            var packages = await _db.QueryAsync<POSPackageDTO>(sql);

            return packages.ToList();
        }

        public async Task<decimal> GetPackageAdjustedValue(long packageId, int accountId)
        {

           var sql = @"
                SELECT adjustedvalue
                    FROM resellers r
                    INNER JOIN resellerpackages rp ON r.id = rp.resellerid
                    INNER JOIN packages p ON p.id = rp.packageid
                    WHERE p.prepaidpackagetemplateid = @packageId 
                      AND (r.salesaccountid = @accountId OR r.stockaccountid = @accountId);;
            ";

            var adjustedValue = await _db.QueryFirstOrDefaultAsync<decimal?>(sql, new { accountId, packageId });

            return adjustedValue ?? 1;
        }
    }
}

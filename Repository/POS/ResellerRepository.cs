using Dapper;
using RestSharp;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using System.Text.Json;
using System.Reflection;
using teltripAPI.Models.Order;
using teltripAPI.Models.POS.Reseller;
using teltripAPI.Models.Subscribers;
using static teltripAPI.Models.ResellerAccount.ResellerAccountResponse;
using static teltripAPI.Models.SubscriberPackageResponse;
using Microsoft.AspNetCore.Authorization;
using teltripAPI.Models.POS.User;

namespace teltripAPI.Repository.POS
{
    public class ResellerRepository
    {
        private readonly IDbConnection _db;
        private readonly RestClient _client;

        public ResellerRepository(IDbConnection db)
{
    _db = db;
    _client = new RestClient(new RestClientOptions(AppConfigurations.ESIMVaultAPI));
}


        // ============================
        // Small helper: safely read string property by name (case-insensitive)
        // Works even if model uses different field names.
        // ============================
        private static string? GetStringProp(object? obj, params string[] names)
        {
            if (obj == null) return null;

            var t = obj.GetType();

            foreach (var name in names)
            {
                try
                {
                    var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                    if (p == null) continue;

                    var v = p.GetValue(obj);
                    if (v == null) continue;

                    var s = v.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                catch
                {
                    //
                }
            }

            return null;
        }

        private static string NormalizeDeliveryMode(string? mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "AUTO";
            var normalized = mode.Trim().ToUpperInvariant();
            return normalized == "MANUAL" ? "MANUAL" : "AUTO";
        }

        private static string? ResolveCustomerEmail(ESimAssignPackage package)
        {
            if (!string.IsNullOrWhiteSpace(package.CustomerEmail))
                return package.CustomerEmail;

            return package.Email;
        }

        private static string? BuildQrCodeValue(string? urlQrCode, string? activationCode, string? smdpServer)
        {
            if (!string.IsNullOrWhiteSpace(urlQrCode))
                return urlQrCode;

            if (string.IsNullOrWhiteSpace(activationCode) || string.IsNullOrWhiteSpace(smdpServer))
                return null;

            return $"LPA:1${smdpServer}${activationCode}";
        }

        public async Task<object> GetStockAndSalesAccount(int stockAccountId, int salesAccountId)
        {
            List<Subscriber> stockSims = new();
            List<Subscriber> salesSims = new();

            var stockRequest = new RestRequest("", Method.Post);
            stockRequest.AddJsonBody(new
            {
                listSubscriber = new
                {
                    accountId = stockAccountId
                }
            });

            var stockResponse = await _client.ExecuteAsync<SubscriberListResponse>(stockRequest);

            if (stockResponse.IsSuccessful && stockResponse.Data != null && stockResponse.Data.status.code == 0)
            {
                try
                {
                    if (stockResponse.Data.listSubscriber.subscriberList != null)
                        stockSims.AddRange(stockResponse.Data.listSubscriber.subscriberList);
                }
                catch
                {
                    //
                }
            }

            var salesRequest = new RestRequest("", Method.Post);

            salesRequest.AddJsonBody(new
            {
                listSubscriber = new
                {
                    accountId = salesAccountId
                }
            });

            var salesResponse = await _client.ExecuteAsync<SubscriberListResponse>(salesRequest);

            if (salesResponse.IsSuccessful && salesResponse.Data != null && salesResponse.Data.status.code == 0)
            {
                try
                {
                    if (salesResponse.Data.listSubscriber.subscriberList != null)
                        salesSims.AddRange(salesResponse.Data.listSubscriber.subscriberList);
                }
                catch
                {
                    //
                }
            }

            return new
            {
                stockSims,
                salesSims
            };
        }
        private async Task<decimal> GetResellerCostAsync(int resellerId, int prepaidPackageTemplateId)
{
    const string sql = @"
        SELECT
            (p.cost * (1 - (COALESCE(rp.reseller_discount_percent, 0) / 100.0))) AS reseller_cost
        FROM resellerpackages rp
        JOIN packages p ON p.id = rp.packageid
        WHERE rp.resellerid = @resellerId
          AND p.prepaidpackagetemplateid = @templateId
        LIMIT 1;
    ";

    var cost = await _db.QueryFirstOrDefaultAsync<decimal?>(
        sql,
        new { resellerId, templateId = prepaidPackageTemplateId }
    );

    if (cost == null)
        throw new Exception("This reseller is not allowed to sell this package (not assigned).");

    return cost.Value;
}


        public async Task ValidateResellerBalance(int resellerid, decimal packageCost)
        {
            var checkBalanceQuery = $@"SELECT balance from resellers where id = @resellerid";

            decimal currentBalance = await _db.ExecuteScalarAsync<decimal>(checkBalanceQuery, new { resellerid });

            if (currentBalance < packageCost)
                throw new Exception("Not enough balance to sell this package. Please contact your admin to update your reseller account balance!");
        }
        public async Task<object> AssingESimPackageToSubscriber(ESimAssignPackage package, int stockAccountId, int salesAccountId, int resellerid)
        {
            var finalCost = await GetResellerCostAsync(resellerid, package.PackageId);
            await ValidateResellerBalance(resellerid, finalCost);

            var request = new RestRequest("", Method.Post);

            var accountForSubs = !string.IsNullOrEmpty(package.iccid) ? (int?)null : stockAccountId;
            var subscriber = !string.IsNullOrEmpty(package.iccid) ? new { package.iccid } : null;

            request.AddJsonBody(new
            {
                affectPackageToSubscriber = new
                {
                    packageTemplateId = package.PackageId,
                    accountForSubs,
                    subscriber
                }
            });

            var response = await _client.ExecuteAsync<AffectPackageResponse>(request);

            if (response.IsSuccessful && response.Data != null)
            {
                var data = response.Data.affectPackageToSubscriber;

                await TransferSubscriberAsync(data.iccid, salesAccountId);

                // ✅ Extract activation info from assignment response (model fields may differ)
                var activationCode = GetStringProp(data, "activationCode", "activationcode", "matchingId", "matchingid")
                    ?? data.activationCode;
                var smdpServer = GetStringProp(data, "smdpServer", "smdpserver", "smdpAddress", "smdpaddress", "smdp")
                    ?? data.smdpServer;

                var customerEmail = ResolveCustomerEmail(package);
                var deliveryMode = NormalizeDeliveryMode(package.DeliveryMode);
                var deliveryStatus = "PENDING";

                var saleId = await InsertSaleToDatabaseAndDecreaseTheBalance(
                    resellerid,
                    package.PackageId,
                    finalCost,
                    customerEmail,
                    data.iccid,
                    data.subscriberId,
                    activationCode,
                    smdpServer,
                    deliveryMode,
                    deliveryStatus
                );

                var qrCodeValue = BuildQrCodeValue(data.urlQrCode, activationCode, smdpServer);
                var packageName = await GetPackageNameByTemplateIdAsync(package.PackageId);

                return new
                {
                    data.subscriberId,
                    data.iccid,
                    data.imsi,
                    activationCode = activationCode ?? data.activationCode,
                    urlQrCode = data.urlQrCode,
                    smdpServer = smdpServer ?? data.smdpServer,
                    saleId,
                    deliveryMode,
                    deliveryStatus,
                    qrCodeUrl = qrCodeValue,
                    packageName,
                    customerEmail
                };
            }

            throw new Exception("Failed to assing package to esim");
        }

public async Task<bool> UpdateSubscriberContactInfoAsync(int subscriberId, string email, string note = "")
{
    var request = new RestRequest("", Method.Post);

    request.AddJsonBody(new
    {
        modifySubscriberContactInfo = new
        {
            subscriber = new
            {
                subscriberId
            },
            mail = email
        }
    });

    var response = await _client.ExecuteAsync(request);

    if (response.IsSuccessful)
    {
        Console.WriteLine("✅ Subscriber contact info updated successfully.");
        return true;
    }
    else
    {
        Console.WriteLine("❌ Failed to update subscriber contact info: " + response.ErrorMessage);
        return false;
    }
}
        

        public async Task<object> AssignSimPackageToSubscriber(SimAssignPackageRequest package, int stockAccountId, int salesAccountId, int resellerid)
        {
            if (string.IsNullOrEmpty(package.Iccid))
                throw new Exception("Invalid iccid!");

            if (package.PackageId == 0)
                throw new Exception("Invalid package!");

            var subscriber = new { iccid = package.Iccid };

            var finalCost = await GetResellerCostAsync(resellerid, package.PackageId);
            await ValidateResellerBalance(resellerid, finalCost);


            var request = new RestRequest("", Method.Post);

            request.AddJsonBody(new
            {
                affectPackageToSubscriber = new
                {
                    packageTemplateId = package.PackageId,
                    subscriber,
                }
            });

            var response = await _client.ExecuteAsync<AffectPackageResponse>(request);

            if (response.IsSuccessful && response.Data != null)
            {
                var data = response.Data.affectPackageToSubscriber;

                await TransferSubscriberAsync(data.iccid, salesAccountId);

                try
                {
                    // ✅ Extract activation info from assignment response (model fields may differ)
                    var activationCode = GetStringProp(data, "activationCode", "activationcode", "matchingId", "matchingid")
                        ?? data.activationCode;
                    var smdpServer = GetStringProp(data, "smdpServer", "smdpserver", "smdpAddress", "smdpaddress", "smdp")
                        ?? data.smdpServer;

                    // save sale to database + persist activation immediately
                    await InsertSaleToDatabaseAndDecreaseTheBalance(
                        resellerid,
                        package.PackageId,
                        finalCost,
                        "",
                        data.iccid,
                        data.subscriberId,
                        activationCode,
                        smdpServer
                    );
                }
                catch
                {
                    // log
                }
                return data;
            }

            throw new Exception("Failed to assing package to sim");
        }

        public async Task<bool> TransferSubscriberAsync(string iccid, int newAccountId)
        {
            var lookupRequest = new RestRequest("", Method.Post);
            lookupRequest.AddJsonBody(new
            {
                getSingleSubscriber = new
                {
                    iccid,
                    withSimInfo = true
                }
            });

            var lookupResponse = await _client.ExecuteAsync<GetSingleSubscriberResponse>(lookupRequest);
            if (!lookupResponse.IsSuccessful || lookupResponse.Data?.getSingleSubscriber == null)
                return false;

            int srcAccountId = (int)lookupResponse.Data.getSingleSubscriber.accountId;

            var transferRequest = new RestRequest("", Method.Post);
            transferRequest.AddJsonBody(new
            {
                moveSubscriberRangeToAccount = new
                {
                    srcAccountId,
                    destAccount = newAccountId,
                    rangeStart = iccid,
                    rangeEnd = iccid,
                    rangeType = "ICCID"
                }
            });

            var transferResponse = await _client.ExecuteAsync(transferRequest);

            return transferResponse.IsSuccessful;
        }

        // ✅ FIX: now accepts activationCode/smdpServer and persists immediately
        public async Task<int> InsertSaleToDatabaseAndDecreaseTheBalance(
            int resellerid,
            int packageId,
            decimal price,
            string? email,
            string? iccid,
            int? subscriberId,
            string? activationCode = null,
            string? smdpServer = null,
            string deliveryMode = "AUTO",
            string deliveryStatus = "PENDING"
        )
        {
            string sql = @"
                    INSERT INTO sales (
                        resellerid,
                        packageid,
                        price,
                        email,
                        entrydate,
                        generatedid,
                        iccid,
                        subscriberid,
                        delivery_mode,
                        delivery_status
                    )
                    VALUES (
                        @ResellerId,
                        @PackageId,
                        @Price,
                        @Email,
                        @EntryDate,
                        @GeneratedId,
                        @Iccid,
                        @SubscriberId,
                        @DeliveryMode,
                        @DeliveryStatus
                    )
                    RETURNING id;";

            var sale = new
            {
                ResellerId = resellerid,
                PackageId = packageId,
                Price = price,
                Email = email ?? "",
                EntryDate = DateTime.UtcNow,
                GeneratedId = Guid.NewGuid(),
                Iccid = iccid,
                SubscriberId = subscriberId,
                DeliveryMode = deliveryMode,
                DeliveryStatus = deliveryStatus
            };

            var saleId = await _db.ExecuteScalarAsync<int>(sql, sale);

            // ✅ ALWAYS persist activationCode/smdpServer immediately (stub row)
            if (!string.IsNullOrWhiteSpace(iccid))
            {
                const string stubSql = @"
INSERT INTO client_packages (
    resellerid,
    iccid,
    templateid,
    cost,
    tsassigned,
    activationcode,
    smdpserver
)
VALUES (
    @resellerid,
    @iccid,
    @templateid,
    @cost,
    now(),
    @activationcode,
    @smdpserver
)
ON CONFLICT (iccid, templateid)
DO UPDATE SET
    cost = COALESCE(EXCLUDED.cost, client_packages.cost),
    activationcode = COALESCE(EXCLUDED.activationcode, client_packages.activationcode),
    smdpserver = COALESCE(EXCLUDED.smdpserver, client_packages.smdpserver),
    updatedat = now();
";
                try
                {
                    await _db.ExecuteAsync(stubSql, new
                    {
                        resellerid,
                        iccid,
                        templateid = (long)packageId,
                        cost = price,
                        activationcode = activationCode,
                        smdpserver = smdpServer
                    });
                }
                catch
                {
                    //
                }

                // ✅ then attempt full OCS sync (fills name/bytes/dates etc)
                try { await SyncClientPackagesByIccidAsync(iccid!, resellerid); } catch { }
            }

            string decreaseBalanceQuery = @"
                    UPDATE resellers
                    SET balance = balance - @Amount
                    WHERE id = @ResellerId
                    RETURNING balance;";

            var parameters = new
            {
                ResellerId = resellerid,
                Amount = price
            };

            _ = await _db.ExecuteScalarAsync<decimal>(decreaseBalanceQuery, parameters);

            return saleId;
        }

        public async Task<bool> UpdateSaleDeliveryAsync(
            int saleId,
            int resellerId,
            string deliveryStatus,
            string? deliveredVia,
            DateTimeOffset? emailSentAt,
            DateTimeOffset? whatsappSharedAt,
            string? customerEmail = null)
        {
            const string sql = @"
                UPDATE sales
                SET delivery_status = @deliveryStatus,
                    delivered_via = @deliveredVia,
                    email_sent_at = COALESCE(@emailSentAt, email_sent_at),
                    whatsapp_shared_at = COALESCE(@whatsappSharedAt, whatsapp_shared_at),
                    email = COALESCE(NULLIF(@customerEmail, ''), email)
                WHERE id = @saleId AND resellerid = @resellerId;";

            var rows = await _db.ExecuteAsync(sql, new
            {
                saleId,
                resellerId,
                deliveryStatus,
                deliveredVia,
                emailSentAt,
                whatsappSharedAt,
                customerEmail
            });

            return rows > 0;
        }

        public async Task<EsimSaleShareResponse?> GetResellerSaleShareAsync(int saleId, int resellerId)
        {
            const string sql = @"
    SELECT
        s.id                           AS ""SaleId"",
        s.delivery_status              AS ""DeliveryStatus"",
        s.delivered_via                AS ""DeliveredVia"",
        CASE
            WHEN s.packageid ~ '^[0-9]+$' THEN s.packageid::bigint
            ELSE NULL
        END                             AS ""PackageId"",
        s.iccid                        AS ""Iccid"",
        s.subscriberid                 AS ""SubscriberId"",
        s.email                        AS ""CustomerEmail"",
        COALESCE(NULLIF(TRIM(s.email), ''), s.buyer_email) AS ""DisplayEmail"",
        cp.activationcode              AS ""ActivationCode"",
        cp.smdpserver                  AS ""SmdpServer"",
        COALESCE(cp.prepaidpackagetemplatename, p.prepaidpackagetemplatename) AS ""PackageName"",
        NULL::text                     AS ""CloudLink"",
        NULL::text                     AS ""AccessCode""
    FROM sales s
    LEFT JOIN client_packages cp
        ON cp.iccid = s.iccid
       AND cp.templateid = CASE
            WHEN s.packageid ~ '^[0-9]+$' THEN s.packageid::bigint
            ELSE NULL
        END
    LEFT JOIN packages p
        ON p.prepaidpackagetemplateid = CASE
            WHEN s.packageid ~ '^[0-9]+$' THEN s.packageid::bigint
            ELSE NULL
        END
    WHERE s.id = @saleId AND s.resellerid = @resellerId
    LIMIT 1;";


            var share = await _db.QueryFirstOrDefaultAsync<EsimSaleShareResponse>(sql, new { saleId, resellerId });
            if (share == null)
                return null;

            share.QrCodeValue = BuildQrCodeValue(null, share.ActivationCode, share.SmdpServer);
            return share;
        }

        private async Task<string?> GetPackageNameByTemplateIdAsync(int templateId)
        {
            const string sql = @"
                SELECT prepaidpackagetemplatename
                FROM packages
                WHERE prepaidpackagetemplateid = @templateId
                LIMIT 1;";

            return await _db.QueryFirstOrDefaultAsync<string?>(sql, new { templateId });
        }

        public async Task<decimal> GetResellerBalance(int resellerId)
        {
            var getBalanceQuery = $@"SELECT balance FROM resellers WHERE id = @ResellerId";
            var balance = await _db.ExecuteScalarAsync<decimal>(getBalanceQuery, new { ResellerId = resellerId });
            return balance;
        }

        // ===============================
        // ADMIN TOPUP
        // ===============================
        public async Task TopupResellerAsync(
            int resellerId,
            decimal amount,
            string? method,
            string? reference,
            string? note,
            int createdByUserId)
        {
            using var tx = _db.BeginTransaction();

            await _db.ExecuteAsync(
                @"INSERT INTO reseller_topups
                  (resellerid, amount, method, reference, note, createdby_userid)
                  VALUES (@r,@a,@m,@ref,@n,@u)",
                new
                {
                    r = resellerId,
                    a = amount,
                    m = method,
                    @ref = reference,
                    n = note,
                    u = createdByUserId
                },
                tx);

            await _db.ExecuteAsync(
                "UPDATE resellers SET balance = balance + @a WHERE id=@r",
                new { a = amount, r = resellerId },
                tx);

            tx.Commit();
        }

        // =========================================================
        // ✅ GET TOPUP HISTORY (admin / reseller)
        // =========================================================
        public async Task<IEnumerable<object>> GetResellerTopupsAsync(
            int? resellerId = null,
            DateTime? from = null,
            DateTime? to = null,
            int limit = 100,
            int offset = 0)
        {
            if (limit < 1) limit = 1;
            if (limit > 500) limit = 500;
            if (offset < 0) offset = 0;

            var sql = @"
                SELECT 
                    t.id,
                    t.resellerid,
                    r.name AS resellername,
                    t.amount,
                    t.method,
                    t.reference,
                    t.note,
                    t.createdby_userid,
                    u.username AS createdby,
                    t.createdat
                FROM reseller_topups t
                INNER JOIN resellers r ON r.id = t.resellerid
                LEFT JOIN users u ON u.id = t.createdby_userid
                WHERE t.resellerid = COALESCE(@rid::int, t.resellerid)
                  AND t.createdat >= COALESCE(@from::timestamptz, '-infinity'::timestamptz)
                  AND t.createdat <= COALESCE(@to::timestamptz, 'infinity'::timestamptz)
                ORDER BY t.createdat DESC, t.id DESC
                LIMIT @l OFFSET @o;
            ";

            return await _db.QueryAsync<object>(sql, new
            {
                rid = resellerId,
                from,
                to,
                l = limit,
                o = offset
            });
        }

        // =========================================================
        // ✅ SALES HISTORY (reseller)
        // =========================================================
        public async Task<IEnumerable<object>> GetResellerSalesAsync(
            int resellerId,
            DateTime? from = null,
            DateTime? to = null,
            int limit = 100,
            int offset = 0)
        {
            if (limit < 1) limit = 1;
            if (limit > 500) limit = 500;
            if (offset < 0) offset = 0;

            var sql = @"
WITH last_email_per_iccid AS (
    SELECT DISTINCT ON (sx.iccid)
        sx.iccid,
        NULLIF(btrim(sx.email), '') AS email
    FROM sales sx
    WHERE sx.resellerid = @rid
      AND sx.iccid IS NOT NULL
      AND NULLIF(btrim(sx.email), '') IS NOT NULL
    ORDER BY sx.iccid, sx.entrydate DESC, sx.id DESC
)
SELECT 
    s.id,
    s.resellerid,
    s.packageid,
    s.price,
    s.email,
    COALESCE(NULLIF(btrim(s.email), ''), le.email) AS display_email,
    s.entrydate,
    s.generatedid,
    s.iccid,
    s.subscriberid
FROM sales s
LEFT JOIN last_email_per_iccid le ON le.iccid = s.iccid
WHERE s.resellerid = @rid
  AND s.entrydate >= COALESCE(@from::timestamptz, '-infinity'::timestamptz)
  AND s.entrydate <= COALESCE(@to::timestamptz, 'infinity'::timestamptz)
ORDER BY s.entrydate DESC, s.id DESC
LIMIT @l OFFSET @o;
";


            return await _db.QueryAsync<object>(sql, new
            {
                rid = resellerId,
                from,
                to,
                l = limit,
                o = offset
            });
        }

// =========================================================
// ✅ ADMIN: GET RESELLERS LIST (table)
// Returns: id, name, firstName, lastName, username, email, balance,
//          stockAccountId, salesAccountId, showPrices, isEsimReseller, isAdmin
// =========================================================
public async Task<IEnumerable<object>> GetResellersForAdminAsync()
{
    const string sql = @"
        SELECT
            r.id                          AS ""id"",
            r.name                        AS ""name"",
            COALESCE(u.firstname, '')     AS ""firstName"",
            COALESCE(u.lastname, '')      AS ""lastName"",
            COALESCE(u.username, '')      AS ""username"",
            COALESCE(u.email, '')         AS ""email"",
            COALESCE(r.balance, 0)        AS ""balance"",
            r.stockaccountid              AS ""stockAccountId"",
            r.salesaccountid              AS ""salesAccountId"",
            COALESCE(r.showprices, false) AS ""showPrices"",
            COALESCE(r.isesimreseller, false) AS ""isEsimReseller"",
            COALESCE(u.isadmin, false)    AS ""isAdmin"",

            -- reseller profile fields
            rp.businessname       AS ""businessName"",
            rp.registrationnumber AS ""registrationNumber"",
            rp.vatnumber          AS ""vatNumber"",
            rp.country            AS ""country"",
            rp.city               AS ""city"",
            rp.address            AS ""address"",
            rp.phone              AS ""phone"",
            rp.website            AS ""website"",
            rp.email              AS ""profileEmail""

        FROM resellers r
        LEFT JOIN users u ON u.id = r.userid
        LEFT JOIN reseller_profiles rp ON rp.resellerid = r.id
        ORDER BY r.name ASC;
    ";

    return await _db.QueryAsync<object>(sql);
}

public async Task<int> GetUserIdByResellerIdAsync(int resellerId)
{
    return await _db.ExecuteScalarAsync<int>(
        "SELECT userid FROM resellers WHERE id = @resellerId;",
        new { resellerId }
    );
}





        // =========================================================
        // ✅ MY CLIENTS (reseller) - reads from client_packages
        // =========================================================
        public async Task<IEnumerable<object>> GetMyClientsAsync(int resellerId, int limit = 20, int offset = 0)
        {
            if (limit <= 0) limit = 20;
            if (limit > 200) limit = 200;
            if (offset < 0) offset = 0;

            var sql = @"
WITH last_email_per_iccid AS (
    SELECT DISTINCT ON (s.iccid)
        s.iccid,
        NULLIF(btrim(s.email), '') AS email
    FROM sales s
    WHERE s.resellerid = @rid
      AND s.iccid IS NOT NULL
      AND NULLIF(btrim(s.email), '') IS NOT NULL
    ORDER BY s.iccid, s.entrydate DESC, s.id DESC
)
SELECT
    cp.iccid                      AS ""iccid"",
    le.email                      AS ""email"",
    cp.cost                       AS ""price"",
    cp.prepaidpackagetemplatename AS ""planName"",
    cp.tsassigned                 AS ""assignedDate"",
    cp.tsactivationutc            AS ""activationDate"",
    cp.tsexpirationutc            AS ""expiryDate"",
    cp.packgb                     AS ""packageGb"",
    cp.useddatabyte               AS ""usedDataByte"",
    cp.usedgb                     AS ""usedGb"",
    cp.activationcode             AS ""activationCode"",
    cp.smdpserver                 AS ""smdpServer""
FROM client_packages cp
LEFT JOIN last_email_per_iccid le ON le.iccid = cp.iccid
WHERE cp.resellerid = @rid
ORDER BY cp.tsassigned DESC NULLS LAST, cp.updatedat DESC
LIMIT @l OFFSET @o;
";



            return await _db.QueryAsync<object>(sql, new
            {
                rid = resellerId,
                l = limit,
                o = offset
            });
        }

        public async Task<int?> GetResellerIdByUserIdAsync(int userId)
        {
            const string sql = @"SELECT id FROM resellers WHERE userid = @userId LIMIT 1;";
            return await _db.QueryFirstOrDefaultAsync<int?>(sql, new { userId });
        }

        // =========================================================
        // ✅ OCS -> DB sync for client_packages (by ICCID)
        // =========================================================
        private class OcsStatus
        {
            public int code { get; set; }
            public string msg { get; set; } = "";
        }

        private class OcsListSubscriberPrepaidPackagesRoot
        {
            public OcsStatus status { get; set; } = new();
            public OcsListSubscriberPrepaidPackages listSubscriberPrepaidPackages { get; set; } = new();
        }

        private class OcsListSubscriberPrepaidPackages
        {
            public List<OcsSubscriberPackage> packages { get; set; } = new();
        }

        private class OcsSubscriberPackage
        {
            public long? templateId { get; set; }
            public decimal? cost { get; set; }
            public long? pckdatabyte { get; set; }
            public string? tsassigned { get; set; }
            public string? tsactivationutc { get; set; }
            public string? tsexpirationutc { get; set; }
            public OcsPackageTemplate? packageTemplate { get; set; }
        }

        private class OcsPackageTemplate
        {
            public long? prepaidpackagetemplateid { get; set; }
            public string? prepaidpackagetemplatename { get; set; }
        }

        private static DateTimeOffset? ParseOcsDate(string? v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            if (DateTimeOffset.TryParse(v, out var dto)) return dto;
            return null;
        }

public async Task SyncClientPackagesByIccidAsync(string iccid, int resellerId)
{
    if (string.IsNullOrWhiteSpace(iccid)) return;

    // 1) getSingleSubscriber -> activationCode + smdpServer (from getSingleSubscriber.sim.*)
    string? activationCode = null;
    string? smdpServer = null;

    try
    {
        var gssReq = new RestRequest("", Method.Post);
        gssReq.AddJsonBody(new
        {
            getSingleSubscriber = new
            {
                iccid,
                withSimInfo = true
            }
        });

        var gssRaw = await _client.ExecuteAsync(gssReq);
        if (gssRaw.IsSuccessful && !string.IsNullOrWhiteSpace(gssRaw.Content))
        {
            using var doc = JsonDocument.Parse(gssRaw.Content);
            var root = doc.RootElement;

            if (root.TryGetProperty("status", out var st) &&
                st.TryGetProperty("code", out var codeEl) &&
                codeEl.ValueKind == JsonValueKind.Number &&
                codeEl.GetInt32() == 0 &&
                root.TryGetProperty("getSingleSubscriber", out var gss))
            {
                // IMPORTANT: in your real response, activationCode/smdpServer are under getSingleSubscriber.sim.*
                if (gss.TryGetProperty("sim", out var sim) && sim.ValueKind == JsonValueKind.Object)
                {
                    if (sim.TryGetProperty("activationCode", out var ac) && ac.ValueKind == JsonValueKind.String)
                        activationCode = ac.GetString();

                    if (sim.TryGetProperty("smdpServer", out var ss) && ss.ValueKind == JsonValueKind.String)
                        smdpServer = ss.GetString();
                }

                // fallback (some providers put it at top)
                if (string.IsNullOrWhiteSpace(activationCode) &&
                    gss.TryGetProperty("activationCode", out var ac2) && ac2.ValueKind == JsonValueKind.String)
                    activationCode = ac2.GetString();

                if (string.IsNullOrWhiteSpace(smdpServer) &&
                    gss.TryGetProperty("smdpServer", out var ss2) && ss2.ValueKind == JsonValueKind.String)
                    smdpServer = ss2.GetString();
            }
        }
    }
    catch
    {
        // ignore parsing errors
    }

    // 2) listSubscriberPrepaidPackages -> package rows (plan/dates/bytes)
    var listReq = new RestRequest("", Method.Post);
    listReq.AddJsonBody(new
    {
        listSubscriberPrepaidPackages = new
        {
            iccid
        }
    });

    var listRes = await _client.ExecuteAsync<OcsListSubscriberPrepaidPackagesRoot>(listReq);
    if (!listRes.IsSuccessful || listRes.Data?.status?.code != 0) return;

    var packages = listRes.Data.listSubscriberPrepaidPackages?.packages ?? new List<OcsSubscriberPackage>();
    if (packages.Count == 0) return;

    // ✅ IMPORTANT: do NOT overwrite activationcode/smdpserver with NULL/empty if we didn’t get them.
    // We use COALESCE to keep existing DB values.
    const string upsertSql = @"
INSERT INTO client_packages (
    resellerid,
    iccid,
    templateid,
    prepaidpackagetemplatename,
    cost,
    pckdatabyte,
    packgb,
    tsassigned,
    tsactivationutc,
    tsexpirationutc,
    activationcode,
    smdpserver
)
VALUES (
    @resellerId,
    @iccid,
    @templateId,
    @planName,
    @cost,
    @pckDataByte,
    ROUND(@pckDataByte / 1024.0 / 1024.0 / 1024.0, 2),
    @tsAssigned,
    @tsActivationUtc,
    @tsExpirationUtc,
    @activationCode,
    @smdpServer
)
ON CONFLICT (iccid, templateid)
DO UPDATE SET
    prepaidpackagetemplatename = EXCLUDED.prepaidpackagetemplatename,
    cost            = EXCLUDED.cost,
    pckdatabyte     = EXCLUDED.pckdatabyte,
    packgb          = EXCLUDED.packgb,
    tsassigned      = EXCLUDED.tsassigned,
    tsactivationutc = EXCLUDED.tsactivationutc,
    tsexpirationutc = EXCLUDED.tsexpirationutc,

    activationcode  = COALESCE(NULLIF(EXCLUDED.activationcode,''), client_packages.activationcode),
    smdpserver      = COALESCE(NULLIF(EXCLUDED.smdpserver,''), client_packages.smdpserver),

    updatedat       = now();
";

    foreach (var p in packages)
    {
        var templateId =
            p.templateId
            ?? p.packageTemplate?.prepaidpackagetemplateid
            ?? 0;

        if (templateId <= 0) continue;

        var planName = p.packageTemplate?.prepaidpackagetemplatename;

        await _db.ExecuteAsync(upsertSql, new
        {
            resellerId,
            iccid,
            templateId,
            planName,
            cost = p.cost,
            pckDataByte = p.pckdatabyte ?? 0,
            tsAssigned = ParseOcsDate(p.tsassigned),
            tsActivationUtc = ParseOcsDate(p.tsactivationutc),
            tsExpirationUtc = ParseOcsDate(p.tsexpirationutc),
            activationCode,
            smdpServer
        });
    }
}
public async Task<string?> GetPasswordHashByUserIdAsync(int userId)
{
    const string sql = @"SELECT password FROM users WHERE id = @userId LIMIT 1;";
    return await _db.QueryFirstOrDefaultAsync<string?>(sql, new { userId });
}

public async Task UpdatePasswordHashByUserIdAsync(int userId, string newPasswordHash)
{
    const string sql = @"UPDATE users SET password = @pwd WHERE id = @userId;";
    await _db.ExecuteAsync(sql, new { userId, pwd = newPasswordHash });
}
public async Task<ResellerProfileDto?> GetResellerProfileAsync(int resellerId)
{
    const string sql = @"
        SELECT
            resellerid         AS ""ResellerId"",
            businessname       AS ""BusinessName"",
            registrationnumber AS ""RegistrationNumber"",
            vatnumber          AS ""VatNumber"",
            country            AS ""Country"",
            city               AS ""City"",
            address            AS ""Address"",
            phone              AS ""Phone"",
            email              AS ""Email"",
            website            AS ""Website"",
            createdat          AS ""CreatedAt"",
            updatedat          AS ""UpdatedAt""
        FROM reseller_profiles
        WHERE resellerid = @resellerId
        LIMIT 1;
    ";

    return await _db.QueryFirstOrDefaultAsync<ResellerProfileDto>(sql, new { resellerId });
}

public async Task UpsertResellerProfileAsync(int resellerId, UpsertResellerProfileRequest req)
{
    const string sql = @"
        INSERT INTO reseller_profiles
        (
            resellerid,
            businessname,
            registrationnumber,
            vatnumber,
            country,
            city,
            address,
            phone,
            email,
            website
        )
        VALUES
        (
            @resellerId,
            @BusinessName,
            @RegistrationNumber,
            @VatNumber,
            @Country,
            @City,
            @Address,
            @Phone,
            @Email,
            @Website
        )
        ON CONFLICT (resellerid)
        DO UPDATE SET
            businessname       = EXCLUDED.businessname,
            registrationnumber = EXCLUDED.registrationnumber,
            vatnumber          = EXCLUDED.vatnumber,
            country            = EXCLUDED.country,
            city               = EXCLUDED.city,
            address            = EXCLUDED.address,
            phone              = EXCLUDED.phone,
            email              = EXCLUDED.email,
            website            = EXCLUDED.website,
            updatedat          = now();
    ";

    await _db.ExecuteAsync(sql, new
    {
        resellerId,
        req.BusinessName,
        req.RegistrationNumber,
        req.VatNumber,
        req.Country,
        req.City,
        req.Address,
        req.Phone,
        req.Email,
        req.Website
    });
}

    }
    
}

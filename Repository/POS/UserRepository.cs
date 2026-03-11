using System;
using System.Data;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dapper;
using RestSharp;
using teltripAPI.Models.POS.User;
using teltripAPI.Models.ResellerAccount;
using static teltripAPI.Models.ResellerAccount.ResellerAccountResponse;

namespace teltripAPI.Repository.POS
{
    public class UserRepository
    {
        private readonly IDbConnection _db;
        private readonly RestClient _client;

        public UserRepository(IDbConnection db)
        {
            _db = db;
            _client = new RestClient(new RestClientOptions(AppConfigurations.ESIMVaultAPI));
        }

        // =========================
        // GET USER BY USERNAME / EMAIL
        // =========================
        public async Task<User?> GetByUsernameAsync(string username)
        {
            username = (username ?? string.Empty).Trim();

            const string sql = @"
                SELECT
                    u.id             AS ""UserId"",
                    u.firstname      AS ""FirstName"",
                    u.lastname       AS ""LastName"",
                    u.username       AS ""Username"",
                    u.password       AS ""Password"",
                    u.isadmin        AS ""IsAdmin"",
                    u.email          AS ""Email"",
                    u.force_password_change AS ""ForcePasswordChange"",
                    r.id             AS ""ResellerId"",
                    r.stockaccountid AS ""StockAccountId"",
                    r.salesaccountid AS ""SalesAccountId"",
                    r.isesimreseller AS ""IsEsimReseller"",
                    r.showprices     AS ""ShowPrices""
                FROM public.users u
                LEFT JOIN public.resellers r ON u.id = r.userid
                WHERE LOWER(u.username) = LOWER(@Username)
                   OR LOWER(u.email)    = LOWER(@Username)
                LIMIT 1;
            ";

            return await _db.QueryFirstOrDefaultAsync<User>(sql, new { Username = username });
        }

        // =========================
        // CREATE USER
        // =========================
        public async Task<int> CreateUserAsync(User user)
        {
            using var tx = _db.BeginTransaction();

            try
            {
                if (!user.IsAdmin &&
                    (user.StockAccountId == null || user.SalesAccountId == null ||
                     user.StockAccountId == 0 || user.SalesAccountId == 0))
                {
                    throw new Exception("StockAccountId and SalesAccountId are required for resellers");
                }

                var exists = await _db.QueryFirstOrDefaultAsync<int?>(
                    "SELECT id FROM users WHERE username = @Username;",
                    new { user.Username },
                    tx);

                if (exists != null)
                    throw new Exception("Username already exists");

                var emailExists = await _db.QueryFirstOrDefaultAsync<int?>(
                    "SELECT id FROM users WHERE email = @Email;",
                    new { user.Email },
                    tx);

                if (emailExists != null)
                    throw new Exception("Email already exists");

                const string insertUserSql = @"
                    INSERT INTO users (firstname, lastname, username, password, isadmin, email)
                    VALUES (@FirstName, @LastName, @Username, @Password, @IsAdmin, @Email)
                    RETURNING id;
                ";

                var userId = await _db.ExecuteScalarAsync<int>(insertUserSql, user, tx);

                if (!user.IsAdmin)
                {
                    const string insertResellerSql = @"
                        INSERT INTO resellers
                        (stockaccountid, salesaccountid, name, userid, balance, isesimreseller)
                        VALUES
                        (@StockAccountId, @SalesAccountId, @Name, @UserId, @Balance, @IsEsimReseller);
                    ";

                    await _db.ExecuteAsync(insertResellerSql, new
                    {
                        user.StockAccountId,
                        user.SalesAccountId,
                        Name = user.Username,
                        UserId = userId,
                        user.Balance,
                        user.IsEsimReseller
                    }, tx);
                }

                tx.Commit();
                return userId;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // =========================
        // UPDATE USER
        // =========================
        public async Task UpdateUserAsync(User user)
        {
            using var tx = _db.BeginTransaction();

            try
            {
                const string updateUserSql = @"
                    UPDATE users
                    SET firstname = @FirstName,
                        lastname  = @LastName,
                        username  = @Username,
                        isadmin   = @IsAdmin,
                        email     = @Email
                    WHERE id = @UserId;
                ";

                await _db.ExecuteAsync(updateUserSql, user, tx);

                if (!string.IsNullOrWhiteSpace(user.Password))
                {
                    await _db.ExecuteAsync(
                        "UPDATE users SET password = @Password WHERE id = @UserId;",
                        new { user.Password, user.UserId },
                        tx);
                }

                if (!user.IsAdmin)
                {
                    const string updateResellerSql = @"
                        UPDATE resellers
                        SET stockaccountid = @StockAccountId,
                            salesaccountid = @SalesAccountId,
                            name = @Name,
                            balance = @Balance,
                            isesimreseller = @IsEsimReseller
                        WHERE userid = @UserId;
                    ";

                    await _db.ExecuteAsync(updateResellerSql, new
                    {
                        user.StockAccountId,
                        user.SalesAccountId,
                        Name = user.Username,
                        user.Balance,
                        user.IsEsimReseller,
                        user.UserId
                    }, tx);
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        // =========================
        // PASSWORD HELPERS (CHANGE PASSWORD)
        // =========================
        public async Task<string?> GetPasswordHashByUserIdAsync(int userId)
        {
            return await _db.QueryFirstOrDefaultAsync<string?>(
                "SELECT password FROM users WHERE id = @UserId;",
                new { UserId = userId });
        }

        public async Task<bool> UpdatePasswordHashByUserIdAsync(int userId, string newHash)
        {
            var rows = await _db.ExecuteAsync(
                "UPDATE users SET password = @Password WHERE id = @UserId;",
                new { Password = newHash, UserId = userId });

            return rows > 0;
        }
        public async Task<bool> SetForcePasswordChangeAsync(int userId, bool value)
{
    var rows = await _db.ExecuteAsync(
        "UPDATE public.users SET force_password_change = @Value WHERE id = @UserId;",
        new { UserId = userId, Value = value });

    return rows > 0;
}


        // =========================
        // LIST RESELLERS
        // =========================
        public async Task<List<User>> GetResellers()
        {
            const string sql = @"
                SELECT
                    r.id resellerid,
                    u.id userid,
                    u.firstname,
                    u.lastname,
                    u.username,
                    u.email,
                    r.stockaccountid,
                    r.salesaccountid,
                    r.isesimreseller,
                    r.balance,
                FROM resellers r
                INNER JOIN users u ON r.userid = u.id
                WHERE u.isadmin = false
                ORDER BY r.id DESC;
            ";

            return (await _db.QueryAsync<User>(sql)).AsList();
        }

        // =========================
        // GET ACCOUNTS (OCS)
        // =========================
        public async Task<List<Account>> GetAccounts()
        {
            var request = new RestRequest("", Method.Post);
            request.AddJsonBody(new
            {
                listResellerAccount = new { resellerId = 834 }
            });

            var response = await _client.ExecuteAsync<ResellerAccountResponse>(request);

            if (!response.IsSuccessful || response.Data == null || response.Data.status.code != 0)
                throw new Exception("Failed to fetch reseller accounts");

            return response.Data.listResellerAccount.reseller[0].account;
        }
    }
}

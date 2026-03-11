using Dapper;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;

namespace teltripAPI.Repository.POS
{
    public class NotificationRepository
    {
        private readonly IDbConnection _db;

        public NotificationRepository(IDbConnection db)
        {
            _db = db;
        }

        public async Task<bool> HasNewNotifications(int userId)
        {
            const string sql = @"
                SELECT EXISTS (
                  SELECT 1
                  FROM public.notifications n
                  WHERE n.created_at > COALESCE(
                    (SELECT notifications_last_seen_at
                     FROM public.resellers
                     WHERE userid = @UserId),
                    TIMESTAMPTZ '1970-01-01'
                  )
                );
            ";

            return await _db.ExecuteScalarAsync<bool>(sql, new { UserId = userId });
        }

        public async Task<IEnumerable<NotificationItem>> GetLatest(int limit = 50)
        {
            const string sql = @"
                SELECT id, title, body, type, created_at
                FROM public.notifications
                ORDER BY created_at DESC
                LIMIT @Limit;
            ";

            return await _db.QueryAsync<NotificationItem>(sql, new { Limit = limit });
        }

        public async Task<int> MarkSeen(int userId)
        {
            const string sql = @"
                UPDATE public.resellers
                SET notifications_last_seen_at = now()
                WHERE userid = @UserId;
            ";

            return await _db.ExecuteAsync(sql, new { UserId = userId });
        }

        public async Task<long> Create(string title, string body, string type = "info")
        {
            const string sql = @"
                INSERT INTO public.notifications (title, body, type)
                VALUES (@Title, @Body, @Type)
                RETURNING id;
            ";

            return await _db.ExecuteScalarAsync<long>(sql, new { Title = title, Body = body, Type = type });
        }

        public class NotificationItem
        {
            public long Id { get; set; }
            public string Title { get; set; } = "";
            public string Body { get; set; } = "";
            public string Type { get; set; } = "info";

            // Dapper maps created_at -> Created_At reliably
            public DateTimeOffset Created_At { get; set; }
        }
    }
}

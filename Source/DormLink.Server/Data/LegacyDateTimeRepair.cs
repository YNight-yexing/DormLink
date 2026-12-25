using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DormLink.Server.Data;

public static class LegacyDateTimeRepair
{
    // 历史库中同时存在 ISO 文本与 EF 二进制整数时间；统一改为 ISO 文本。
    private static readonly (string Table, string Column)[] Columns =
    [
        ("Buildings", "CreatedAt"), ("Dorms", "CreatedAt"), ("Users", "CreatedAt"),
        ("Users", "MoveInDate"), ("Announcements", "PublishedAt"), ("AnnouncementReads", "ReadAt"),
        ("RepairOrders", "CreatedAt"), ("RepairOrders", "UpdatedAt"),
        ("RepairProgress", "CreatedAt"), ("Feedbacks", "CreatedAt"), ("Feedbacks", "RepliedAt"),
        ("Violations", "OccurredAt"), ("Violations", "CreatedAt"),
        ("PublicAffairs", "PublishedAt"), ("PublicAffairs", "Deadline"), ("PublicAffairs", "CompletedAt"),
        ("PublicExpenses", "SpentAt"), ("PublicExpenses", "CreatedAt"),
        ("PublicExpenseAllocations", "SettledAt"),
        ("DormMoments", "PublishedAt"), ("DormMoments", "UpdatedAt"),
        ("RotationPlans", "CreatedAt"), ("RotationTasks", "CompletedAt"),
        ("SharedResources", "CreatedAt"), ("SharedResources", "UpdatedAt"),
        ("StudentNotices", "CreatedAt"), ("StudentNotices", "ReadAt")
    ];

    public static async Task NormalizeAsync(DormLinkDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var close = connection.State != ConnectionState.Open;
        if (close) await connection.OpenAsync();
        try
        {
            var converter = new DateTimeOffsetToBinaryConverter();
            foreach (var (table, column) in Columns)
            {
                var oldValues = new List<(long RowId, string Value)>();
                using (var select = connection.CreateCommand())
                {
                    select.CommandText = $"SELECT rowid, \"{column}\" FROM \"{table}\" WHERE \"{column}\" IS NOT NULL";
                    using var reader = await select.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        var raw = Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture)!;
                        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var binary))
                        {
                            var parsed = (DateTimeOffset)converter.ConvertFromProvider(binary)!;
                            oldValues.Add((reader.GetInt64(0), parsed.ToString("O", CultureInfo.InvariantCulture)));
                        }
                        else if (!DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind, out _))
                            throw new InvalidDataException($"旧数据库 {table}.{column} 含无法解析的时间：{raw}");
                    }
                }
                foreach (var (rowId, value) in oldValues)
                {
                    using var update = connection.CreateCommand();
                    update.CommandText = $"UPDATE \"{table}\" SET \"{column}\" = @value WHERE rowid = @rowId";
                    var valueParam = update.CreateParameter(); valueParam.ParameterName = "@value"; valueParam.Value = value;
                    var rowParam = update.CreateParameter(); rowParam.ParameterName = "@rowId"; rowParam.Value = rowId;
                    update.Parameters.Add(valueParam); update.Parameters.Add(rowParam);
                    await update.ExecuteNonQueryAsync();
                }
            }
        }
        finally { if (close) await connection.CloseAsync(); }
    }
}

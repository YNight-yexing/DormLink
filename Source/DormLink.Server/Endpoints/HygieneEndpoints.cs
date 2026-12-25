using System.Text.Json;
using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Endpoints;

public static class HygieneEndpoints
{
    public static void MapHygiene(this WebApplication app)
    {
        app.MapGet("/api/admin/hygiene", (DormLinkDbContext db, CurrentUserService identity) => List(db, identity, true));
        app.MapGet("/api/student/hygiene", (DormLinkDbContext db, CurrentUserService identity) => List(db, identity, false));
        app.MapGet("/api/student/hygiene/pending-count", PendingCount);
        app.MapPost("/api/admin/hygiene", Publish).WithMetadata(new DisableRequestSizeLimitAttribute());
        app.MapDelete("/api/admin/hygiene/{id:guid}", Delete);
        app.MapPost("/api/student/hygiene/{id:guid}/complete", Complete).WithMetadata(new DisableRequestSizeLimitAttribute());
        app.MapPost("/api/student/hygiene/read", async (Guid[] ids, DormLinkDbContext db, CurrentUserService identity) =>
        {
            var student = await identity.RequireAsync(UserRole.Student);
            var now = DateTimeOffset.UtcNow;
            await db.StudentNotices.Where(x => x.RecipientId == student.Id && x.RelatedType == "hygiene" &&
                x.RelatedId.HasValue && ids.Contains(x.RelatedId.Value) && !x.IsRead)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true).SetProperty(x => x.ReadAt, now));
            return Results.NoContent();
        });
    }

    private static async Task<int> PendingCount(DormLinkDbContext db, CurrentUserService identity)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        return await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS Value FROM HygieneRecords
            WHERE DormId = {student.DormId} AND CompletedAt IS NULL
            """).SingleAsync();
    }

    private static async Task<HygieneItem[]> List(DormLinkDbContext db, CurrentUserService identity, bool admin)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var rows = await db.Database.SqlQuery<Row>($"""
            SELECT h.*, d.RoomNumber AS Room FROM HygieneRecords h JOIN Dorms d ON h.DormId = d.Id
            WHERE ({admin} AND d.BuildingId = {user.BuildingId}) OR (NOT {admin} AND h.DormId = {user.DormId})
            """).ToArrayAsync();
        return rows.Select(x => new HygieneItem(x.Id, x.DormId, x.Room, x.Title, x.Content,
            DateTimeOffset.Parse(x.At, System.Globalization.CultureInfo.InvariantCulture),
            JsonSerializer.Deserialize<string[]>(x.Images) ?? [],
            x.Due is null ? null : DateOnly.ParseExact(x.Due, "yyyy-MM-dd"),
            x.CompletedAt is null ? null : DateTimeOffset.Parse(x.CompletedAt), x.Note,
            x.AfterImages is null ? [] : JsonSerializer.Deserialize<string[]>(x.AfterImages) ?? [],
            x.CompletedAt is null && x.Due is not null && DateOnly.ParseExact(x.Due, "yyyy-MM-dd") < Today()))
            .OrderByDescending(x => admin && x.Overdue).ThenByDescending(x => x.At).ToArray();
    }

    private static async Task<IResult> Publish(PublishHygiene request, DormLinkDbContext db,
        CurrentUserService identity, StudentNoticeService notices)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var dorm = CurrentUserService.Found(await db.Dorms.FindAsync(request.DormId));
        CurrentUserService.Require(dorm.BuildingId == manager.BuildingId, 403, "只能向负责的宿舍发布整改。");
        var title = request.Title?.Trim();
        var content = request.Content?.Trim();
        CurrentUserService.Require(title is { Length: > 0 and <= 100 } && content is { Length: > 0 and <= 3000 },
            400, "请填写整改事项和内容，标题最多100字，内容最多3000字。");
        var images = request.Images ?? [];
        CurrentUserService.Require(request.Due is { } due && due >= Today(), 400, "请选择今天或之后的整改截止日期。");
        var dueText = request.Due!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        CurrentUserService.Require(images.Length <= 5 && images.All(IsImage), 400, "最多上传5张 PNG/JPEG 图片。");
        var id = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow.ToString("O");
        var json = JsonSerializer.Serialize(images);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO HygieneRecords (Id, DormId, Title, Content, At, Images, Due)
            VALUES ({id}, {dorm.Id}, {title}, {content}, {at}, {json}, {dueText})
            """);
        await notices.QueueDormAsync(dorm.Id, NotificationType.Hygiene, "卫生整改", title!, "hygiene", id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.StatusCode(201);
    }

    private static DateOnly Today() => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).Date);

    private static async Task<IResult> Complete(Guid id, CompleteHygiene request, DormLinkDbContext db, CurrentUserService identity, StudentNoticeService notices)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var note = request.Note?.Trim();
        var images = request.Images ?? [];
        CurrentUserService.Require(images.Length is >= 1 and <= 5 && images.All(IsImage), 400,
            "请上传1至5张 PNG/JPEG 格式的整改后图片。");
        CurrentUserService.Require(note is null || note.Length <= 1000, 400, "备注最多1000字。");
        var json = JsonSerializer.Serialize(images);
        var at = DateTimeOffset.UtcNow.ToString("O");
        await using var tx = await db.Database.BeginTransactionAsync();
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE HygieneRecords SET CompletedAt = {at}, Note = {note}, AfterImages = {json}
            WHERE Id = {id} AND DormId = {student.DormId} AND CompletedAt IS NULL
            """);
        CurrentUserService.Require(changed == 1, 409, "事项已完成、已删除或不属于本宿舍。");
        await notices.QueueManagersAsync(student.BuildingId, NotificationType.Hygiene, "卫生整改已提交", student.Name + " 提交了整改结果", "hygiene", id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Delete(Guid id, DormLinkDbContext db, CurrentUserService identity)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        await using var tx = await db.Database.BeginTransactionAsync();
        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM HygieneRecords WHERE Id = {id}
            AND DormId IN (SELECT Id FROM Dorms WHERE BuildingId = {manager.BuildingId})
            """);
        CurrentUserService.Require(changed == 1, 404, "事项不存在或不在管理范围内。");
        await db.StudentNotices.Where(x => x.RelatedType == "hygiene" && x.RelatedId == id).ExecuteDeleteAsync();
        await tx.CommitAsync();
        return Results.NoContent();
    }

    private static bool IsImage(string? value)
    {
        if (value is null) return false;
        var png = value.StartsWith("data:image/png;base64,", StringComparison.Ordinal);
        if (!png && !value.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal)) return false;
        try
        {
            var data = Convert.FromBase64String(value[(value.IndexOf(',') + 1)..]);
            return data.AsSpan().StartsWith(png
                ? new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 } : new byte[] { 255, 216, 255 });
        }
        catch (FormatException) { return false; }
    }

    private sealed record Row(Guid Id, Guid DormId, string Room, string Title, string Content, string At, string Images,
        string? Due, string? CompletedAt, string? Note, string? AfterImages);
}

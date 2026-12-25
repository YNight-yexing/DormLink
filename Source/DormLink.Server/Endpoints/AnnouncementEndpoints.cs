using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public static class AnnouncementEndpoints
{
    public static void MapAnnouncementEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin/announcements").WithTags("Announcements");
        admin.MapGet("/", async (AnnouncementService s) => Results.Ok(await s.ListAsync(true)));
        admin.MapGet("/{id:guid}", async (Guid id, AnnouncementService s) => Results.Ok(await s.DetailAsync(id, true)));
        admin.MapGet("/{id:guid}/reads", async (Guid id, AnnouncementService s) => Results.Ok(await s.ReadsAsync(id)));
        admin.MapPost("/", async (PublishAnnouncementRequest request, AnnouncementService s) =>
        { var item = await s.PublishAsync(request); return Results.Created($"/api/admin/announcements/{item.Announcement.Id}", item); });
        admin.MapDelete("/{id:guid}", async (Guid id, AnnouncementService s) => { await s.DeleteAsync(id); return Results.NoContent(); });
        var student = app.MapGroup("/api/student/announcements").WithTags("Announcements");
        student.MapGet("/", async (AnnouncementService s) => Results.Ok(await s.ListAsync(false)));
        student.MapGet("/{id:guid}", async (Guid id, AnnouncementService s) => Results.Ok(await s.DetailAsync(id, false)));
        student.MapPost("/{id:guid}/read", async (Guid id, AnnouncementService s) => { await s.ReadAsync(id); return Results.NoContent(); });
    }
}

using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public sealed record RepairNote(string Note);

public static class RepairEndpoints
{
    public static void MapRepairEndpoints(this WebApplication app)
    {
        var student = app.MapGroup("/api/student/repairs").WithTags("Repairs");
        student.MapGet("/", async (RepairService s) => Results.Ok(await s.ListAsync(false, null, null, null, null)));
        student.MapGet("/{id:guid}", async (Guid id, RepairService s) => Results.Ok(await s.DetailAsync(id, false)));
        student.MapPost("/", async (CreateRepairRequest request, RepairService s) =>
        { var item = await s.CreateAsync(request); return Results.Created($"/api/student/repairs/{item.Order.Id}", item); });
        student.MapDelete("/{id:guid}", async (Guid id, RepairService s) => { await s.DeleteAsync(id); return Results.NoContent(); });
        var admin = app.MapGroup("/api/admin/repairs").WithTags("Repairs");
        admin.MapGet("/", async (RepairService s, RepairStatus? status, RepairUrgency? priority, string? room, string? sort) =>
            Results.Ok(await s.ListAsync(true, status, priority, room, sort)));
        admin.MapGet("/{id:guid}", async (Guid id, RepairService s) => Results.Ok(await s.DetailAsync(id, true)));
        admin.MapPost("/{id:guid}/accept", async (Guid id, RepairService s) => Results.Ok(await s.AcceptAsync(id, null)));
        admin.MapPost("/{id:guid}/progress", async (Guid id, RepairNote note, RepairService s) => Results.Ok(await s.ProgressAsync(id, note.Note)));
        admin.MapPost("/{id:guid}/complete", async (Guid id, RepairService s) => Results.Ok(await s.CompleteAsync(id, null)));
    }
}

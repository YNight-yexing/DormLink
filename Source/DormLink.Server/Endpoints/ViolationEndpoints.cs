using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public static class ViolationEndpoints
{
    public static void MapViolationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/violations").WithTags("Violations");
        group.MapGet("/", async (ViolationService s, string? room, string? type, ViolationStatus? status) => Results.Ok(await s.ListAsync(room, type, status)));
        group.MapGet("/{id:guid}", async (Guid id, ViolationService s) => Results.Ok(await s.DetailAsync(id)));
        group.MapPost("/", async (CreateViolationRequest request, ViolationService s) =>
        { var item = await s.CreateAsync(request); return Results.Created($"/api/admin/violations/{item.Id}", item); });
        group.MapPut("/{id:guid}", async (Guid id, UpdateViolationRequest request, ViolationService s) => Results.Ok(await s.UpdateAsync(id, request)));
        group.MapDelete("/{id:guid}", async (Guid id, ViolationService s) => { await s.DeleteAsync(id); return Results.NoContent(); });
    }
}

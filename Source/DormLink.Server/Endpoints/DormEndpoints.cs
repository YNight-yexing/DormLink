using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public static class DormEndpoints
{
    public static void MapDormEndpoints(this WebApplication app)
    {
        app.MapGet("/api/student/dorm", async (DormManagementService service) => Results.Ok(await service.MyDormAsync())).WithTags("Student Dorm");
        var group = app.MapGroup("/api/admin").WithTags("Admin Dorm");
        group.MapGet("/dorms", async (DormManagementService service, string? room, int? floor) => Results.Ok(await service.ListAsync(room, floor)));
        group.MapPost("/dorms", async (CreateDormRequest request, DormManagementService service) =>
        { var dorm = await service.CreateAsync(request); return Results.Created($"/api/admin/dorms/{dorm.Id}", dorm); });
        group.MapPost("/dorms/batch", async (BatchCreateDormRequest request, DormManagementService service) =>
        { var dorms = await service.BatchCreateAsync(request); return Results.Created("/api/admin/dorms", dorms); });
        group.MapGet("/dorms/imports", async (DormManagementService service) => Results.Ok(await service.ImportHistoryAsync()));
        group.MapDelete("/dorms/imports/{id:guid}", async (Guid id, DormManagementService service) =>
        { await service.RevokeImportAsync(id); return Results.NoContent(); });
        group.MapGet("/dorms/{id:guid}", async (Guid id, DormManagementService service) => Results.Ok(await service.DetailAsync(id)));
        group.MapDelete("/dorms/{id:guid}", async (Guid id, DormManagementService service) =>
        { await service.DeleteAsync(id); return Results.NoContent(); });
        group.MapPost("/dorms/delete-batch", async (Guid[] ids, DormManagementService service) =>
        { await service.DeleteManyAsync(ids); return Results.NoContent(); });
        group.MapPut("/dorms/{id:guid}", async (Guid id, UpdateDormRequest request, DormManagementService service) => Results.Ok(await service.UpdateAsync(id, request)));
        group.MapPost("/dorms/{id:guid}/members", async (Guid id, CreateMemberRequest request, DormManagementService service) =>
            { var member = await service.AddAsync(id, request); return Results.Created($"/api/admin/students/{member.Id}", member); });
        group.MapPut("/students/{id:guid}", async (Guid id, UpdateMemberRequest request, DormManagementService service) => Results.Ok(await service.UpdateStudentAsync(id, request)));
        group.MapDelete("/students/{id:guid}/dorm", async (Guid id, DormManagementService service) =>
        { await service.RemoveAsync(id); return Results.NoContent(); });
        group.MapGet("/students", async (DormManagementService service, string? keyword, string? room) => Results.Ok(await service.StudentsAsync(keyword, room)));
        group.MapGet("/students/accounts", async (DormManagementService service) => Results.Ok(await service.StudentAccountsAsync()));
    }
}

using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public sealed record RotationEnabledRequest(bool Enabled);

public static class StudentInternalEndpoints
{
    public static void MapStudentInternalEndpoints(this WebApplication app)
    {
        var affairs = app.MapGroup("/api/student/affairs").WithTags("Student Affairs");
        affairs.MapGet("/", async (AffairStatus? status, PublicAffairService s) => Results.Ok(await s.ListAsync(status)));
        affairs.MapGet("/{id:guid}", async (Guid id, PublicAffairService s) => Results.Ok(await s.DetailAsync(id)));
        affairs.MapPost("/", async (AffairCreate request, PublicAffairService s) =>
        { var result = await s.CreateAsync(request); return Results.Created($"/api/student/affairs/{result.Id}", result); });
        affairs.MapPost("/{id:guid}/claim", async (Guid id, PublicAffairService s) => Results.Ok(await s.ClaimAsync(id)));
        affairs.MapPost("/{id:guid}/unclaim", async (Guid id, PublicAffairService s) => Results.Ok(await s.UnclaimAsync(id)));
        affairs.MapPost("/{id:guid}/complete", async (Guid id, AffairComplete request, PublicAffairService s) => Results.Ok(await s.CompleteAsync(id, request)));
        affairs.MapPost("/{id:guid}/cancel", async (Guid id, PublicAffairService s) => Results.Ok(await s.CancelAsync(id)));

        var expenses = app.MapGroup("/api/student/expenses").WithTags("Student Expenses");
        expenses.MapGet("/", async (PublicExpenseService s) => Results.Ok(await s.ListAsync()));
        expenses.MapGet("/mine", async (PublicExpenseService s) => Results.Ok(await s.MineAsync()));
        expenses.MapGet("/members", async (PublicExpenseService s) => Results.Ok(await s.MembersAsync()));
        expenses.MapGet("/{id:guid}", async (Guid id, PublicExpenseService s) => Results.Ok(await s.DetailAsync(id)));
        expenses.MapPost("/", async (PublicExpenseCreate request, PublicExpenseService s) =>
        { var result = await s.CreateAsync(request); return Results.Created($"/api/student/expenses/{result.Id}", result); });
        expenses.MapPut("/{id:guid}", async (Guid id, PublicExpenseUpdate request, PublicExpenseService s) => Results.Ok(await s.UpdateAsync(id, request)));
        expenses.MapPost("/{id:guid}/shares/{shareId:guid}/settle", async (Guid id, Guid shareId, PublicExpenseService s) => Results.Ok(await s.SettleAsync(id, shareId)));
        expenses.MapDelete("/{id:guid}", async (Guid id, PublicExpenseService s) => { await s.DeleteAsync(id); return Results.NoContent(); });

        var moments = app.MapGroup("/api/student/moments").WithTags("Student Moments");
        moments.MapGet("/", async (DormContentService s) => Results.Ok(await s.MomentsAsync()));
        moments.MapGet("/{id:guid}", async (Guid id, DormContentService s) => Results.Ok(await s.MomentDetailAsync(id)));
        moments.MapPost("/", async (DormMomentCreate request, DormContentService s) =>
        { var result = await s.CreateMomentAsync(request); return Results.Created($"/api/student/moments/{result.Id}", result); });
        moments.MapPut("/{id:guid}", async (Guid id, DormMomentCreate request, DormContentService s) => Results.Ok(await s.UpdateMomentAsync(id, request)));
        moments.MapDelete("/{id:guid}", async (Guid id, DormContentService s) => { await s.DeleteMomentAsync(id); return Results.NoContent(); });

        var rotations = app.MapGroup("/api/student/rotations").WithTags("Student Rotations");
        rotations.MapGet("/", async (RotationPlanService s) => Results.Ok(await s.CurrentAsync()));
        rotations.MapGet("/{id:guid}", async (Guid id, RotationPlanService s) => Results.Ok(await s.DetailAsync(id)));
        rotations.MapPost("/", async (RotationPlanCreate request, RotationPlanService s) =>
        { var result = await s.CreateAsync(request); return Results.Created($"/api/student/rotations/{result.Id}", result); });
        rotations.MapPut("/{id:guid}", async (Guid id, RotationPlanCreate request, RotationPlanService s) => Results.Ok(await s.ReplaceAsync(id, request)));
        rotations.MapPost("/{id:guid}/enabled", async (Guid id, RotationEnabledRequest request, RotationPlanService s) => Results.Ok(await s.EnableAsync(id, request.Enabled)));
        rotations.MapPost("/{id:guid}/tasks/{taskId:guid}/complete", async (Guid id, Guid taskId, RotationPlanService s) => Results.Ok(await s.CompleteAsync(id, taskId)));
        rotations.MapDelete("/{id:guid}", async (Guid id, RotationPlanService s) => { await s.DeleteAsync(id); return Results.NoContent(); });

        var resources = app.MapGroup("/api/student/resources").WithTags("Student Resources");
        resources.MapGet("/", async (string? type, DormContentService s) => Results.Ok(await s.ResourcesAsync(type)));
        resources.MapGet("/{id:guid}", async (Guid id, DormContentService s) => Results.Ok(await s.ResourceDetailAsync(id)));
        resources.MapPost("/", async (SharedResourceCreate request, DormContentService s) =>
        { var result = await s.CreateResourceAsync(request); return Results.Created($"/api/student/resources/{result.Id}", result); });
        resources.MapPut("/{id:guid}", async (Guid id, SharedResourceCreate request, DormContentService s) => Results.Ok(await s.UpdateResourceAsync(id, request)));
        resources.MapDelete("/{id:guid}", async (Guid id, DormContentService s) => { await s.DeleteResourceAsync(id); return Results.NoContent(); });

        var notifications = app.MapGroup("/api/student/notifications").WithTags("Student Notifications");
        notifications.MapGet("/", async (StudentNoticeService s) => Results.Ok(await s.ListAsync()));
        notifications.MapGet("/unread-count", async (StudentNoticeService s) => Results.Ok(new { Count = await s.UnreadAsync() }));
        notifications.MapPost("/{id:guid}/read", async (Guid id, StudentNoticeService s) => Results.Ok(await s.ReadAsync(id)));
        notifications.MapPost("/read-all", async (StudentNoticeService s) => { await s.ReadAllAsync(); return Results.NoContent(); });
        var managerNotices = app.MapGroup("/api/admin/notifications").WithTags("Admin Notifications");
        managerNotices.MapGet("/", async (StudentNoticeService s) => Results.Ok(await s.ListAsync(UserRole.DormManager)));
        managerNotices.MapPost("/{id:guid}/read", async (Guid id, StudentNoticeService s) =>
            Results.Ok(await s.ReadAsync(id, UserRole.DormManager)));
        managerNotices.MapPost("/read-all", async (StudentNoticeService s) =>
        { await s.ReadAllAsync(UserRole.DormManager); return Results.NoContent(); });
    }
}

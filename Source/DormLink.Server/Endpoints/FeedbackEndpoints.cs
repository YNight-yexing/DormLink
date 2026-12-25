using DormLink.Contracts;
using DormLink.Server.Services;

namespace DormLink.Server.Endpoints;

public sealed record FeedbackReply(string Content);

public static class FeedbackEndpoints
{
    public static void MapFeedbackEndpoints(this WebApplication app)
    {
        var student = app.MapGroup("/api/student/feedback").WithTags("Feedback");
        student.MapGet("/", async (FeedbackService s) => Results.Ok(await s.ListAsync(false, null, null)));
        student.MapGet("/{id:guid}", async (Guid id, FeedbackService s) => Results.Ok(await s.DetailAsync(id, false)));
        student.MapPost("/", async (CreateFeedbackRequest request, FeedbackService s) =>
        { var item = await s.CreateAsync(request); return Results.Created($"/api/student/feedback/{item.Id}", item); });
        student.MapDelete("/{id:guid}", async (Guid id, FeedbackService s) => { await s.DeleteAsync(id); return Results.NoContent(); });
        var admin = app.MapGroup("/api/admin/feedback").WithTags("Feedback");
        admin.MapGet("/", async (FeedbackService s, FeedbackStatus? status, string? keyword) => Results.Ok(await s.ListAsync(true, status, keyword)));
        admin.MapGet("/{id:guid}", async (Guid id, FeedbackService s) => Results.Ok(await s.DetailAsync(id, true)));
        admin.MapPost("/{id:guid}/reply", async (Guid id, FeedbackReply request, FeedbackService s) => Results.Ok(await s.ReplyAsync(id, request.Content)));
    }
}

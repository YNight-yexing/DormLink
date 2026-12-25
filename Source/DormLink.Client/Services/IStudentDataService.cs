using DormLink.Contracts;

namespace DormLink.Client.Services;

public enum StudentDataScope { All, Home, Dorm, Affairs, Ledger, Moments, Rotation, Notifications, Resources, Repairs, Announcements, Feedback, Settings, Unread }

public interface IStudentDataService
{
    event EventHandler? Changed;
    Task<IReadOnlyList<MemberDto>> GetDemoMembersAsync();
    Task SelectStudentAsync(string account, Guid memberId);
    Task<MemberDto> LoginStudentAsync(string studentNumber, string password);
    Task ChangeMyPasswordAsync(string oldPassword, string newPassword);
    Task<StudentSnapshot> GetSnapshotAsync(StudentDataScope scope = StudentDataScope.All);
    Task AddAffairAsync(CreateAffairRequest request);
    Task MarkAffairReadAsync(Guid id);
    Task AdvanceAffairAsync(Guid id, CompleteAffairRequest? completion = null);
    Task DeleteAffairAsync(Guid id);
    Task AddExpenseAsync(CreateExpenseRequest request);
    Task MarkExpenseReadAsync(Guid id);
    Task SettleExpenseShareAsync(Guid expenseId, Guid shareId);
    Task DeleteExpenseAsync(Guid id);
    Task AddMomentAsync(CreateMomentRequest request);
    Task DeleteMomentAsync(Guid id);
    Task PublishRotationAsync(CreateRotationRequest request);
    Task MarkRotationReadAsync(Guid id);
    Task CompleteTodayRotationAsync(Guid id);
    Task ClearRotationsAsync();
    Task MarkNotificationReadAsync(Guid id);
    Task MarkAllNotificationsReadAsync();
    Task AddResourceAsync(CreateResourceRequest request);
    Task DeleteResourceAsync(Guid id);
    Task AddRepairAsync(CreateRepairRequest request);
    Task MarkRepairReadAsync(Guid id);
    Task DeleteRepairAsync(Guid id);
    Task MarkAnnouncementReadAsync(Guid id);
    Task AddFeedbackAsync(CreateFeedbackRequest request);
    Task<FeedbackDto> GetFeedbackAsync(Guid id);
    Task MarkFeedbackReadAsync(Guid id);
    Task DeleteFeedbackAsync(Guid id);
    Task ResetAsync();
}

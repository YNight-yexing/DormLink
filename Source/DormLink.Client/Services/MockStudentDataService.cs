using DormLink.Contracts;

namespace DormLink.Client.Services;

// Student-facing adapter. The shared store is the only owner of mutable demo data.
public sealed class MockStudentDataService : IStudentDataService
{
    private readonly MockDataStore _store;
    public MockStudentDataService(MockDataStore store) => _store = store;
    public MockStudentDataService(TimeProvider? clock = null) => _store = new MockDataStore(clock);
    public event EventHandler? Changed { add => _store.Changed += value; remove => _store.Changed -= value; }
    public Task<IReadOnlyList<MemberDto>> GetDemoMembersAsync() => _store.GetDemoMembersAsync();
    public Task SelectStudentAsync(string account, Guid memberId) => _store.SelectStudentAsync(account, memberId);
    public Task<MemberDto> LoginStudentAsync(string studentNumber, string password) => _store.LoginStudentAsync(studentNumber, password);
    public Task ChangeMyPasswordAsync(string oldPassword, string newPassword) => _store.ChangeMyPasswordAsync(oldPassword, newPassword);
    public Task<StudentSnapshot> GetSnapshotAsync(StudentDataScope scope = StudentDataScope.All) => _store.GetSnapshotAsync();
    public Task AddAffairAsync(CreateAffairRequest request) => _store.AddAffairAsync(request);
    public Task MarkAffairReadAsync(Guid id) => _store.MarkAffairReadAsync(id);
    public Task AdvanceAffairAsync(Guid id, CompleteAffairRequest? completion = null) => _store.AdvanceAffairAsync(id, completion);
    public Task DeleteAffairAsync(Guid id) => _store.DeleteAffairAsync(id);
    public Task AddExpenseAsync(CreateExpenseRequest request) => _store.AddExpenseAsync(request);
    public Task MarkExpenseReadAsync(Guid id) => _store.MarkExpenseReadAsync(id);
    public Task SettleExpenseShareAsync(Guid expenseId, Guid shareId) => _store.SettleExpenseShareAsync(expenseId, shareId);
    public Task DeleteExpenseAsync(Guid id) => _store.DeleteExpenseAsync(id);
    public Task AddMomentAsync(CreateMomentRequest request) => _store.AddMomentAsync(request);
    public Task DeleteMomentAsync(Guid id) => _store.DeleteMomentAsync(id);
    public Task PublishRotationAsync(CreateRotationRequest request) => _store.PublishRotationAsync(request);
    public Task MarkRotationReadAsync(Guid id) => _store.MarkRotationReadAsync(id);
    public Task CompleteTodayRotationAsync(Guid id) => _store.CompleteTodayRotationAsync(id);
    public Task ClearRotationsAsync() => _store.ClearRotationsAsync();
    public Task MarkNotificationReadAsync(Guid id) => _store.MarkNotificationReadAsync(id);
    public Task MarkAllNotificationsReadAsync() => _store.MarkAllNotificationsReadAsync();
    public Task AddResourceAsync(CreateResourceRequest request) => _store.AddResourceAsync(request);
    public Task DeleteResourceAsync(Guid id) => _store.DeleteResourceAsync(id);
    public Task AddRepairAsync(CreateRepairRequest request) => _store.AddRepairAsync(request);
    public Task MarkRepairReadAsync(Guid id) => _store.MarkRepairReadAsync(id);
    public Task DeleteRepairAsync(Guid id) => _store.DeleteRepairAsync(id);
    public Task MarkAnnouncementReadAsync(Guid id) => _store.MarkAnnouncementReadAsync(id);
    public Task AddFeedbackAsync(CreateFeedbackRequest request) => _store.AddFeedbackAsync(request);
    public async Task<FeedbackDto> GetFeedbackAsync(Guid id) =>
        (await _store.GetSnapshotAsync()).Feedbacks.First(x => x.Id == id);
    public Task MarkFeedbackReadAsync(Guid id) => _store.MarkFeedbackReadAsync(id);
    public Task DeleteFeedbackAsync(Guid id) => _store.DeleteFeedbackAsync(id);
    public Task ResetAsync() => _store.ResetAsync();
}

using DormLink.Client.Services;
using DormLink.Client.ViewModels;

namespace DormLink.Client.Views.Pages;

public sealed class StudentHomePage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Home, s, n, b) { }
public sealed class DormInfoPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Dorm, s, n, b) { }
public sealed class CommonTasksPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Affairs, s, n, b) { }
public sealed class SharedLedgerPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Ledger, s, n, b) { }
public sealed class DormMomentsPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Moments, s, n, b) { }
public sealed class DutySchedulePage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Rotation, s, n, b) { }
public sealed class NotificationsPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Notifications, s, n, b) { }
public sealed class SharedResourcesPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Resources, s, n, b) { }
public sealed class StudentRepairsPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Repairs, s, n, b) { }
public sealed class StudentAnnouncementsPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Announcements, s, n, b) { }
public sealed class StudentFeedbackPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Feedback, s, n, b) { }
public sealed class SettingsPage(IStudentDataService s, Action<string> n, Action b) : StudentPage(StudentPageKind.Settings, s, n, b) { }

namespace DormLink.Contracts;

public sealed record AccountLoginRequest(string Account, string Password);

public sealed record DemoLoginResponse(Guid UserId, string Name, UserRole Role, string Account);

public sealed record ChangeDemoPasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ErrorResponse(string Message);

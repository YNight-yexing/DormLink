namespace DormLink.Contracts;

public sealed record HealthResponse(string Status, DateTimeOffset ServerTime, string ApplicationName);

using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class ContractTests
{
    [Fact]
    public void HealthResponseCarriesRequiredFields()
    {
        var now = DateTimeOffset.UtcNow;
        var response = new HealthResponse("Healthy", now, "DormLink.Server");

        Assert.Equal("Healthy", response.Status);
        Assert.Equal(now, response.ServerTime);
        Assert.Equal("DormLink.Server", response.ApplicationName);
        Assert.Equal(2, Enum.GetValues<UserRole>().Length);
    }
}

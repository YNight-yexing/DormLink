using System.Security.Cryptography;
using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;


namespace DormLink.Server.Services;

public static class DemoCredentialService
{
    // Only the built-in identities receive the fixed initial password in DemoSeeder.
    public static readonly (Guid UserId, string Account)[] SeedAccounts =
    [
        (DemoSeeder.ManagerId, "m1"),
        (DemoSeeder.ManagerId2, "m2"),
        .. Enumerable.Range(1, 8).Select(n => (DemoSeeder.StudentId(n), $"s{n}"))
    ];


    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }

    public static DemoCredential Create(Guid userId, string account, string? password = null)
    {
        var initial = password ?? $"Dorm@{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
        return new DemoCredential { UserId = userId, Account = account, PasswordHash = Hash(initial), InitialPassword = initial };
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split(':');
        if (parts.Length != 2) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[0]);
            var expected = Convert.FromBase64String(parts[1]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }

    public static async Task<DemoLoginResponse?> LoginAsync(DormLinkDbContext db, AccountLoginRequest request)
    {
        var account = request.Account.Trim();
        var credential = await db.DemoCredentials.Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Account == account);
        if (credential is null ||
            credential.User.Status is not ("在住" or "在职") ||
            !Verify(request.Password, credential.PasswordHash)) return null;
        return new DemoLoginResponse(credential.UserId, credential.User.Name, credential.User.Role, credential.Account);
    }

    public static async Task<bool> ChangePasswordAsync(DormLinkDbContext db, Guid userId, ChangeDemoPasswordRequest request)
    {
        var credential = await db.DemoCredentials.FindAsync(userId);
        if (credential is null || !Verify(request.CurrentPassword, credential.PasswordHash)) return false;
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8 || request.NewPassword.Length > 64)
            throw new ApiException(400, "新密码须为8至64个字符。");
        credential.PasswordHash = Hash(request.NewPassword);
        credential.InitialPassword = null;
        await db.SaveChangesAsync();
        return true;
    }
}

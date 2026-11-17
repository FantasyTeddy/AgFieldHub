using System.Collections.Frozen;
using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Storage.Passwords;

/// <summary>Rejects commonly used passwords (ACC-04, ADR-0018). The comparison ignores case.</summary>
public sealed class CommonPasswordValidator : IPasswordValidator<AgFieldHubUser>
{
    public const string ErrorCode = "CommonPassword";

    private static readonly Lazy<FrozenSet<string>> Passwords = new(Load);

    public static bool IsCommon(string password) => Passwords.Value.Contains(password.Trim());

    public Task<IdentityResult> ValidateAsync(UserManager<AgFieldHubUser> manager, AgFieldHubUser user, string? password) =>
        Task.FromResult(password is not null && IsCommon(password)
            ? IdentityResult.Failed(new IdentityError { Code = ErrorCode, Description = "The password is too common." })
            : IdentityResult.Success);

    private static FrozenSet<string> Load()
    {
        using var stream = typeof(CommonPasswordValidator).Assembly.GetManifestResourceStream("AgFieldHub.Storage.common-passwords.txt")
            ?? throw new InvalidOperationException("The list of common passwords is missing.");
        using var reader = new StreamReader(stream);
        var passwords = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                passwords.Add(line);
            }
        }

        return passwords.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }
}

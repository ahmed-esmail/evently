using Evently.Common.Domain;
using Evently.Modules.Users.Domain.Users;
using FsCheck;
using FsCheck.Xunit;

namespace Evently.Modules.Users.UnitTests.Users;

public sealed class EmailPropertyTests
{
    [Property(MaxTest = 200)]
    public bool Create_ShouldAcceptCanonicalEmailsAndPreserveAddress(NonEmptyString localSeed, NonEmptyString domainSeed)
    {
        string local = SanitizeLabel(localSeed.Get, "user");
        string domain = SanitizeLabel(domainSeed.Get, "example");
        string canonical = $"{local}@{domain}.com";

        Result<Email> result = Email.Create(canonical);

        return result.IsSuccess &&
               string.Equals(result.Value.Address, canonical, StringComparison.Ordinal);
    }

    [Property(MaxTest = 100)]
    public bool Create_ShouldRejectStringsWithSurroundingWhitespaceOrWithoutAtSymbol(string? raw)
    {
        string withoutAt = (raw ?? string.Empty).Replace("@", string.Empty, StringComparison.Ordinal);
        bool rejectsWithoutAt = Email.Create(withoutAt).IsFailure;
        bool rejectsPadded = Email.Create(" user@example.com ").IsFailure;

        return rejectsWithoutAt && rejectsPadded;
    }

    private static string SanitizeLabel(string input, string fallback)
    {
        string filtered = new(input.Where(char.IsAsciiLetterOrDigit).Take(12).ToArray());
        return string.IsNullOrEmpty(filtered) ? fallback : filtered.ToLowerInvariant();
    }
}

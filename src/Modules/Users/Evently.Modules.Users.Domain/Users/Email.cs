using System.Net.Mail;
using Evently.Common.Domain;

namespace Evently.Modules.Users.Domain.Users;

public sealed record Email
{
    private Email(string value) => Address = value;

    public string Address { get; }

    public static Result<Email> Create(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length > 300 ||
            !MailAddress.TryCreate(address, out MailAddress? parsed) ||
            !string.Equals(parsed.Address, address, StringComparison.Ordinal))
        {
            return Result.Failure<Email>(UserErrors.InvalidEmail);
        }

        return new Email(address);
    }
}

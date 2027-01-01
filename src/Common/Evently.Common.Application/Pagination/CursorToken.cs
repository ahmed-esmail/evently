using System.Globalization;
using System.Text;

namespace Evently.Common.Application.Pagination;

public readonly record struct CursorToken(DateTime TimestampUtc, Guid Id)
{
    public string Encode()
    {
        DateTime utc = TimestampUtc.Kind == DateTimeKind.Utc
            ? TimestampUtc
            : DateTime.SpecifyKind(TimestampUtc, DateTimeKind.Utc);

        string raw = string.Create(CultureInfo.InvariantCulture, $"{utc.Ticks}|{Id:N}");
        byte[] bytes = Encoding.UTF8.GetBytes(raw);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryDecode(string? cursor, out CursorToken token)
    {
        token = default;

        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        string padded = cursor.Replace('-', '+').Replace('_', '/');
        int mod = padded.Length % 4;
        if (mod == 2)
        {
            padded += "==";
        }
        else if (mod == 3)
        {
            padded += "=";
        }
        else if (mod == 1)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(padded);
        }
        catch (FormatException)
        {
            return false;
        }

        string raw = Encoding.UTF8.GetString(bytes);
        int separator = raw.IndexOf('|');
        if (separator <= 0 || separator >= raw.Length - 1)
        {
            return false;
        }

        ReadOnlySpan<char> ticksSpan = raw.AsSpan(0, separator);
        ReadOnlySpan<char> idSpan = raw.AsSpan(separator + 1);

        if (!long.TryParse(ticksSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks) ||
            ticks < DateTime.MinValue.Ticks ||
            ticks > DateTime.MaxValue.Ticks ||
            !Guid.TryParseExact(idSpan, "N", out Guid id))
        {
            return false;
        }

        token = new CursorToken(new DateTime(ticks, DateTimeKind.Utc), id);
        return true;
    }
}

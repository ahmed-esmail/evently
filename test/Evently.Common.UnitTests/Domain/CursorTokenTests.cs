using Evently.Common.Application.Pagination;
using FluentAssertions;

namespace Evently.Common.UnitTests.Domain;

public sealed class CursorTokenTests
{
    [Fact]
    public void EncodeAndTryDecode_ShouldRoundTripUtcTimestampAndId()
    {
        var timestamp = new DateTime(2026, 12, 26, 15, 30, 45, 123, DateTimeKind.Utc);
        var id = Guid.NewGuid();
        var original = new CursorToken(timestamp, id);

        string encoded = original.Encode();
        bool decoded = CursorToken.TryDecode(encoded, out CursorToken parsed);

        decoded.Should().BeTrue();
        parsed.TimestampUtc.Should().Be(timestamp);
        parsed.TimestampUtc.Kind.Should().Be(DateTimeKind.Utc);
        parsed.Id.Should().Be(id);
        encoded.Should().NotContain("+").And.NotContain("/").And.NotContain("=");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-valid-base64!@#")]
    [InlineData("a")]
    [InlineData("YWJj")]
    public void TryDecode_ShouldReturnFalse_ForMalformedCursors(string? cursor)
    {
        bool decoded = CursorToken.TryDecode(cursor, out CursorToken parsed);

        decoded.Should().BeFalse();
        parsed.Should().Be(default(CursorToken));
    }
}

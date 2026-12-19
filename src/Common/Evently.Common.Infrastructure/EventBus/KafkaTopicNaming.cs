using System.Text;

namespace Evently.Common.Infrastructure.EventBus;

public static class KafkaTopicNaming
{
    public static string GetTopicName<T>(string? prefix = KafkaSettings.DefaultTopicPrefix)
    {
        return GetTopicName(typeof(T), prefix);
    }

    public static string GetTopicName(Type messageType, string? prefix = KafkaSettings.DefaultTopicPrefix)
    {
        ArgumentNullException.ThrowIfNull(messageType);

        string eventName = ToKebabCase(messageType.Name);

        if (string.IsNullOrWhiteSpace(prefix))
        {
            return eventName;
        }

        string normalizedPrefix = ToKebabCase(prefix);

        return string.IsNullOrEmpty(normalizedPrefix)
            ? eventName
            : $"{normalizedPrefix}-{eventName}";
    }

    public static Uri GetTopicUri(string topicName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicName);

        return new Uri($"topic:{topicName}");
    }

    public static string ToKebabCase(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        int backtickIndex = value.IndexOf('`', StringComparison.Ordinal);
        string cleanValue = backtickIndex >= 0 ? value[..backtickIndex] : value;

        var builder = new StringBuilder(cleanValue.Length + 8);
        bool previousWasSeparator = false;

        for (int i = 0; i < cleanValue.Length; i++)
        {
            char current = cleanValue[i];

            if (current is '-' or '_' or ' ' or '.')
            {
                if (builder.Length > 0 && !previousWasSeparator)
                {
                    builder.Append('-');
                    previousWasSeparator = true;
                }

                continue;
            }

            bool hasPrevious = builder.Length > 0 && !previousWasSeparator;

            if (char.IsUpper(current) && ShouldInsertSeparator(cleanValue, i, hasPrevious))
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(current));
            previousWasSeparator = false;
        }

        if (builder.Length > 0 && builder[^1] == '-')
        {
            builder.Length--;
        }

        return builder.ToString();
    }

    private static bool ShouldInsertSeparator(string text, int index, bool hasPrevious)
    {
        if (!hasPrevious)
        {
            return false;
        }

        bool previousIsLowerOrDigit = index > 0 && (char.IsLower(text[index - 1]) || char.IsDigit(text[index - 1]));
        bool nextIsLower = index + 1 < text.Length && char.IsLower(text[index + 1]);

        return previousIsLowerOrDigit || nextIsLower;
    }
}

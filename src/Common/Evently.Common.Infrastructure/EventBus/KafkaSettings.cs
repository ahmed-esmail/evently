namespace Evently.Common.Infrastructure.EventBus;

public sealed class KafkaSettings
{
    public const string DefaultBootstrapServers = "localhost:9092";
    public const string DefaultConsumerGroupId = "evently";
    public const string DefaultTopicPrefix = "evently";
    public const string DefaultSecurityProtocol = "Plaintext";
    public const string DefaultAutoOffsetReset = "Earliest";

    public string BootstrapServers { get; init; } = DefaultBootstrapServers;

    public string ConsumerGroupId { get; init; } = DefaultConsumerGroupId;

    public string TopicPrefix { get; init; } = DefaultTopicPrefix;

    public string SecurityProtocol { get; init; } = DefaultSecurityProtocol;

    public string? SaslMechanism { get; init; }

    public string? SaslUsername { get; init; }

    public string? SaslPassword { get; init; }

    public string AutoOffsetReset { get; init; } = DefaultAutoOffsetReset;

    public bool AllowAutoCreateTopics { get; init; } = true;

    public bool UsesSasl =>
        ParseSecurityProtocol() is Confluent.Kafka.SecurityProtocol.SaslPlaintext
            or Confluent.Kafka.SecurityProtocol.SaslSsl;

    public string GetTopicName<T>()
    {
        return GetTopicName(typeof(T));
    }

    public string GetTopicName(Type messageType)
    {
        ArgumentNullException.ThrowIfNull(messageType);

        return KafkaTopicNaming.GetTopicName(messageType, TopicPrefix);
    }

    public Confluent.Kafka.SecurityProtocol ParseSecurityProtocol()
    {
        if (Enum.TryParse(SecurityProtocol, ignoreCase: true, out Confluent.Kafka.SecurityProtocol protocol) &&
            Enum.IsDefined(protocol))
        {
            return protocol;
        }

        throw new InvalidOperationException(
            $"Unsupported Kafka SecurityProtocol '{SecurityProtocol}'. Valid values: Plaintext, Ssl, SaslPlaintext, SaslSsl.");
    }

    public Confluent.Kafka.SaslMechanism? ParseSaslMechanism()
    {
        if (string.IsNullOrWhiteSpace(SaslMechanism))
        {
            return null;
        }

        if (Enum.TryParse(SaslMechanism, ignoreCase: true, out Confluent.Kafka.SaslMechanism mechanism) &&
            Enum.IsDefined(mechanism))
        {
            return mechanism;
        }

        throw new InvalidOperationException(
            $"Unsupported Kafka SaslMechanism '{SaslMechanism}'. Valid values: Gssapi, Plain, ScramSha256, ScramSha512, OAuthBearer.");
    }

    public Confluent.Kafka.AutoOffsetReset ParseAutoOffsetReset()
    {
        if (Enum.TryParse(AutoOffsetReset, ignoreCase: true, out Confluent.Kafka.AutoOffsetReset offsetReset) &&
            Enum.IsDefined(offsetReset))
        {
            return offsetReset;
        }

        throw new InvalidOperationException(
            $"Unsupported Kafka AutoOffsetReset '{AutoOffsetReset}'. Valid values: Latest, Earliest, Error.");
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(BootstrapServers))
        {
            throw new InvalidOperationException("Kafka BootstrapServers must be configured.");
        }

        if (string.IsNullOrWhiteSpace(ConsumerGroupId))
        {
            throw new InvalidOperationException("Kafka ConsumerGroupId must be configured.");
        }

        Confluent.Kafka.SecurityProtocol securityProtocol = ParseSecurityProtocol();
        _ = ParseAutoOffsetReset();
        Confluent.Kafka.SaslMechanism? saslMechanism = ParseSaslMechanism();

        ValidateSaslConfiguration(securityProtocol, saslMechanism);
    }

    private void ValidateSaslConfiguration(
        Confluent.Kafka.SecurityProtocol securityProtocol,
        Confluent.Kafka.SaslMechanism? saslMechanism)
    {
        bool requiresSasl = securityProtocol is Confluent.Kafka.SecurityProtocol.SaslPlaintext
            or Confluent.Kafka.SecurityProtocol.SaslSsl;

        if (!requiresSasl)
        {
            return;
        }

        if (saslMechanism is null)
        {
            throw new InvalidOperationException(
                $"Kafka SaslMechanism must be configured when SecurityProtocol is '{securityProtocol}'.");
        }

        bool requiresCredentials = saslMechanism is Confluent.Kafka.SaslMechanism.Plain
            or Confluent.Kafka.SaslMechanism.ScramSha256
            or Confluent.Kafka.SaslMechanism.ScramSha512;

        if (!requiresCredentials)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SaslUsername))
        {
            throw new InvalidOperationException(
                $"Kafka SaslUsername must be configured when SaslMechanism is '{saslMechanism}'.");
        }

        if (string.IsNullOrWhiteSpace(SaslPassword))
        {
            throw new InvalidOperationException(
                $"Kafka SaslPassword must be configured when SaslMechanism is '{saslMechanism}'.");
        }
    }
}

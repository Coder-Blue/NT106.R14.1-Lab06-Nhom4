using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lab06.Shared.Protocol;

public sealed record Envelope(string Type, JsonElement Payload);

public sealed record OutgoingEnvelope<TPayload>(string Type, TPayload Payload);

public static class WireCodec
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    // Compact serialization never emits a raw newline: newlines inside strings are escaped.
    public static string Encode<TPayload>(string type, TPayload payload) =>
        JsonSerializer.Serialize(new OutgoingEnvelope<TPayload>(type, payload), Options);

    public static Envelope Decode(string line)
    {
        var envelope = JsonSerializer.Deserialize<Envelope>(line, Options)
            ?? throw new InvalidDataException("Frame is not a JSON object.");
        if (string.IsNullOrWhiteSpace(envelope.Type))
        {
            throw new InvalidDataException("Frame has no type.");
        }

        return envelope;
    }

    public static TPayload ReadPayload<TPayload>(Envelope envelope)
    {
        if (envelope.Payload.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{envelope.Type} has no payload object.");
        }

        return envelope.Payload.Deserialize<TPayload>(Options)
            ?? throw new InvalidDataException($"{envelope.Type} payload is null.");
    }
}

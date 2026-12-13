using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

sealed class SubscriptionProviderAdapter
{
    private readonly byte[] expected;

    public SubscriptionProviderAdapter(IConfiguration config)
    {
        var user = config["SubscriptionProvider:Username"];
        var password = config["SubscriptionProvider:Password"];
        if (string.IsNullOrEmpty(user) || user.Contains(':') || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Configure subscription provider credentials");
        expected = Encoding.ASCII.GetBytes(Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
    }

    public bool Authenticate(HttpRequest request) =>
        AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)
        && header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase)
        && header.Parameter is not null
        && CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(header.Parameter));

    public async Task<SubscriptionSnapshot?> ReadAsync(Stream body, CancellationToken ct)
    {
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: ct);
        var envelope = document.RootElement;
        var eventId = Text(envelope, "id");
        if (Text(envelope, "event_type") != "subscription.updated") return null;

        var subscription = Field(envelope, "content");
        var version = Field(subscription, "version");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt64(out var number) || number <= 0)
            throw new JsonException();

        Text(subscription, "customer_id");
        return new SubscriptionSnapshot("primary-billing", eventId, Text(subscription, "id"),
            Text(subscription, "status"), number);
    }

    private static JsonElement Field(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value)
            ? value : throw new JsonException();

    private static string Text(JsonElement parent, string name)
    {
        var value = Field(parent, name);
        if (value.ValueKind != JsonValueKind.String) throw new JsonException();
        string? text;
        try
        {
            text = value.GetString();
        }
        catch (InvalidOperationException ex)
        {
            // JsonDocument can defer Unicode decoding until a field is read.
            throw new JsonException("Invalid string encoding", ex);
        }
        if (string.IsNullOrWhiteSpace(text) || text.Length > 255 || text.Contains('\0'))
            throw new JsonException();
        return text;
    }
}

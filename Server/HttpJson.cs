#nullable enable
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// The protocol accepts four small request shapes. Binding is deliberately strict and size-capped
// because Unity's JsonUtility cannot express validation, so the server is the only guard.
internal static class HttpJson
{
    public const int MaxBodyBytes = 4096;
    // Nulls are left out of replies: Unity's JsonUtility treats a missing field exactly like a
    // null one, and a trimmed snapshot is mostly absent fields, so omitting them is free wire.
    public static readonly JsonSerializerOptions Replies = new()
    {
        IncludeFields = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private static readonly string[] JoinFields = { "name", "contentHash", "claim", "wantsCatalog" };
    private static readonly string[] NewFarmFields = { "confirm" };
    private static readonly string[] MoveFields = { "x", "z" };
    private static readonly string[] ActionFields =
    {
        "commandId", "action", "plotId", "plotX", "plotZ", "item", "recipe", "nodeId", "enemyId", "animalId",
        "target", "vehicle", "questId", "amount", "precision", "interiorId", "containerId",
        "wantItem", "wantAmount", "emote"
    };

    public static async Task<(int Status, string? Message, JoinRequest? Body)> ReadJoinAsync(
        HttpRequest request, double bodyReadSeconds)
    {
        var (status, message, document) = await ReadAsync(request, bodyReadSeconds);
        if (document is null) return (status, message, null);
        using (document)
        {
            if (!TryMembers(document.RootElement, JoinFields, out var fields, out message)) return (400, message, null);
            if (!TryRequiredText(fields, "name", out var name))
                return (400, "A string 'name' is required.", null);
            if (!TryText(fields, "contentHash", out var contentHash))
                return (400, "'contentHash' must be a string.", null);
            if (!TryText(fields, "claim", out var claim))
                return (400, "'claim' must be a string.", null);
            if (!TryFlag(fields, "wantsCatalog", out var wantsCatalog))
                return (400, "'wantsCatalog' must be true or false.", null);
            return (0, null, new JoinRequest
            {
                name = name, contentHash = contentHash, claim = claim, wantsCatalog = wantsCatalog
            });
        }
    }

    public static async Task<(int Status, string? Message, NewFarmRequest? Body)> ReadNewFarmAsync(
        HttpRequest request, double bodyReadSeconds)
    {
        var (status, message, document) = await ReadAsync(request, bodyReadSeconds);
        if (document is null) return (status, message, null);
        using (document)
        {
            if (!TryMembers(document.RootElement, NewFarmFields, out var fields, out message)) return (400, message, null);
            if (!TryRequiredText(fields, "confirm", out var confirm) ||
                !string.Equals(confirm.Trim(), NewFarmRequest.Phrase, StringComparison.Ordinal))
                return (400, "Send {\"confirm\":\"" + NewFarmRequest.Phrase + "\"} to replace the farm.", null);
            return (0, null, new NewFarmRequest { confirm = confirm });
        }
    }

    public static async Task<(int Status, string? Message, MoveRequest? Body)> ReadMoveAsync(
        HttpRequest request, double bodyReadSeconds)
    {
        var (status, message, document) = await ReadAsync(request, bodyReadSeconds);
        if (document is null) return (status, message, null);
        using (document)
        {
            if (!TryMembers(document.RootElement, MoveFields, out var fields, out message)) return (400, message, null);
            if (!TryAxis(fields, "x", out var x) || !TryAxis(fields, "z", out var z))
                return (400, "Finite numeric 'x' and 'z' movement axes are required.", null);
            return (0, null, new MoveRequest { x = x, z = z });
        }
    }

    public static async Task<(int Status, string? Message, FarmAction? Body)> ReadActionAsync(
        HttpRequest request, double bodyReadSeconds)
    {
        var (status, message, document) = await ReadAsync(request, bodyReadSeconds);
        if (document is null) return (status, message, null);
        using (document)
        {
            if (!TryMembers(document.RootElement, ActionFields, out var fields, out message)) return (400, message, null);
            if (!TryRequiredText(fields, "commandId", out var commandId))
                return (400, "A string 'commandId' is required.", null);
            if (!TryRequiredText(fields, "action", out var action))
                return (400, "A string 'action' is required.", null);
            var plotId = 0;
            if (fields.TryGetValue("plotId", out var plot) && plot.ValueKind != JsonValueKind.Null &&
                !TryWholeNumber(plot, out plotId))
                return (400, "'plotId' must be a whole number.", null);
            if (!TryFloat(fields, "plotX", 0f, out var plotX)) return (400, "'plotX' must be a finite number.", null);
            if (!TryFloat(fields, "plotZ", 0f, out var plotZ)) return (400, "'plotZ' must be a finite number.", null);
            if (!TryInt(fields, "nodeId", -1, out var nodeId)) return (400, "'nodeId' must be a whole number.", null);
            if (!TryInt(fields, "enemyId", -1, out var enemyId)) return (400, "'enemyId' must be a whole number.", null);
            if (!TryInt(fields, "animalId", -1, out var animalId)) return (400, "'animalId' must be a whole number.", null);
            if (!TryInt(fields, "amount", 0, out var amount)) return (400, "'amount' must be a whole number.", null);
            if (!TryFloat(fields, "precision", -1f, out var precision)) return (400, "'precision' must be a number.", null);
            if (!TryText(fields, "item", out var item)) return (400, "'item' must be a string.", null);
            if (!TryText(fields, "recipe", out var recipe)) return (400, "'recipe' must be a string.", null);
            if (!TryText(fields, "target", out var target)) return (400, "'target' must be a string.", null);
            if (!TryText(fields, "vehicle", out var vehicle)) return (400, "'vehicle' must be a string.", null);
            if (!TryText(fields, "questId", out var questId)) return (400, "'questId' must be a string.", null);
            if (!TryText(fields, "interiorId", out var interiorId)) return (400, "'interiorId' must be a string.", null);
            if (!TryText(fields, "containerId", out var containerId)) return (400, "'containerId' must be a string.", null);
            if (!TryInt(fields, "wantAmount", 0, out var wantAmount)) return (400, "'wantAmount' must be a whole number.", null);
            if (!TryText(fields, "wantItem", out var wantItem)) return (400, "'wantItem' must be a string.", null);
            if (!TryText(fields, "emote", out var emote)) return (400, "'emote' must be a string.", null);
            return (0, null, new FarmAction
            {
                commandId = commandId, action = action, plotId = plotId,
                plotX = plotX, plotZ = plotZ,
                item = item, recipe = recipe, nodeId = nodeId, enemyId = enemyId, animalId = animalId,
                target = target,
                vehicle = vehicle, questId = questId, amount = amount, precision = precision,
                interiorId = interiorId, containerId = containerId,
                wantItem = wantItem, wantAmount = wantAmount, emote = emote
            });
        }
    }

    private static bool TryInt(Dictionary<string, JsonElement> fields, string name, int fallback, out int value)
    {
        value = fallback;
        if (!fields.TryGetValue(name, out var element) || element.ValueKind == JsonValueKind.Null) return true;
        return TryWholeNumber(element, out value);
    }

    private static bool TryFloat(Dictionary<string, JsonElement> fields, string name, float fallback, out float value)
    {
        value = fallback;
        if (!fields.TryGetValue(name, out var element) || element.ValueKind == JsonValueKind.Null) return true;
        return TryFiniteSingle(element, out value);
    }

    private static bool TryFlag(Dictionary<string, JsonElement> fields, string name, out bool value)
    {
        value = false;
        if (!fields.TryGetValue(name, out var element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind == JsonValueKind.True) value = true;
        else if (element.ValueKind != JsonValueKind.False) return false;
        return true;
    }

    private static bool TryText(Dictionary<string, JsonElement> fields, string name, out string? value)
    {
        value = null;
        if (!fields.TryGetValue(name, out var element) || element.ValueKind == JsonValueKind.Null) return true;
        return TryTextValue(element, out value);
    }

    // ---- typed field guards ------------------------------------------------------------
    // JsonElement.TryGetInt32/TryGetDouble throw InvalidOperationException (a 500 through the
    // exception handler) when the element is not a Number, and GetString throws unless it is a
    // String. Every typed read funnels through these four guards, so a typed mistake is always a
    // clean JSON 400 and no new call site can reintroduce the throwing pattern.

    private static bool TryWholeNumber(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static bool TryRealNumber(JsonElement element, out double value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value);
    }

    private static bool TryFiniteSingle(JsonElement element, out float value)
    {
        value = 0;
        if (!TryRealNumber(element, out var number) || !double.IsFinite(number) ||
            number < float.MinValue || number > float.MaxValue) return false;
        value = Convert.ToSingle(number, CultureInfo.InvariantCulture);
        return float.IsFinite(value);
    }

    private static bool TryTextValue(JsonElement element, out string? value)
    {
        value = null;
        if (element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString();
        return value is not null;
    }

    private static bool TryRequiredText(Dictionary<string, JsonElement> fields, string name, out string value)
    {
        value = string.Empty;
        if (!fields.TryGetValue(name, out var element) || !TryTextValue(element, out var text) || text is null)
            return false;
        value = text;
        return true;
    }

    // Reads the token from the Authorization header only; a query string is never authentication.
    public static string? BearerToken(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Authorization", out var values) || values.Count != 1) return null;
        var header = values[0];
        if (header is null || header.Length <= 7 || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return null;
        var token = header.Substring(7);
        return token.Length > 0 && !char.IsWhiteSpace(token[0]) && !token.Any(char.IsWhiteSpace) ? token : null;
    }

    // Writes a reply and reports its size, which is how the diagnostics see what a poll costs on
    // the wire without wrapping the response stream.
    public static async Task<int> WriteAsync(HttpContext context, int status, object payload)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Replies);
        context.Response.ContentLength = bytes.Length;
        await context.Response.Body.WriteAsync(bytes, context.RequestAborted);
        return bytes.Length;
    }

    public static async Task WriteErrorAsync(HttpContext context, int status, string message) =>
        await WriteAsync(context, status, new ErrorReply { message = message });

    private static async Task<(int Status, string? Message, JsonDocument? Document)> ReadAsync(
        HttpRequest request, double bodyReadSeconds)
    {
        // The byte ceiling is enforced before the content type so an oversized body cannot hide
        // behind a 415, and a chunked request without a Content-Length is still bounded.
        var buffer = new byte[MaxBodyBytes + 1];
        var used = 0;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(bodyReadSeconds));
        var bodyToken = cts.Token;
        try
        {
            while (used < buffer.Length)
            {
                var read = await request.Body.ReadAsync(buffer.AsMemory(used, buffer.Length - used), bodyToken);
                if (read == 0) break;
                used += read;
            }
        }
        catch (OperationCanceledException)
        {
            return (408, "The request body read timed out.", null);
        }
        if (used > MaxBodyBytes) return (413, $"The request body must not exceed {MaxBodyBytes} bytes.", null);

        var mediaType = (request.ContentType ?? string.Empty).Split(';', 2)[0].Trim();
        if (!mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase))
            return (415, "Requests must use the application/json content type.", null);

        try
        {
            return (0, null, JsonDocument.Parse(buffer.AsMemory(0, used)));
        }
        catch (JsonException)
        {
            return (400, "The request body must be one valid JSON object.", null);
        }
    }

    private static bool TryMembers(JsonElement root, string[] allowed,
        out Dictionary<string, JsonElement> fields, out string? error)
    {
        fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (root.ValueKind != JsonValueKind.Object)
        {
            error = "The request body must be a JSON object.";
            return false;
        }
        foreach (var property in root.EnumerateObject())
        {
            if (fields.ContainsKey(property.Name))
            {
                error = $"Duplicate '{property.Name}' property is not allowed.";
                return false;
            }
            if (Array.IndexOf(allowed, property.Name) < 0)
            {
                error = $"'{property.Name}' cannot be set by the client.";
                return false;
            }
            fields.Add(property.Name, property.Value);
        }
        error = null;
        return true;
    }

    private static bool TryAxis(Dictionary<string, JsonElement> fields, string name, out float value)
    {
        value = 0;
        return fields.TryGetValue(name, out var element) && TryFiniteSingle(element, out value);
    }
}

using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace TicketFlow.Api;

internal static class ApiExamples
{
    private const string Id = "aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb";
    private static readonly JsonNode Event = JsonNode.Parse("""{"id":"aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb","slug":"amman-night","title":"Amman After Hours / عمّان بعد العتمة","venue":"Amman Theatre","startsAt":"2030-12-12T17:30:00Z"}""")!;
    private static readonly JsonNode Booking = JsonNode.Parse("""{"orderId":"aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb","holdId":"bbbbbbbb-1111-4222-8333-bbbbbbbbbbbb","seatId":"cccccccc-1111-4222-8333-bbbbbbbbbbbb","expiresAt":"2030-12-01T12:05:00Z","amount":35,"currency":"JOD","status":"Pending"}""")!;

    public static void Apply(OpenApiOperation operation, string id)
    {
        JsonNode? body = id switch
        {
            "register" => JsonNode.Parse("""{"email":"demo@example.test","password":"Example only passphrase 2030!","displayName":"Demo Customer","organizer":false}"""),
            "login" => JsonNode.Parse("""{"email":"demo@example.test","password":"Example only passphrase 2030!"}"""),
            "holdSeats" => JsonNode.Parse("""{"seatIds":["cccccccc-1111-4222-8333-bbbbbbbbbbbb"]}"""),
            "holdSeat" => new JsonObject { ["seatId"] = "cccccccc-1111-4222-8333-bbbbbbbbbbbb" },
            "createEvent" => JsonNode.Parse("""{"slug":"amman-night","title":"Amman After Hours / عمّان بعد العتمة","venue":"Amman Theatre","startsAt":"2030-12-12T17:30:00Z","seats":[{"label":"A01","tier":"Stalls","amount":35,"currency":"JOD"}]}"""),
            "createReport" => JsonNode.Parse("""{"fromUtc":"2030-12-01T00:00:00Z","untilUtc":"2031-01-01T00:00:00Z"}"""),
            "inspectAdmission" or "admitTicket" => new JsonObject { ["eventId"] = Id, ["code"] = "TF2.example-only-not-a-valid-signature" },
            "validateTicket" => new JsonObject { ["code"] = "TF2.example-only-not-a-valid-signature" },
            _ => null,
        };
        if (body is not null && operation.RequestBody?.Content is { } requestContent)
            foreach (var content in requestContent.Values) content.Example = body.DeepClone();

        var ticket = new JsonObject { ["orderId"] = Id, ["event"] = Event.DeepClone(), ["seatLabel"] = "A01", ["tier"] = "Stalls", ["amount"] = 35, ["currency"] = "JOD", ["ready"] = false, ["qrPayload"] = null };
        JsonNode? result = id switch
        {
            "register" or "login" or "refresh" => JsonNode.Parse("""{"accessToken":"EXAMPLE_NOT_A_VALID_TOKEN","expiresAt":"2030-12-01T12:15:00Z","user":{"id":"aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb","displayName":"Demo Customer","role":"Customer"}}"""),
            "gateEvents" => new JsonArray(Event.DeepClone()),
            "admissionHistory" => new JsonArray(),
            "inspectAdmission" or "admitTicket" => new JsonObject { ["orderId"] = Id, ["event"] = Event.DeepClone(), ["seats"] = new JsonArray("A01"), ["status"] = id == "inspectAdmission" ? "Ready" : "Admitted", ["admittedAt"] = id == "inspectAdmission" ? null : "2030-12-12T17:00:00Z", ["admittedBy"] = id == "inspectAdmission" ? null : "Gate operator" },
            "listEvents" => new JsonObject { ["items"] = new JsonArray(Event.DeepClone()), ["nextCursor"] = null },
            "getEvent" or "createEvent" or "publishEvent" => Event.DeepClone(),
            "getSeats" => JsonNode.Parse("""{"eventId":"aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb","seats":[{"id":"cccccccc-1111-4222-8333-bbbbbbbbbbbb","label":"A01","tier":"Stalls","amount":35,"currency":"JOD","status":"Available","holdExpiresAt":null,"revision":"1"}]}"""),
            "holdSeat" or "holdSeats" or "getOrder" or "payOrder" => Booking.DeepClone(),
            "getOrderDetails" => new JsonObject { ["order"] = Booking.DeepClone(), ["event"] = Event.DeepClone(), ["seatLabel"] = "A01", ["tier"] = "Stalls" },
            "listTickets" => new JsonArray(ticket),
            "validateTicket" => ticket,
            "listNotifications" => JsonNode.Parse("""[{"orderId":"aaaaaaaa-1111-4222-8333-bbbbbbbbbbbb","message":"Your ticket is ready.","createdAt":"2030-12-01T12:01:00Z"}]"""),
            "getDashboard" => JsonNode.Parse("""{"events":[],"tiers":[],"revenue":[],"sales":[]}"""),
            "createReport" or "getReport" => new JsonObject { ["id"] = Id, ["status"] = "Queued", ["createdAt"] = "2030-12-01T12:00:00Z", ["failure"] = null },
            "getServerTime" => new JsonObject { ["utcNow"] = "2030-12-01T12:00:00Z" },
            _ => null,
        };
        var lines = JsonNode.Parse("""[{"seatId":"cccccccc-1111-4222-8333-bbbbbbbbbbbb","label":"A01","tier":"Stalls","amount":35,"currency":"JOD"}]""")!;
        if (id is "holdSeat" or "holdSeats" or "getOrder" or "payOrder") result!["seats"] = lines.DeepClone();
        if (id == "getOrderDetails") result!["order"]!["seats"] = lines.DeepClone();
        if (id == "listTickets") result![0]!["seats"] = lines.DeepClone();
        if (id == "validateTicket") result!["seats"] = lines.DeepClone();
        if (id == "payOrder") result!["status"] = "Paid";
        if (id == "validateTicket") { result!["ready"] = true; result["qrPayload"] = "TF2.example-only-not-a-valid-signature"; }
        foreach (var (status, response) in operation.Responses!)
        {
            if (response.Content is null) continue;
            if (status.StartsWith('2') && result is not null)
                foreach (var content in response.Content.Values) content.Example = result.DeepClone();
            if (int.Parse(status) >= 400)
                foreach (var content in response.Content.Values)
                    content.Example = new JsonObject { ["type"] = "about:blank", ["title"] = response.Description, ["status"] = int.Parse(status) };
        }
    }
}

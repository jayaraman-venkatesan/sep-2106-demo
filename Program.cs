// SEP-2106 Demo — shows what the C# SDK now puts on the wire for tools whose return
// types are not objects (arrays, primitives, nullable types). Spins up a server and
// a client over an in-memory pipe, then walks through both phases:
//
//   PHASE 1 (Advertising)  — what the server publishes as outputSchema during ListTools.
//   PHASE 2 (Invocation)   — what the server emits as structuredContent during CallTool.
//
// Compare each printed payload against the "Before SEP-2106" column to see the wrapping
// envelope that this PR removes.

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.IO.Pipelines;
using System.Text.Json;

var prettyJson = new JsonSerializerOptions { WriteIndented = true };

Pipe clientToServerPipe = new(), serverToClientPipe = new();

// --- SERVER --------------------------------------------------------------------------

await using McpServer server = McpServer.Create(
    new StreamServerTransport(
        clientToServerPipe.Reader.AsStream(),
        serverToClientPipe.Writer.AsStream()),
    new McpServerOptions
    {
        ToolCollection =
        [
            // int return — pre-SEP-2106 this got wrapped as {type:"object", properties:{result:{type:"integer"}}}
            McpServerTool.Create(
                () => 72,
                new() { Name = "get_temperature_f", UseStructuredContent = true, Description = "Returns the current temperature in Fahrenheit." }),

            // string return — pre-SEP-2106 wrapped as {type:"object", properties:{result:{type:"string"}}}
            McpServerTool.Create(
                () => "Paris",
                new() { Name = "get_city_name", UseStructuredContent = true, Description = "Returns the city name." }),

            // array return — pre-SEP-2106 wrapped as {type:"object", properties:{result:{type:"array",...}}}
            McpServerTool.Create(
                () => new[] { "08:00", "09:00", "10:00" },
                new() { Name = "get_forecast_hours", UseStructuredContent = true, Description = "Returns the hours covered by the forecast." }),

            // nullable object return — pre-SEP-2106 the ["object","null"] type was force-narrowed to "object"
            McpServerTool.Create(
                ([Description("Whether to return a reading or null.")] bool present) =>
                    present ? new WeatherReading(City: "Paris", TempF: 72, Condition: "sunny") : null,
                new() { Name = "get_optional_weather", UseStructuredContent = true, Description = "Returns a weather reading or null." }),

            // object return — pre-SEP-2106 this case was already untouched (already an object)
            McpServerTool.Create(
                () => new WeatherReading(City: "Paris", TempF: 72, Condition: "sunny"),
                new() { Name = "get_weather", UseStructuredContent = true, Description = "Returns the current weather." }),
        ]
    });

_ = server.RunAsync();

// --- CLIENT --------------------------------------------------------------------------

await using McpClient client = await McpClient.CreateAsync(
    new StreamClientTransport(
        clientToServerPipe.Writer.AsStream(),
        serverToClientPipe.Reader.AsStream()));

// --- PHASE 1: ADVERTISING (ListTools → see published outputSchema) -------------------

WriteHeader("PHASE 1 — ADVERTISING (outputSchema published by the server)");

var tools = await client.ListToolsAsync();
foreach (var tool in tools)
{
    Console.WriteLine($"  Tool: {tool.Name}");
    if (tool.ProtocolTool.OutputSchema is { } schema)
    {
        var asPretty = JsonSerializer.Serialize(schema, prettyJson);
        Console.WriteLine(Indent(asPretty, 4));
    }
    else
    {
        Console.WriteLine("    (no output schema)");
    }
    Console.WriteLine();
}

// --- PHASE 2: INVOCATION (CallTool → see structuredContent on the wire) -------------

WriteHeader("PHASE 2 — INVOCATION (structuredContent the server emits)");

await PrintCall("get_temperature_f");
await PrintCall("get_city_name");
await PrintCall("get_forecast_hours");
await PrintCall("get_optional_weather", new Dictionary<string, object?> { ["present"] = true });
await PrintCall("get_optional_weather", new Dictionary<string, object?> { ["present"] = false });
await PrintCall("get_weather");

WriteHeader("WHAT WOULD HAPPEN PRE-SEP-2106");
Console.WriteLine("""
  Schema for get_temperature_f would have been:
    { "type": "object", "properties": { "result": { "type": "integer" } }, "required": ["result"] }
  StructuredContent would have been:
    { "result": 72 }

  Schema for get_forecast_hours would have been:
    { "type": "object", "properties": { "result": { "type": "array", "items": { "type": "string" } } }, "required": ["result"] }
  StructuredContent would have been:
    { "result": ["08:00", "09:00", "10:00"] }

  Schema for get_optional_weather would have been:
    type ["object","null"] force-narrowed to just "object"
  StructuredContent for the null case would have been:
    { "result": null }

  After SEP-2106, none of these envelopes appear. The schema describes the value's
  natural shape and the value flows through unwrapped.
  """);

// --- helpers -------------------------------------------------------------------------

async Task PrintCall(string toolName, IReadOnlyDictionary<string, object?>? args = null)
{
    var result = await client.CallToolAsync(toolName, args);
    Console.WriteLine($"  Tool: {toolName}");
    Console.WriteLine("    StructuredContent:");
    if (result.StructuredContent is { } sc)
    {
        var asPretty = JsonSerializer.Serialize(sc, prettyJson);
        Console.WriteLine(Indent(asPretty, 6));
    }
    else
    {
        Console.WriteLine("      (null)");
    }
    Console.WriteLine();
}

static void WriteHeader(string title)
{
    Console.WriteLine();
    Console.WriteLine(new string('=', 78));
    Console.WriteLine(title);
    Console.WriteLine(new string('=', 78));
    Console.WriteLine();
}

static string Indent(string text, int spaces)
{
    var pad = new string(' ', spaces);
    return string.Join('\n', text.Split('\n').Select(line => pad + line));
}

// --- types ---------------------------------------------------------------------------

public sealed record WeatherReading(string City, int TempF, string Condition);

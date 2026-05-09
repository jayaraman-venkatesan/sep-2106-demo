# SEP-2106 Output Schema Relaxation — C# SDK demo

A small console app that walks through what the [Model Context Protocol C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) puts on the wire when a tool returns a non-object value (an integer, a string, an array, a nullable record), under [SEP-2106 — *Tools `inputSchema` & `outputSchema` Conform to JSON Schema 2020-12*](https://github.com/modelcontextprotocol/modelcontextprotocol/issues/2106).

The demo spins up an MCP server and an MCP client in the same process over an in-memory pipe, registers five tools whose return types span the interesting shapes, and prints two phases:

1. **Advertising phase** — the `outputSchema` the server publishes during `tools/list`.
2. **Invocation phase** — the `structuredContent` the server emits during `tools/call`.

Compare each printed payload against the *"What would happen pre-SEP-2106"* footer to see the `{"result": ...}` envelope the new SDK no longer adds.

## What this demonstrates

| Tool | C# return type | Observable change |
|---|---|---|
| `get_temperature_f` | `int` | Schema is `{"type":"integer"}` (was wrapped); value is `72` (was `{"result":72}`). |
| `get_city_name` | `string` | Schema is `{"type":"string"}`; value is `"Paris"`. |
| `get_forecast_hours` | `string[]` | Schema is `{"type":"array","items":{"type":"string"}}`; value is the raw array. |
| `get_optional_weather` | `WeatherReading?` | Object/null path — null case emits no `structuredContent` at all (was `{"result":null}`). |
| `get_weather` | `WeatherReading` | Object case — unchanged from pre-SEP-2106. Shown for contrast. |

A captured run of the program is saved verbatim in [`RESULT.md`](RESULT.md), with side-by-side before/after tables for each tool.

## Prerequisites

- .NET 10 SDK.
- A local clone of [`modelcontextprotocol/csharp-sdk`](https://github.com/modelcontextprotocol/csharp-sdk) at `../opensource/csharp-sdk/` (relative to this repo's location on disk), checked out to a branch that contains the SEP-2106 changes.
   - The relevant branch in this author's fork is `feature/sep-2106-output-schema-relaxation`. As of the time this repo was written, the changes were not yet merged upstream.
- The csproj uses `<ProjectReference>` against the locally-built SDK — no NuGet packages of the SDK are pulled in.

## Running it

```bash
dotnet run
```

Or to refresh the captured output in `RESULT.md`:

```bash
dotnet run > /tmp/run.txt
# then format /tmp/run.txt into RESULT.md however you prefer
```

## File layout

```
.
├── README.md         — this file
├── RESULT.md         — captured output of `dotnet run`, with before/after tables
├── Sep2106Demo.csproj — project file with ProjectReference to the local SDK
└── Program.cs        — single-file demo: server + client + the two phases
```

## Why this exists

Before SEP-2106 the C# SDK silently wrapped any non-object output schema in a `{"type":"object","properties":{"result":<schema>}}` envelope and wrapped the corresponding return value in `{"result": <value>}`. The wrapping was put in place because the older MCP spec required `outputSchema` to have `type: "object"` at the top level. Tool authors writing simple methods like `int GetTemperature() => 72;` were surprised to see `{"result": 72}` on the wire, and downstream UIs that bound to the published schema got mismatched payloads (see upstream issues `#2421` and `#2455` cited in SEP-2106).

SEP-2106 lifts the restriction: `outputSchema` may now be any valid JSON Schema 2020-12 document. The C# SDK changes that make this happen are the relaxation of the schema validator on `Tool.OutputSchema` and the deletion of both ends of the wrapping plumbing in `AIFunctionMcpServerTool`. This demo is the smallest possible reproduction that lets you eyeball the wire shape both before and after the change.

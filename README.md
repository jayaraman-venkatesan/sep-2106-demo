# SEP-2106 Output Schema Relaxation — C# SDK demo

A small console app that walks through what the [Model Context Protocol C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) puts on the wire when a tool returns a non-object value (an integer, a string, an array, a nullable record), under [SEP-2106 — _Tools `inputSchema` & `outputSchema` Conform to JSON Schema 2020-12_](https://github.com/modelcontextprotocol/modelcontextprotocol/issues/2106).

The demo spins up an MCP server and an MCP client in the same process over an in-memory pipe, registers five tools whose return types span the interesting shapes, and prints two phases:

1. **Advertising phase** — the `outputSchema` the server publishes during `tools/list`.
2. **Invocation phase** — the `structuredContent` the server emits during `tools/call`.

Compare each printed payload against the _"What would happen pre-SEP-2106"_ footer to see the `{"result": ...}` envelope the new SDK no longer adds.

## What this demonstrates

| Tool                   | C# return type    | Observable change                                                                         |
| ---------------------- | ----------------- | ----------------------------------------------------------------------------------------- |
| `get_temperature_f`    | `int`             | Schema is `{"type":"integer"}` (was wrapped); value is `72` (was `{"result":72}`).        |
| `get_city_name`        | `string`          | Schema is `{"type":"string"}`; value is `"Paris"`.                                        |
| `get_forecast_hours`   | `string[]`        | Schema is `{"type":"array","items":{"type":"string"}}`; value is the raw array.           |
| `get_optional_weather` | `WeatherReading?` | Object/null path — null case emits no `structuredContent` at all (was `{"result":null}`). |
| `get_weather`          | `WeatherReading`  | Object case — unchanged from pre-SEP-2106. Shown for contrast.                            |

Two captured runs are committed to this repo so you don't have to set up the local SDK build to see the comparison:

- [`pre-2106.md`](pre-2106.md) — the demo running against the **released** `ModelContextProtocol 1.3.0` package on NuGet (pre-SEP-2106). Shows the `{"result": ...}` envelope.
- [`post-2106.md`](post-2106.md) — the demo running against the **locally-amended SDK** on branch `feature/sep-2106-output-schema-relaxation`. Shows natural shapes flowing through unwrapped.

`Program.cs` is identical for both runs — the only difference is the SDK reference inside `Sep2106Demo.csproj`.

## Prerequisites

- .NET 10 SDK.
- For the **pre-SEP-2106 baseline run** (default): nothing else — the csproj pulls `ModelContextProtocol 1.3.0` from NuGet automatically.
- For the **post-SEP-2106 run**: a local clone of [`modelcontextprotocol/csharp-sdk`](https://github.com/modelcontextprotocol/csharp-sdk) at `../opensource/csharp-sdk/` (relative to this repo's location on disk), checked out to a branch that contains the SEP-2106 changes (e.g. `feature/sep-2106-output-schema-relaxation` in this author's fork). Then swap the csproj to use the `ProjectReference` line that's currently commented out.

## Running it

```bash
dotnet run
```

That runs against whatever SDK reference is active in `Sep2106Demo.csproj`. The current default is the released NuGet package.

To toggle to the locally-amended SDK, edit `Sep2106Demo.csproj`:

```xml
<!-- swap which line is commented -->
<!-- <PackageReference Include="ModelContextProtocol" Version="1.3.0" /> -->
<ProjectReference Include="..\opensource\csharp-sdk\src\ModelContextProtocol\ModelContextProtocol.csproj" />
```

Then `dotnet build` once to refresh the reference, and `dotnet run` again.

## File layout

```
.
├── README.md          — this file
├── pre-2106.md        — captured run against released ModelContextProtocol 1.3.0
├── post-2106.md       — captured run against locally-amended SDK (SEP-2106 branch)
├── Sep2106Demo.csproj — project file (toggle PackageReference vs ProjectReference)
└── Program.cs         — single-file demo: server + client + the two phases
```

## Why this exists

Before SEP-2106 the C# SDK silently wrapped any non-object output schema in a `{"type":"object","properties":{"result":<schema>}}` envelope and wrapped the corresponding return value in `{"result": <value>}`. The wrapping was put in place because the older MCP spec required `outputSchema` to have `type: "object"` at the top level. Tool authors writing simple methods like `int GetTemperature() => 72;` were surprised to see `{"result": 72}` on the wire, and downstream UIs that bound to the published schema got mismatched payloads (see upstream issues `#2421` and `#2455` cited in SEP-2106).

SEP-2106 lifts the restriction: `outputSchema` may now be any valid JSON Schema 2020-12 document. The C# SDK changes that make this happen are the relaxation of the schema validator on `Tool.OutputSchema` and the deletion of both ends of the wrapping plumbing in `AIFunctionMcpServerTool`. This demo is the smallest possible reproduction that lets you eyeball the wire shape both before and after the change.

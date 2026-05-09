# SEP-2106 Demo — captured run

This is the output of `dotnet run` against the in-memory client/server demo at
`~/Desktop/sep-2106-demo/`. The demo references the locally-amended C# SDK
(branch `feature/sep-2106-output-schema-relaxation`) via `<ProjectReference>`,
so what you see below is what the new SDK actually puts on the wire.

The five tools were chosen to exercise every shape of return value:

| Tool | C# return | Why it's interesting |
|---|---|---|
| `get_temperature_f` | `int` | Pre-SEP-2106 the schema would have been wrapped as `{type:"object",properties:{result:{type:"integer"}}}` and the value as `{result: 72}`. |
| `get_city_name` | `string` | Same shape of wrapping pre-SEP-2106. |
| `get_forecast_hours` | `string[]` | Pre-SEP-2106 wrapped as `{result: [...]}`; this was the canonical complaint cited in SEP-2106 (REST APIs returning lists). |
| `get_optional_weather` | `WeatherReading?` | Nullable object — pre-SEP-2106 the validator's strict `type:"object"` rule forced any `["object","null"]` schema down to `"object"`. |
| `get_weather` | `WeatherReading` | Plain object — already worked pre-SEP-2106 and still works the same. Shown for contrast. |

## Phase 1 — Advertising (`outputSchema` published during `tools/list`)

```text
  Tool: get_weather
    {
      "type": "object",
      "properties": {
        "city": { "type": "string" },
        "tempF": { "type": "integer" },
        "condition": { "type": "string" }
      },
      "required": [ "city", "tempF", "condition" ]
    }

  Tool: get_temperature_f
    {
      "type": "integer"
    }

  Tool: get_forecast_hours
    {
      "type": "array",
      "items": { "type": "string" }
    }

  Tool: get_optional_weather
    {
      "type": "object",
      "properties": {
        "city": { "type": "string" },
        "tempF": { "type": "integer" },
        "condition": { "type": "string" }
      },
      "required": [ "city", "tempF", "condition" ]
    }

  Tool: get_city_name
    {
      "type": "string"
    }
```

**What to notice:** `get_temperature_f` advertises `{"type":"integer"}` and
`get_forecast_hours` advertises `{"type":"array",...}`. Pre-SEP-2106 both
would have been mutated into a `{"type":"object","properties":{"result":...}}`
envelope at registration time. The natural shape is now what gets published.

## Phase 2 — Invocation (`structuredContent` emitted during `tools/call`)

```text
  Tool: get_temperature_f
    StructuredContent:
      72

  Tool: get_city_name
    StructuredContent:
      "Paris"

  Tool: get_forecast_hours
    StructuredContent:
      [
        "08:00",
        "09:00",
        "10:00"
      ]

  Tool: get_optional_weather   (called with present:true)
    StructuredContent:
      {
        "city": "Paris",
        "tempF": 72,
        "condition": "sunny"
      }

  Tool: get_optional_weather   (called with present:false)
    StructuredContent:
      (null)

  Tool: get_weather
    StructuredContent:
      {
        "city": "Paris",
        "tempF": 72,
        "condition": "sunny"
      }
```

**What to notice:** The wire bytes for each value are exactly what the C#
return value serializes to. `72` stays `72`. `"Paris"` stays `"Paris"`.
The array stays an array. No invented `{result: ...}` envelope.

## Side-by-side comparison

| Tool | Old `outputSchema` (pre-SEP-2106) | New `outputSchema` | Old `structuredContent` | New `structuredContent` |
|---|---|---|---|---|
| `get_temperature_f` | `{"type":"object","properties":{"result":{"type":"integer"}},"required":["result"]}` | `{"type":"integer"}` | `{"result":72}` | `72` |
| `get_city_name` | `{"type":"object","properties":{"result":{"type":"string"}},"required":["result"]}` | `{"type":"string"}` | `{"result":"Paris"}` | `"Paris"` |
| `get_forecast_hours` | `{"type":"object","properties":{"result":{"type":"array","items":{"type":"string"}}},"required":["result"]}` | `{"type":"array","items":{"type":"string"}}` | `{"result":["08:00","09:00","10:00"]}` | `["08:00","09:00","10:00"]` |
| `get_optional_weather` (`null` case) | type-array `["object","null"]` would be force-narrowed | unchanged from C# generator (`{"type":"object",...}`) | `{"result":null}` | `null` (no `structuredContent` at all) |
| `get_weather` | `{"type":"object","properties":{...}}` | `{"type":"object","properties":{...}}` | `{"city":...,"tempF":...,...}` | `{"city":...,"tempF":...,...}` |

Note the last row: object-returning tools were never wrapped, so they look
identical pre- and post-SEP-2106. Showing this case proves the change is
**additive** — it doesn't break the cases that already worked.

## Reproducing this output

```bash
cd ~/Desktop/sep-2106-demo
dotnet run
```

The demo doesn't need a network or a real client app. It builds two ends of
a `System.IO.Pipelines` pipe, attaches an `McpServer` to one side and an
`McpClient` to the other, and walks them through `ListTools` + `CallTool`
in-process.

## Caveat captured in the demo's footer

The auto-derived schema for `WeatherReading?` collapses to plain
`{"type":"object",...}` rather than `{"type":["object","null"],...}` —
Microsoft.Extensions.AI's schema generator represents nullability by
omitting `required`, not via JSON Schema type-arrays. To trigger the
type-array path organically you'd need to hand-set
`OutputSchema = { "type": ["object","null"], ... }` on the `Create`
options. The unit tests in `tests/.../McpServerToolTests.cs` cover that
case explicitly; the auto-derivation pathway in this demo doesn't.

<div align="center">

<a href="https://github.com/reactiveui/refit"><img src="https://raw.githubusercontent.com/reactiveui/refit/main/images/refit-logo.svg" alt="Refit" width="128"></a>

# Refit

[![Build](https://img.shields.io/github/actions/workflow/status/reactiveui/refit/ci-build.yml?branch=main&label=build&logo=githubactions&logoColor=white)](https://github.com/reactiveui/refit/actions/workflows/ci-build.yml)
[![NuGet](https://img.shields.io/nuget/v/Refit?label=nuget&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/Refit)
[![Downloads](https://img.shields.io/nuget/dt/Refit?label=downloads&logo=nuget&logoColor=white&color=004880)](https://www.nuget.org/packages/Refit)
[![License](https://img.shields.io/github/license/reactiveui/refit?color=blue)](https://github.com/reactiveui/refit/blob/main/LICENSE)
[![Discussions](https://img.shields.io/badge/discussions-ask%20a%20question-8A2BE2?logo=github&logoColor=white)](https://github.com/reactiveui/refit/discussions)

</div>

Refit turns a C# interface into an HTTP client. Attributes describe the request method,
URL, headers and body. The source generator builds its implementation when your app compiles.
Your app keeps control of `HttpClient`, cancellation and serialization.

Start with the [Refit documentation](https://reactiveui.net/documentation/refit/).
It explains the concepts, walks through a first request, and links each topic to runnable
[source examples](https://github.com/reactiveui/refit/tree/main/src/examples/Documentation).
Examples use .NET 10 and C# 14 unless they state another target.
Website code blocks can show a subset of a complete example and omit its test setup.

## Packages

| Package | Purpose |
| --- | --- |
| [Refit](https://www.nuget.org/packages/Refit/) | Generated HTTP clients, request attributes, serializers and response types. Includes the generator, interface analyzers and code fixes. |
| [Refit.HttpClientFactory](https://www.nuget.org/packages/Refit.HttpClientFactory/) | Register clients with dependency injection and `IHttpClientFactory`, including generated-only and keyed registrations. |
| [Refit.Testing](https://www.nuget.org/packages/Refit.Testing/) | Match outgoing requests, supply local replies, verify calls and simulate network faults. Release streamed replies chunk by chunk, choose how request bodies are captured, and control simulated time. |
| [Refit.Newtonsoft.Json](https://www.nuget.org/packages/Refit.Newtonsoft.Json/) | Serialize content with Newtonsoft.Json. |
| [Refit.Xml](https://www.nuget.org/packages/Refit.Xml/) | Serialize XML content. |
| [Refit.Reflection](https://www.nuget.org/packages/Refit.Reflection/) | Optional request building through runtime reflection. Use generated clients for trimmed and Native AOT apps. |

System.Text.Json with generated metadata is the preferred JSON setup.
See [JSON configuration](https://www.reactiveui.net/documentation/refit/serialization/json/)
and [AOT guidance](https://www.reactiveui.net/documentation/refit/aot/).

## What you can build

| Surface | Documentation |
| --- | --- |
| HTTP methods, route placeholders and request inspection | [Routes](https://www.reactiveui.net/documentation/refit/requests/routes/) |
| Scalar, object and collection queries; formatting and converters | [Queries](https://www.reactiveui.net/documentation/refit/requests/queries/) |
| Static and dynamic headers, authorization and request state | [Headers](https://www.reactiveui.net/documentation/refit/requests/headers/) and [request context](https://www.reactiveui.net/documentation/refit/requests/request-context/) |
| Serialized bodies, forms, buffering and request compression | [Bodies](https://www.reactiveui.net/documentation/refit/requests/bodies/) |
| `Task<T>`, `ValueTask<T>`, `IObservable<T>` and response wrappers | [Return types](https://www.reactiveui.net/documentation/refit/results/return-types/) and [responses](https://www.reactiveui.net/documentation/refit/results/responses/) |
| Streamed JSON arrays, JSON Lines and server-sent events | [Streaming](https://www.reactiveui.net/documentation/refit/results/streaming/) |
| Lazy paging over cursors, offsets and `Link` headers with `PagedEnumerable<TPage, TItem>` | [Pagination](https://www.reactiveui.net/documentation/refit/results/pagination/) |
| JSON contexts registered at client creation and per-method `JsonTypeInfo<T>` parameters | [JSON](https://www.reactiveui.net/documentation/refit/serialization/json/) |
| HTTP, transport and deserialization failures | [Errors](https://www.reactiveui.net/documentation/refit/results/errors/) |
| HTTP-aware retries with provider header hints and deterministic tests | [HTTP retries](https://www.reactiveui.net/documentation/refit/clients/retries/) and [local guide](docs/retries.md) |
| Retries, timeouts and a fresh token for each retry with Microsoft's resilience handler | [Resilience](https://www.reactiveui.net/documentation/refit/clients/resilience/) |
| OpenTelemetry spans and request-duration metrics labelled by Refit method and route template | [Telemetry](https://www.reactiveui.net/documentation/refit/clients/telemetry/) |
| Local replies, request verification and simulated faults | [Testing](https://www.reactiveui.net/documentation/refit/testing/) |
| Deterministic tests of streamed replies, stalled or dropped bodies, streaming uploads and simulated time | [Testing streams, uploads and time](https://www.reactiveui.net/documentation/refit/testing/streaming/) |

See [why use Refit](https://www.reactiveui.net/documentation/refit/why-refit/) for equivalent
manual HTTP code and trade-offs. The website records known behavior discrepancies beside
the affected APIs.

## Response limits

Set these options on the `RefitSettings` for the client that needs a different limit:

| Setting | Default | What it limits |
| --- | --- | --- |
| `MaxResponseContentLength` | 16 MiB | Bytes in a response that Refit reads as a string or deserializes. |
| `MaxStreamingFrameLength` | 1 MiB | Bytes in each JSON line, server-sent event or top-level JSON array element, excluding line endings and the commas and brackets between array elements. |
| `MaxExceptionContentLength` | 65,536 characters | The leading characters captured in `ApiException.Content`. |
| `ResponseBodyTimeout` | 100 seconds | Time Refit spends reading a response body once the headers arrive: buffering, deserializing and capturing error content. |

For example, a reports client can accept larger responses and leave the other limits at their defaults:

```csharp
var settings = new RefitSettings { MaxResponseContentLength = 64 * 1024 * 1024 };
var reports = RestService.ForGenerated<IReportsApi>(httpClient, settings);
```

Set any option to `null` to turn off that Refit limit for the client. Callers must enforce
their own read limits and deadlines for raw `HttpResponseMessage`, `HttpContent`, and `Stream`
return values.

Refit sends requests with `HttpCompletionOption.ResponseHeadersRead`, so `HttpClient.Timeout`
stops when the headers arrive. `ResponseBodyTimeout` covers the body after that, so a server
cannot stall or trickle a reply forever. When it passes, the call throws a
`TaskCanceledException` whose inner exception is a `TimeoutException`, the same shape
`HttpClient` uses for its own timeout. `IAsyncEnumerable<T>` streams are long-running by
design and are not limited by it; use `[Timeout]` or a cancellation token for those.

Refit decodes a `Task<string>` response as bytes arrive, without buffering a second copy of
the body. The returned string still needs to fit in memory. For large feeds, declare an
endpoint returning `IAsyncEnumerable<T>` and process each item as it arrives. The frame
limit applies to JSON Lines, server-sent events and JSON arrays alike. For a JSON array,
each top-level element is checked before it is deserialized, so one oversized element
fails with an `InvalidDataException` instead of being built in memory. A response with no
recognised streaming content type is read as a JSON array.

To consume the same hardened stream as an `IObservable<T>`, pass the endpoint as a factory:

```csharp
var reports = StreamingResponse.ToObservable(() => api.StreamReports());
```

Each subscription makes its own request, and disposing the subscription cancels its stream.
Existing Refit methods declared as `IObservable<T>` still return one value per response.

## Public API map

Use the [full API reference](https://www.reactiveui.net/documentation/refit/api-reference/)
to find types, overloads, parameters and return values across all topics on one page.

| Public method group | Brief description | Documentation |
| --- | --- | --- |
| HTTP verb and route attributes | Declare the HTTP method, route template, base-path prefix and URL resolution behavior. | [Routes](https://www.reactiveui.net/documentation/refit/requests/routes/) |
| Query attributes and formatters | Add scalar, object, collection, flag, encoded, formatted and converted query values. | [Queries](https://www.reactiveui.net/documentation/refit/requests/queries/), [formatters](https://www.reactiveui.net/documentation/refit/requests/query-formatters/) and [converters](https://www.reactiveui.net/documentation/refit/requests/query-converters/) |
| Headers, authorization and request context | Add shared or per-call headers, obtain tokens and attach local handler state. | [Headers](https://www.reactiveui.net/documentation/refit/requests/headers/) and [request context](https://www.reactiveui.net/documentation/refit/requests/request-context/) |
| Bodies, forms, multipart and compression | Serialize request bodies, send forms, files or streams, choose buffering and apply request compression. | [Bodies](https://www.reactiveui.net/documentation/refit/requests/bodies/) and [multipart](https://www.reactiveui.net/documentation/refit/requests/multipart/) |
| Client creation and request builders | Create generated or reflection clients, create owned `HttpClient` instances and supply request builders. | [Client creation](https://www.reactiveui.net/documentation/refit/clients/creation/) and [request builders](https://www.reactiveui.net/documentation/refit/clients/request-builders/) |
| Settings and request metadata | Configure serializers, formatters, exception factories, transport behavior, request options, timeouts, versions and URL resolution. | [Settings](https://www.reactiveui.net/documentation/refit/clients/settings/), [metadata](https://www.reactiveui.net/documentation/refit/advanced/method-metadata/) and [helpers](https://www.reactiveui.net/documentation/refit/advanced/request-helpers/) |
| Return types, responses and adapters | Choose `Task`, `ValueTask`, `IObservable<T>`, `IAsyncEnumerable<T>`, response wrappers and custom return adapters. | [Return types](https://www.reactiveui.net/documentation/refit/results/return-types/), [responses](https://www.reactiveui.net/documentation/refit/results/responses/), [streaming](https://www.reactiveui.net/documentation/refit/results/streaming/) and [adapters](https://www.reactiveui.net/documentation/refit/results/adapters/) |
| Pagination | Return `PagedEnumerable<TPage, TItem>` with `[Paged]` and `[PageToken]`, or build one with `Create`, `FromCursor`, `FromOffset` and `FromLinks`; limit, prefetch or observe pages. | [Pagination](https://www.reactiveui.net/documentation/refit/results/pagination/) |
| Errors and problem details | Read typed error content, create or transform API and transport exceptions, enforce success and redact sensitive details. | [Errors](https://www.reactiveui.net/documentation/refit/results/errors/) |
| Content serializers | Use System.Text.Json, JSON Lines, synchronous or streaming serializer capabilities and custom serializers. | [JSON](https://www.reactiveui.net/documentation/refit/serialization/json/) and [content](https://www.reactiveui.net/documentation/refit/serialization/content/) |
| JSON context registration | Pass a `JsonSerializerContext` to `RestService.ForGenerated<T>`, `AddRefitGeneratedClient<T>` or `RefitSettings.ForJsonContext`, and declare `JsonTypeInfo<T>` method parameters. Reflection-based JSON stays off unless you allow it. | [Register a context](https://www.reactiveui.net/documentation/refit/serialization/json/#register-a-context) and [pass metadata to a method](https://www.reactiveui.net/documentation/refit/serialization/json/#pass-metadata-to-a-method) |
| Alternate serializers | Configure Newtonsoft.Json and XML serializers with their settings. | [Newtonsoft.Json](https://www.reactiveui.net/documentation/refit/serialization/newtonsoft-json/) and [XML](https://www.reactiveui.net/documentation/refit/serialization/xml/) |
| HTTP client factory and dependency injection | Register generated, reflection or keyed clients, settings holders and authorization providers. | [Dependency injection](https://www.reactiveui.net/documentation/refit/clients/dependency-injection/) |
| HTTP-aware retry handlers and provider delay readers | Configure retry classification, backoff, jitter, body replay and response-header timing hints. | [HTTP retries](https://www.reactiveui.net/documentation/refit/clients/retries/) |
| Testing routes, replies, faults and verification | Match requests, create replies, inject failures or delays, inspect bodies and verify calls. | [Testing](https://www.reactiveui.net/documentation/refit/testing/) |
| Retry testing helpers | Queue transient replies with `RetryReply` and wrap `StubHttp` in a real retry handler using its clock. | [Retry tests](https://www.reactiveui.net/documentation/refit/clients/retries/#test-retries-without-a-network) |
| Testing streams, uploads and time | Release streamed items with `StreamSource` and `Reply.Stream`, send fixed `Reply.JsonLines` or `Reply.ServerSentEvents` bodies, drop or stall a body, choose `StubHttp.RequestCapture` (`Full`, `None` or `Bounded`) and set `StubHttp.TimeProvider` to a fake clock. | [Testing streams, uploads and time](https://www.reactiveui.net/documentation/refit/testing/streaming/) |
| Advanced generated request helpers | Extend or inspect request construction through query builders, parameter providers and helper contracts. | [Query builder](https://www.reactiveui.net/documentation/refit/advanced/query-builder/) and [request helpers](https://www.reactiveui.net/documentation/refit/advanced/request-helpers/) |

## Build requirements and targets

The source generator requires Roslyn 4.8 or newer and `PackageReference`.
.NET SDK 8.0.100 and Visual Studio 2022 17.8 provide that compiler baseline.
These build requirements are separate from the application's target framework.

The source projects target .NET 10 and 11, plus .NET Framework 4.7, 4.7.1,
4.7.2, 4.8 and 4.8.1. Availability of individual framework features can differ.
Read the [AOT guide](https://www.reactiveui.net/documentation/refit/aot/) before choosing
reflection-dependent APIs for a trimmed or native app.

## Examples and changes

Build every complete documentation example from `src`:

```bash
dotnet build Refit.slnx -c Release
```

Each website page links to its own project under `examples/Documentation/Pages`. Run a page project,
such as `examples/Documentation/Pages/requests-routes/requests-routes.csproj`, to check its local
reply assertions without contacting a live service. The [documentation examples README](https://github.com/reactiveui/refit/blob/main/src/examples/Documentation/README.md)
lists the source layout and independent projects.

See [breaking changes](https://github.com/reactiveui/refit/blob/main/docs/breaking-changes.md),
[GitHub releases](https://github.com/reactiveui/refit/releases), and
[contributing](https://www.reactiveui.net/contribute/).

## Contribute

Refit is part of [ReactiveUI](https://github.com/reactiveui) and is released under the [MIT license](https://github.com/reactiveui/refit/blob/main/LICENSE). We welcome contributions of every size, from bug reports and documentation to features and tests.

- **Questions:** ask in [GitHub Discussions](https://github.com/reactiveui/refit/discussions).
- **Bugs and feature requests:** open a [GitHub issue](https://github.com/reactiveui/refit/issues/new/choose).
- **Larger changes:** open an issue or discussion first, so we can agree on the approach before you start.
- **Contributor guide:** read [reactiveui.net/contribute](https://www.reactiveui.net/contribute/) for [building and testing](https://www.reactiveui.net/contribute/building-and-testing/) and [pull requests](https://www.reactiveui.net/contribute/pull-requests/).

### Coding standards

Every pull request must meet these standards. The build checks most of them.

- Follow the [ReactiveUI C# style guide](https://www.reactiveui.net/contribute/software-style-guide/code-style/).
- The repository's `.editorconfig` and the StyleSharp, PerformanceSharp and SecuritySharp analyzers run on every build. Fix each finding in the code. Do not suppress it or relax the `.editorconfig`.
- Add tests for every bug fix and new feature.
- Document public APIs with XML documentation comments.
- Write commit messages in the [Conventional Commits](https://www.reactiveui.net/contribute/software-style-guide/commit-message-convention/) format.
- Follow the [Code of Conduct](https://github.com/reactiveui/.github/blob/main/CODE_OF_CONDUCT.md).

### Support the project

- Sponsor the maintainers on GitHub Sponsors: [reactivemarbles](https://github.com/sponsors/reactivemarbles), [glennawatson](https://github.com/sponsors/glennawatson) and [chrispulman](https://github.com/sponsors/chrispulman).
- Ask your employer to support open source, for example with the [balanced employee IP agreement](https://github.com/github/balanced-employee-ip-agreement).

## Sponsors

[JetBrains](https://www.jetbrains.com/) gives Refit's maintainers licences for its tools through its
[open source support programme](https://www.jetbrains.com/community/opensource/).
[Anthropic](https://www.anthropic.com/) supports them with [Claude](https://claude.com/) through
[Claude for Open Source](https://claude.com/contact-sales/claude-for-oss).
[OpenAI](https://openai.com/) supports them with [Codex](https://openai.com/codex/) through
[Codex for Open Source](https://developers.openai.com/community/codex-for-oss).
[Snyk](https://snyk.io/) gives the maintainers access to security tools through its
[Secure Developer Program](https://snyk.io/open-source/).

[![JetBrains](https://raw.githubusercontent.com/reactiveui/refit/main/images/jetbrains.svg)](https://www.jetbrains.com/)
[![Claude by Anthropic](https://raw.githubusercontent.com/reactiveui/refit/main/images/claude.svg)](https://claude.com/)
[![OpenAI](https://raw.githubusercontent.com/reactiveui/refit/main/images/openai.svg)](https://openai.com/codex/)
[![Sponsored by Snyk](https://raw.githubusercontent.com/reactiveui/refit/4c9a37ed33b21ef39397d0cc8ae7ad577ec42648/images/snyk.svg)](https://snyk.io/)

See [our sponsors](https://www.reactiveui.net/sponsors/) for more information.
JetBrains, Claude, Anthropic, OpenAI and Codex names and logos are trademarks of their respective owners.
Snyk and the Snyk logo are trademarks of Snyk Ltd.

Refit is licensed under the [MIT license](https://github.com/reactiveui/refit/blob/main/LICENSE). Notices for earlier copyright holders are in [LICENSE_THIRDPARTY](https://github.com/reactiveui/refit/blob/main/LICENSE_THIRDPARTY).

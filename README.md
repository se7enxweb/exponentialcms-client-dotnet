# exponentialcms-client-dotnet

The .NET client of the [Exponential](https://github.com/se7enxweb/exponential) content REST API
(`/api/content/v1`), generated from the kernel's headless contract: the OpenAPI 3.1 document every installation serves
at `/api/openapi.json` and the kernel keeps as `share/api/exponential-core.openapi.json` (copied to `schema/`, with
its source commit and schema hash in `schema/SOURCE.json`).

NuGet package: **ExponentialCMS.Client**. Targets `net8.0` and `netstandard2.0`, so it runs on .NET 8 and later,
.NET Framework 4.6.2 and later, Mono, Unity and .NET MAUI.

- `async` methods on `HttpClient`, each with a `CancellationToken`
- System.Text.Json with source generation: no reflection, safe to trim and to compile with Native AOT
- errors as typed exceptions carrying the RFC 9457 problem the server sent
- API key or OAuth2 bearer token, or a token provider that refreshes
- ETags (`If-None-Match`, 304), the schema hash and cache tags of every answer
- XML documentation on every public type and member

The models and operations (`src/ExponentialCMS.Client/Generated`) are not written by hand: `scripts/generate.py`
writes them from the contract (Python 3, standard library only), and CI fails when the committed files differ from what
the contract generates. The Contract workflow takes the kernel's current contract every day, validates it as OpenAPI
3.1, regenerates the client and opens a pull request. Written by hand are the HTTP core (`ExponentialClient.cs`), the
exceptions, the field and paging helpers, the tests, the example and this page.

## Install

```bash
dotnet add package ExponentialCMS.Client
```

Each release is also on the [releases page](https://github.com/se7enxweb/exponentialcms-client-dotnet/releases) as a
`.nupkg`.

## Use

```csharp
using ExponentialCMS.Client;

using var client = new ExponentialClient(new ExponentialClientOptions
{
    BaseUrl = new Uri("https://demo.exponential.earth"),         // the site, a siteaccess, or .../api/content/v1
    ApiKey = Environment.GetEnvironmentVariable("EXP_API_KEY"),  // optional: anonymous without it
    Language = "eng-GB",                                         // optional: default the siteaccess languages
});

ContractVersion version = await client.GetVersionAsync();
Console.WriteLine($"{version.Kernel}, schema {version.SchemaHash}");

// The top of the content tree is location 2.
ContentPage page = await client.ListChildrenAsync(2, limit: 20, sort: SortField.Published, order: SortOrder.Desc);
foreach (Content item in page.Items)
{
    Console.WriteLine($"{item.Location?.Id} {item.Name} ({item.ClassIdentifier})");
}

// Every page, as it is read (follows nextCursor).
await foreach (Content item in client.EnumerateChildrenAsync(2, classes: "article"))
{
    RichText? body = item.GetField<RichText>("body");
    Image? image = item.GetField<Image>("image");
    Console.WriteLine($"{item.Name}: {body?.Text} {image?.Url}");
}

Content byId = await client.GetContentAsync(57);
Content byRemoteId = await client.GetContentByRemoteIdAsync("f3e90596361e31d496d4026eb624c983");
Content byPath = await client.ResolvePathAsync("/about/company");
ContentPage hits = await client.SearchAsync("fitness", limit: 10);
```

The operations are `GetVersionAsync`, `GetOpenApiDocumentAsync`, `ListClassesAsync`, `GetClassAsync`,
`GetContentAsync`, `GetContentByRemoteIdAsync`, `GetLocationAsync`, `ListChildrenAsync`, `ResolvePathAsync` and
`SearchAsync`, plus `EnumerateChildrenAsync` and `EnumerateSearchAsync` (`IAsyncEnumerable<Content>`). Each operation
also has a `...WithResponseAsync` form that returns an `ExponentialResponse<T>`: the value with the status, `ETag`,
`SchemaHash` and `CacheTags`; it takes an `ifNoneMatch`:

```csharp
var first = await client.GetContentWithResponseAsync(57);
var again = await client.GetContentWithResponseAsync(57, ifNoneMatch: first.ETag);
if (again.NotModified) { /* first.Value is current */ }
if (first.SchemaHash != ExponentialClient.ContractSchemaHash) { /* the site's contract changed since this client */ }
```

The schema type `Version` is `ContractVersion` here and `Range` is `RangeOption`, so they do not collide with
`System.Version` and `System.Range`.

### Fields

The fields of content depend on its class, so `Content.Fields` holds them as `JsonElement`s. `GetField<T>` reads one
as a type of the contract (`RichText`, `Image`, `Link`, `Price`, `GeoLocation`, `Matrix`, `List<ContentReference>`,
`string`, `long`, `bool` ...) through the source generated `ExponentialJsonContext`, without reflection. `GetText`
gives the text of a field (a string, the plain text of rich text, the `text` or `name` of other values).

### Errors

A failed request throws an `ExponentialApiException`; its subclass says what went wrong, and `Problem` holds the RFC
9457 problem (`Title`, `Detail`, `Code`, `RequestId`):

| Exception | When |
|---|---|
| `ExponentialBadRequestException` | 400, a parameter is not valid |
| `ExponentialUnauthorizedException` | 401, the key or token is not valid |
| `ExponentialForbiddenException` | 403 |
| `ExponentialNotFoundException` | 404, not there or not readable by this user |
| `ExponentialNotAcceptableException` | 406 |
| `ExponentialRateLimitedException` | 429; `RetryAfter` says how long to wait |
| `ExponentialDisabledException` | the API is switched off on the installation |
| `ExponentialServerException` | 5xx |

```csharp
try
{
    await client.GetContentAsync(123456);
}
catch (ExponentialNotFoundException e)
{
    Console.WriteLine($"{e.Message} (request {e.RequestId})");
}
```

Network failures are the `HttpRequestException` of `HttpClient`, and a cancelled token an
`OperationCanceledException`.

### Authentication

`ApiKey` takes a personal API key (`expk_...`, scope `read`); `AccessToken` an OAuth2 access token; `TokenProvider` a
function called before every request for a current token. All of them are sent as `Authorization: Bearer`. Without any
of them, requests run as the anonymous user of the site.

### HttpClient and dependency injection

`new ExponentialClient(options)` creates and owns its `HttpClient` (dispose the client when done; keep one per site for
the life of the application). With `IHttpClientFactory`, pass the factory's client instead; it is not disposed:

```csharp
services.AddHttpClient("exponential");
services.AddSingleton(sp => new ExponentialClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("exponential"),
    new ExponentialClientOptions { BaseUrl = new Uri("https://www.example.com") }));
```

### Trimming and Native AOT

On `net8.0` the library is marked `IsAotCompatible` and builds without trimming or AOT warnings. CI publishes
[the example](examples/ExponentialCMS.Example) with `PublishAot=true` and runs it.

## Your own classes

This client covers the kernel's core contract: the operations and value types every installation has. For a site's
own document, save `https://www.example.com/api/openapi.json` and run `python3 scripts/generate.py <that file>
<output directory>`.

## Build and test

CI builds and tests on GitHub-hosted runners (Ubuntu and Windows; on Windows also on .NET Framework 4.8), packs the
NuGet package and publishes the example with Native AOT. Locally, with the .NET 8 SDK or later:

```bash
python3 scripts/generate.py                 # after a contract change (scripts/sync-contract.sh <kernel ref>)
dotnet build src/ExponentialCMS.Client -c Release
python3 tests/mock_server.py 8765 &         # a stand-in for an installation
EXP_MOCK_URL=http://127.0.0.1:8765 dotnet test tests/ExponentialCMS.Client.Tests
```

## Other clients

The same contract, generated for other platforms. The contract itself is described in the
[headless guides](https://github.com/se7enxweb/exponential/tree/main/doc/eng-us/headless) and on
[eZpedia](https://ezpedia.exponential.earth/en/exp/headless).

- TypeScript: [@exponentialcms/client-typescript](https://www.npmjs.com/package/@exponentialcms/client-typescript) on npm
- Dart and Flutter: [exponentialcms_client](https://pub.dev/packages/exponentialcms_client) on pub.dev
- PHP: [se7enxweb/exponentialcms-client-php](https://packagist.org/packages/se7enxweb/exponentialcms-client-php) on Packagist
- Python: [exponentialcms-client](https://pypi.org/project/exponentialcms-client/) on PyPI
- Ruby: [exponentialcms-client](https://rubygems.org/gems/exponentialcms-client) on RubyGems
- Rust: [exponentialcms-client](https://crates.io/crates/exponentialcms-client) on crates.io
- Go: [exponentialcms-client-go](https://pkg.go.dev/github.com/se7enxweb/exponentialcms-client-go)
- PowerShell: [ExponentialCMS](https://www.powershellgallery.com/packages/ExponentialCMS) on the PowerShell Gallery, built on the .NET client
- Kotlin and Java (Android, JVM): [earth.exponential:exponentialcms-client](https://central.sonatype.com/artifact/earth.exponential/exponentialcms-client) on Maven Central
- Swift and Objective-C: [exponentialcms-client-swift](https://swiftpackageindex.com/se7enxweb/exponentialcms-client-swift) for Swift Package Manager
- C++/Qt (KDE): [exponentialcms-client-qt](https://github.com/se7enxweb/exponentialcms-client-qt)
- Vala/GObject (GNOME): [exponentialcms-client-vala](https://github.com/se7enxweb/exponentialcms-client-vala)
- C++/WinRT (Windows 10 and 11): [exponentialcms-client-cppwinrt](https://github.com/se7enxweb/exponentialcms-client-cppwinrt)
- C for Windows (WinHTTP; Windows 2000 to 11): [exponentialcms-client-win32](https://github.com/se7enxweb/exponentialcms-client-win32)
- C for 32-bit DOS (DJGPP, Watt-32): [exponentialcms-client-dos](https://github.com/se7enxweb/exponentialcms-client-dos)
- Haiku: [exponentialcms-client-haiku](https://github.com/se7enxweb/exponentialcms-client-haiku), native C++ on the Network Kit
- Amiga: [exponentialcms-client-amiga](https://github.com/se7enxweb/exponentialcms-client-amiga), AmigaOS 3.x, 4.x and MorphOS
- A Flutter reader app built on the Dart client: [exponentialcms-example-flutter](https://github.com/se7enxweb/exponentialcms-example-flutter)

## Versions

The first version is 0.0.1 (`VERSION`). A version is a tag `v<version>` on `main`; the Publish workflow builds and
tests it, attaches the `.nupkg` to a GitHub release and pushes it to nuget.org. A published version is never changed or
replaced; the last position counts on (0.0.9, 0.0.10).

## License

MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later, at your choice: see [LICENSING.md](LICENSING.md).

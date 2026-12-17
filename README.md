# exponentialcms-client-dotnet

The .NET client of the [Exponential](https://github.com/se7enxweb/exponential) content REST API
(`/api/content/v1`), generated from the kernel's extended headless contract: the OpenAPI 3.1 document of every kernel feature set,
which the kernel keeps as `share/api/exponential-extended.openapi.json` (copied to `schema/`, with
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

This client covers the kernel's extended contract: the operations and value types of every kernel feature set. For a site's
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

- **TypeScript**: typed client for browsers, Node.js and edge runtimes. `npm install @exponentialcms/client-typescript` from [npm](https://www.npmjs.com/package/@exponentialcms/client-typescript), source [exponentialcms-client-typescript](https://github.com/se7enxweb/exponentialcms-client-typescript).
- **Dart and Flutter**: client for Dart and Flutter apps on every Flutter platform. `dart pub add exponentialcms_client` from [pub.dev](https://pub.dev/packages/exponentialcms_client), source [exponentialcms-client-dart](https://github.com/se7enxweb/exponentialcms-client-dart).
- **PHP**: client for PHP applications. `composer require se7enxweb/exponentialcms-client-php` from [Packagist](https://packagist.org/packages/se7enxweb/exponentialcms-client-php), source [exponentialcms-client-php](https://github.com/se7enxweb/exponentialcms-client-php).
- **Python**: client for Python, also from PyQt and PyGObject applications. `pip install exponentialcms-client` from [PyPI](https://pypi.org/project/exponentialcms-client/), source [exponentialcms-client-python](https://github.com/se7enxweb/exponentialcms-client-python).
- **Swift and Objective-C**: Swift package for Linux and Apple platforms, with an Objective-C bridge and SwiftUI examples. `.package(url: "https://github.com/se7enxweb/exponentialcms-client-swift.git", from: "0.0.2")` from [Swift Package Index](https://swiftpackageindex.com/se7enxweb/exponentialcms-client-swift), source [exponentialcms-client-swift](https://github.com/se7enxweb/exponentialcms-client-swift).
- **.NET (C#)** (this repo): client for .NET 8 and .NET Standard 2.0 (.NET Framework 4.6.2+, Unity, MAUI). `dotnet add package ExponentialCMS.Client` from [NuGet](https://www.nuget.org/packages/ExponentialCMS.Client), source [exponentialcms-client-dotnet](https://github.com/se7enxweb/exponentialcms-client-dotnet).
- **PowerShell**: module on the .NET client for Windows PowerShell 5.1 and PowerShell 7. `Install-Module ExponentialCMS` from [PowerShell Gallery](https://www.powershellgallery.com/packages/ExponentialCMS), source [exponentialcms-powershell](https://github.com/se7enxweb/exponentialcms-powershell).
- **Rust**: async client on reqwest and Tokio, with an optional blocking feature ([docs.rs](https://docs.rs/exponentialcms-client/0.0.1/exponentialcms_client/)). `cargo add exponentialcms-client` from [crates.io](https://crates.io/crates/exponentialcms-client), source [exponentialcms-client-rust](https://github.com/se7enxweb/exponentialcms-client-rust).
- **Go**: client on the standard library's net/http. `go get github.com/se7enxweb/exponentialcms-client-go@v0.0.1` from [pkg.go.dev](https://pkg.go.dev/github.com/se7enxweb/exponentialcms-client-go), source [exponentialcms-client-go](https://github.com/se7enxweb/exponentialcms-client-go).
- **Zig**: native client on std.http.Client and std.json for Zig 0.17 and 0.16. `zig fetch --save git+https://github.com/se7enxweb/exponentialcms-client-zig#v0.0.1` from [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-zig/releases), source [exponentialcms-client-zig](https://github.com/se7enxweb/exponentialcms-client-zig).
- **WebAssembly (WASI)**: WASI 0.2 component built from the Rust client on wasi-http, for wasmtime, jco (Node.js and browsers), Spin and wasmCloud. `wkg oci pull ghcr.io/se7enxweb/exponentialcms-client-wasm:0.0.1` from [GitHub Container Registry](https://github.com/se7enxweb/exponentialcms-client-wasm/pkgs/container/exponentialcms-client-wasm), source [exponentialcms-client-wasm](https://github.com/se7enxweb/exponentialcms-client-wasm).
- **Kotlin and Java**: client for Android (API 24+) and the JVM (11+). `implementation("earth.exponential:exponentialcms-client:0.0.1")` from [Maven Central](https://central.sonatype.com/artifact/earth.exponential/exponentialcms-client), source [exponentialcms-client-kotlin](https://github.com/se7enxweb/exponentialcms-client-kotlin).
- **Java**: pure Java client for Java 11+ on java.net.http and Jackson, synchronous and CompletableFuture, with a JPMS module. `implementation("earth.exponential:exponentialcms-client-java:0.0.1")` from [Maven Central](https://central.sonatype.com/artifact/earth.exponential/exponentialcms-client-java), source [exponentialcms-client-java](https://github.com/se7enxweb/exponentialcms-client-java).
- **Ruby**: client for Ruby 3.1+ on Faraday 2. `gem install exponentialcms-client` from [RubyGems](https://rubygems.org/gems/exponentialcms-client), source [exponentialcms-client-ruby](https://github.com/se7enxweb/exponentialcms-client-ruby).
- **Elixir and Erlang**: client on Req and Finch with Telemetry events, and the module exponentialcms for Erlang and rebar3. `{:exponentialcms_client, "~> 0.0.1"}` from [Hex](https://hex.pm/packages/exponentialcms_client), source [exponentialcms-client-elixir](https://github.com/se7enxweb/exponentialcms-client-elixir).
- **Lua**: client for Lua 5.1 to 5.4 and LuaJIT, on OpenResty (lua-resty-http), LuaSocket and Neovim. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-lua/releases), source [exponentialcms-client-lua](https://github.com/se7enxweb/exponentialcms-client-lua).
- **Perl**: CPAN distribution for Perl 5.16 and later, on HTTP::Tiny, LWP or Mojo::UserAgent. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-perl/releases), source [exponentialcms-client-perl](https://github.com/se7enxweb/exponentialcms-client-perl).
- **Tcl**: package for Tcl 8.6 and 9, on the http and tls packages. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-tcl/releases), source [exponentialcms-client-tcl](https://github.com/se7enxweb/exponentialcms-client-tcl).
- **R**: R package on httr2, with content lists as data frames (tibbles when installed). From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-r/releases), source [exponentialcms-client-r](https://github.com/se7enxweb/exponentialcms-client-r).
- **Julia**: Julia package ExponentialCMS on HTTP.jl and JSON3, with typed results. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-julia/releases), source [exponentialcms-client-julia](https://github.com/se7enxweb/exponentialcms-client-julia).
- **D**: DUB package on Phobos (std.net.curl, std.json) for DMD and LDC on Linux, macOS and Windows. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-d/releases), source [exponentialcms-client-d](https://github.com/se7enxweb/exponentialcms-client-d).
- **C++/Qt**: library for KDE and other Qt 5 and Qt 6 applications, built with CMake. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-qt/releases), source [exponentialcms-client-qt](https://github.com/se7enxweb/exponentialcms-client-qt).
- **Vala/GObject**: library for GNOME applications, built with Meson. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-vala/releases), source [exponentialcms-client-vala](https://github.com/se7enxweb/exponentialcms-client-vala).
- **Haiku**: native C++ on the Network Kit, with a HaikuPorts recipe. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-haiku/releases), source [exponentialcms-client-haiku](https://github.com/se7enxweb/exponentialcms-client-haiku).
- **Amiga**: C89 library for AmigaOS 3.x with HTTPS through AmiSSL, also AmigaOS 4.x and MorphOS, as LHA archives. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-amiga/releases), source [exponentialcms-client-amiga](https://github.com/se7enxweb/exponentialcms-client-amiga).
- **C++/WinRT**: header-only client for Windows 10 1809+ desktop and packaged apps, with a vcpkg port. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-cppwinrt/releases), source [exponentialcms-client-cppwinrt](https://github.com/se7enxweb/exponentialcms-client-cppwinrt).
- **C++**: standard C++17 library on libcurl and nlohmann/json for Linux, macOS and Windows, with a CMake package, pkg-config, a vcpkg port and a Conan recipe. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-cpp/releases), source [exponentialcms-client-cpp](https://github.com/se7enxweb/exponentialcms-client-cpp).
- **C for Windows**: WinHTTP client from Windows 7 SP1 to 11, with a legacy build for Windows 2000 to Vista. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-win32/releases), source [exponentialcms-client-win32](https://github.com/se7enxweb/exponentialcms-client-win32).
- **C for DOS**: client for 32-bit DOS with DJGPP and Watt-32, TLS through Mbed TLS. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-dos/releases), source [exponentialcms-client-dos](https://github.com/se7enxweb/exponentialcms-client-dos).
- **C for POSIX and embedded systems**: libexponentialcms for Linux, the BSDs, macOS and illumos (libcurl or Mbed TLS) and for ESP-IDF, Zephyr and FreeRTOS with lwIP, with expcat and the curses reader expread; the canonical copy of the shared C core. From [GitHub releases](https://exponential.gateway.scarf.sh/exponentialcms-client-c/releases), source [exponentialcms-client-c](https://github.com/se7enxweb/exponentialcms-client-c).
- **COBOL**: batch programs on fixed-length records generated from the contract: GnuCOBOL 3.x on libexponentialcms (Linux, the BSDs, macOS, Windows) and a z/OS Enterprise COBOL set on the Client Web Enablement Toolkit (HWTHTTP, HWTJSON). From [GitHub releases](https://github.com/se7enxweb/exponentialcms-client-cobol/releases), source [exponentialcms-client-cobol](https://github.com/se7enxweb/exponentialcms-client-cobol).
- **Scala**: client for Scala 3 and 2.13 on sttp client 4 and circe, for any sttp backend (JDK HTTP client, Futures, cats-effect, ZIO). `libraryDependencies += "earth.exponential" %% "exponentialcms-client-scala" % "0.0.1"` from [Maven Central](https://central.sonatype.com/artifact/earth.exponential/exponentialcms-client-scala_3), source [exponentialcms-client-scala](https://github.com/se7enxweb/exponentialcms-client-scala).
- **Flutter example**: a reader app built on the Dart client, source [exponentialcms-example-flutter](https://github.com/se7enxweb/exponentialcms-example-flutter).
- **Swift server example**: a Vapor web server that renders a site and serves JSON for apps, built on the Swift client, source [exponential-swift-server](https://github.com/se7enxweb/exponential-swift-server).

### Tools

- **Command line and shells**: `exp`, the content tree as a file system, with an interactive shell and completion for bash, zsh and fish. `pipx install exponentialcms-cli` from [PyPI](https://pypi.org/project/exponentialcms-cli/), source [exponentialcms-cli](https://github.com/se7enxweb/exponentialcms-cli).
- **DuckDB extension**: table functions exp_children, exp_search, exp_content, exp_resolve and exp_classes, with filter pushdown, paging and secrets. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-duckdb/releases), source [exponentialcms-duckdb](https://github.com/se7enxweb/exponentialcms-duckdb).
- **PostgreSQL foreign data wrapper**: foreign tables exp_locations, exp_content and exp_search, IMPORT FOREIGN SCHEMA per content class, qual and LIMIT pushdown. From [GitHub releases](https://github.com/se7enxweb/exponentialcms-pg-fdw/releases), source [exponentialcms-pg-fdw](https://github.com/se7enxweb/exponentialcms-pg-fdw).

<img referrerpolicy="no-referrer-when-downgrade" src="https://static.scarf.sh/a.png?x-pxid=869297bb-1dda-405a-a9e2-5536a4422dde" alt="" />

## Versions

The first version was 0.0.1; the current one is in `VERSION`. A version is a tag `v<version>` on `main`; the Publish workflow builds and
tests it, attaches the `.nupkg` to a GitHub release and pushes it to nuget.org. A published version is never changed or
replaced; the last position counts on (0.0.9, 0.0.10).

## License

MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later, at your choice: see [LICENSING.md](LICENSING.md).

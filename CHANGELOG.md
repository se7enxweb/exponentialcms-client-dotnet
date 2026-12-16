# Changelog

## 0.0.1

- Added: The .NET client of the content REST API `/api/content/v1` (NuGet package `ExponentialCMS.Client`), generated
  from the kernel's core contract (OpenAPI 3.1, schema da5fb4df49c5) by `scripts/generate.py`: the models, the enums
  `SortField` and `SortOrder`, and every operation as `...Async` and `...WithResponseAsync` (status, ETag, schema hash,
  cache tags, If-None-Match).
- Added: `net8.0` and `netstandard2.0` (.NET Framework 4.6.2+, Mono, Unity, .NET MAUI); `async` on `HttpClient` with
  `CancellationToken`; System.Text.Json source generation (`ExponentialJsonContext`), `IsAotCompatible` on net8.0.
- Added: Typed exceptions for RFC 9457 problems (`ExponentialNotFoundException`, `ExponentialUnauthorizedException`,
  `ExponentialRateLimitedException` with `RetryAfter` ...); API key, access token and token provider authentication.
- Added: `EnumerateChildrenAsync` and `EnumerateSearchAsync` (`IAsyncEnumerable<Content>`, cursor paging) and
  `GetField<T>`, `GetText` and `HasField` on content.
- Added: Tests against a stub handler and the mock server, on Linux and Windows (.NET 8 and .NET Framework 4.8); the
  example console reader, published with Native AOT in CI; the Contract workflow (daily regeneration and pull request);
  the Publish workflow (GitHub release with the .nupkg, nuget.org through trusted publishing).

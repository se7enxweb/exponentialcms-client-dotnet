# Changelog

## 0.0.5

- Added: Rich text answers carry their custom tags as data: `RichText.CustomTags` with the tag's name, attributes, text
  and the tags inside it (`RichTextCustomTag`, `RichTextCustomTagAttribute`).
- Updated: The client is generated from the kernel contract `82b785ec3564` (se7enxweb/exponential main).
- Fixed: The contract sync retries transient GitHub failures.

## 0.0.4

- Added: The draft writes of the editorial feature set (`EditorialDraftsCreateAsync`, `EditorialDraftsUpdateAsync`,
  `EditorialDraftsPublishAsync` and their `...WithResponseAsync` forms) take an `ifMatch`, sent as `If-Match`: the
  server answers 412 and writes nothing when the draft changed since it was read. `scripts/generate.py` gives an
  operation that ifMatch when the contract lists an `If-Match` header parameter, and the transport sends it the same
  way as `If-None-Match`.
- Updated: The client is generated from the kernel contract `31fe00d0c923` (se7enxweb/exponential `c34d12d483`).
- Added: Tests that a draft write sends `If-Match` when given and leaves it out when not, and that a 412 answer is an
  `ExponentialApiException` with its status.

## 0.0.3

- Fixed: The write operations of 0.0.2 (POST, PUT, PATCH, DELETE) were sent as GET without their request body:
  `SendAsync` always used GET and `scripts/generate.py` passed no body, so `BookmarksAddAsync` and every other write
  operation of the extended contract could not work. The generated methods now send their HTTP method and take the
  request body as a typed argument (`BookmarksAddAsync(new BookmarksAddRequest { NodeId = 59 })`), serialized with
  `ExponentialJsonContext` as `application/json`. A request body that is not a component of the contract becomes a
  class `<Operation>Request`.
- Added: `ResolveAsync(urlAlias)` sends the alias as `urlAlias` and as the deprecated `path`, so it reads the same
  content from kernels before the 6.0.15 contract and current ones.
- Added: Tests of a POST with its JSON body and of `ResolveAsync`.

## 0.0.2

- Updated: The client is generated from the kernel's extended contract `share/api/exponential-extended.openapi.json`
  (schema `50720e4973cc`, se7enxweb/exponential `d867300022`), every kernel feature set, instead of the core document (schema
  `da5fb4df49c5`). The scripts take `CONTRACT=core|extended`; this client defaults to extended.
- Added: The operations of the editorial, media and access feature sets (drafts, versions, diff, locks, locations,
  translations, approval, scheduling, preview tokens, uploads, image aliases and focal points, access checks) and every
  other kernel feature set of the extended contract.
- Updated: `GET /resolve` takes `urlAlias`; `path` is deprecated and still accepted.
- Updated: `Content` is one object schema instead of an `allOf`, every cacheable GET takes `If-None-Match`, and eztags
  fields carry `<field>_tags`.
- Updated: Parameters named like a C# keyword (`object` of the audit events, `checked` of the links list) are verbatim
  identifiers (`@object`, `@checked`); `scripts/generate.py` handles every C# keyword this way.
- Updated: The generated operations build their query in `queryParameters`, so a parameter named `query` (the
  extended contract has two) no longer collides with it.
- Updated: `Content` is no longer derived from `ContentBase` (the contract dropped `allOf`); `HasField`, `GetField`
  and `GetText` are on both, sharing one implementation.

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

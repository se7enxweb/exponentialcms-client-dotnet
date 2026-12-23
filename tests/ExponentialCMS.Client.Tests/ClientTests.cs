// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ExponentialCMS.Client;
using Xunit;

namespace ExponentialCMS.Client.Tests
{
    /// <summary>The client without a server: what it sends and how it reads answers and errors.</summary>
    public class ClientTests
    {
        private const string VersionJson =
            "{\"api\":1,\"apiVersions\":[1],\"openapi\":{\"version\":\"3.1.0\",\"url\":\"u\",\"hash\":\"h\"},\"schemaHash\":\"h\"," +
            "\"graphql\":{\"enabled\":true,\"url\":\"g\",\"sdlUrl\":\"s\",\"schemaHash\":null},\"kernel\":\"6.0.15\",\"siteaccess\":\"site\",\"classes\":3}";

        private const string PageJson =
            "{\"items\":[],\"total\":0,\"limit\":10,\"offset\":0,\"nextCursor\":null,\"links\":{\"self\":\"x\",\"next\":null,\"prev\":null}}";

        [Theory]
        [InlineData("https://www.example.com", "https://www.example.com/api/content/v1/")]
        [InlineData("https://www.example.com/", "https://www.example.com/api/content/v1/")]
        [InlineData("https://www.example.com/eng", "https://www.example.com/eng/api/content/v1/")]
        [InlineData("https://www.example.com/api/content/v1", "https://www.example.com/api/content/v1/")]
        [InlineData("https://www.example.com/api/content/v1/", "https://www.example.com/api/content/v1/")]
        public void ApiBaseUrlEndsInTheApiPath(string baseUrl, string expected)
        {
            using var client = new ExponentialClient(new Uri(baseUrl));
            Assert.Equal(expected, client.ApiBaseUrl.ToString());
        }

        [Fact]
        public async Task SendsTheApiKeyAsBearerAndReadsTheVersion()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, VersionJson));
            using var client = Client(stub, new ExponentialClientOptions { ApiKey = "expk_abc" });

            var version = await client.GetVersionAsync();

            Assert.Equal("6.0.15", version.Kernel);
            Assert.Equal(3L, version.Classes);
            Assert.Equal("3.1.0", version.Openapi.Version);
            Assert.Null(version.Graphql.SchemaHash);
            Assert.Equal("Bearer", stub.Last!.Headers.Authorization!.Scheme);
            Assert.Equal("expk_abc", stub.Last.Headers.Authorization.Parameter);
            Assert.Equal("https://www.example.com/api/content/v1/version", stub.Last.RequestUri!.ToString());
            Assert.StartsWith("ExponentialCMS.Client/", stub.Last.Headers.UserAgent.ToString());
        }

        [Fact]
        public async Task PrefersTheTokenProviderAndTheAccessToken()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, VersionJson));
            using var client = Client(stub, new ExponentialClientOptions
            {
                ApiKey = "expk_abc",
                AccessToken = "token-1",
                TokenProvider = _ => Task.FromResult<string?>("token-2"),
            });
            await client.GetVersionAsync();
            Assert.Equal("token-2", stub.Last!.Headers.Authorization!.Parameter);

            client.Options.TokenProvider = null;
            await client.GetVersionAsync();
            Assert.Equal("token-1", stub.Last!.Headers.Authorization!.Parameter);
        }

        [Fact]
        public async Task AnonymousRequestsHaveNoAuthorization()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, VersionJson));
            using var client = Client(stub, new ExponentialClientOptions());
            await client.GetVersionAsync();
            Assert.Null(stub.Last!.Headers.Authorization);
        }

        [Fact]
        public async Task BuildsTheQueryWithDefaultsAndEnumerations()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, PageJson));
            using var client = Client(stub, new ExponentialClientOptions { Language = "ger-DE" });

            await client.ListChildrenAsync(
                42, limit: 10, sort: SortField.ClassIdentifier, order: SortOrder.Desc, classes: "article,blog post", depth: 2);

            Assert.Equal(
                "/api/content/v1/locations/42/children?lang=ger-DE&limit=10&sort=CLASS_IDENTIFIER&order=DESC&class=article%2Cblog%20post&depth=2",
                stub.Last!.RequestUri!.PathAndQuery);

            await client.SearchAsync("a&b", lang: "eng-GB");
            Assert.Contains("q=a%26b", stub.Last!.RequestUri!.Query);
            Assert.Contains("lang=eng-GB", stub.Last.RequestUri.Query);
        }

        [Fact]
        public async Task EscapesPathSegments()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.NotFound, "{}"));
            using var client = Client(stub, new ExponentialClientOptions());
            await Assert.ThrowsAsync<ExponentialNotFoundException>(() => client.GetContentByRemoteIdAsync("a/b c"));
            Assert.EndsWith("/api/content/v1/content/remote/a%2Fb%20c", stub.Last!.RequestUri!.AbsoluteUri);
        }

        [Fact]
        public async Task MapsProblemsToTypedExceptions()
        {
            var stub = new StubHandler(_ => Json(
                HttpStatusCode.NotFound,
                "{\"type\":\"about:blank\",\"title\":\"Not found\",\"status\":404,\"detail\":\"No content 5.\",\"code\":\"not_found\",\"requestId\":\"r-1\"}",
                "application/problem+json"));
            using var client = Client(stub, new ExponentialClientOptions());

            var e = await Assert.ThrowsAsync<ExponentialNotFoundException>(() => client.GetContentAsync(5));

            Assert.Equal(404, e.StatusCode);
            Assert.Equal(ProblemCodes.NotFound, e.Code);
            Assert.Equal("r-1", e.RequestId);
            Assert.Equal("No content 5.", e.Problem!.Detail);
            Assert.Contains("Not found: No content 5.", e.Message);
        }

        [Fact]
        public async Task RateLimitCarriesRetryAfter()
        {
            var stub = new StubHandler(_ =>
            {
                var response = Json((HttpStatusCode)429, "{\"type\":\"about:blank\",\"title\":\"Too many\",\"status\":429,\"code\":\"rate_limited\"}");
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
                return response;
            });
            using var client = Client(stub, new ExponentialClientOptions());

            var e = await Assert.ThrowsAsync<ExponentialRateLimitedException>(() => client.GetVersionAsync());
            Assert.Equal(TimeSpan.FromSeconds(30), e.RetryAfter);
        }

        [Fact]
        public async Task ServerErrorsWithoutProblemStillHaveTheirKind()
        {
            var stub = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("<html>bad gateway</html>", Encoding.UTF8, "text/html"),
            });
            using var client = Client(stub, new ExponentialClientOptions());

            var e = await Assert.ThrowsAsync<ExponentialServerException>(() => client.GetVersionAsync());
            Assert.Equal(502, e.StatusCode);
            Assert.Null(e.Problem);
            Assert.Contains("bad gateway", e.ResponseBody);
        }

        [Fact]
        public async Task NotModifiedHasNoValue()
        {
            var stub = new StubHandler(request =>
            {
                Assert.Equal("\"e1\"", request.Headers.IfNoneMatch.Single().ToString());
                var response = new HttpResponseMessage(HttpStatusCode.NotModified);
                response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"e1\"");
                return response;
            });
            using var client = Client(stub, new ExponentialClientOptions());

            var answer = await client.GetLocationWithResponseAsync(2, ifNoneMatch: "\"e1\"");

            Assert.True(answer.NotModified);
            Assert.Equal(304, answer.StatusCode);
            Assert.Null(answer.Value);
            Assert.Equal("\"e1\"", answer.ETag);
        }

        private const string DraftJson =
            "{\"objectId\":101,\"version\":3,\"status\":\"draft\",\"creatorId\":14,\"mine\":true," +
            "\"created\":\"2026-12-23T10:00:00+00:00\",\"modified\":\"2026-12-23T10:05:00+00:00\",\"initialLanguage\":\"eng-GB\",\"languages\":[\"eng-GB\"]}";

        [Fact]
        public async Task SendsIfMatchOnADraftWrite()
        {
            var stub = new StubHandler(request =>
            {
                var response = Json(HttpStatusCode.OK, DraftJson);
                response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"d4\"");
                return response;
            });
            using var client = Client(stub, new ExponentialClientOptions());
            var body = new EditorialDraftsUpdateRequest { Fields = new List<EditorialField> { new EditorialField { Identifier = "title", Value = "Hello" } } };

            var answer = await client.EditorialDraftsUpdateWithResponseAsync(101, 3, body, ifMatch: "\"d3\"");

            Assert.Equal(new HttpMethod("PATCH"), stub.Last!.Method);
            Assert.Equal("https://www.example.com/api/content/v1/editorial/objects/101/versions/3", stub.Last.RequestUri!.ToString());
            Assert.Equal("\"d3\"", stub.Last.Headers.GetValues("If-Match").Single());
            Assert.False(stub.Last.Headers.Contains("If-None-Match"));
            Assert.Equal(3L, answer.Value!.Version);
            Assert.Equal("\"d4\"", answer.ETag);

            await client.EditorialDraftsUpdateAsync(101, 3, body);
            Assert.False(stub.Last!.Headers.Contains("If-Match"));
        }

        [Fact]
        public async Task AStaleIfMatchIsAPreconditionFailure()
        {
            var stub = new StubHandler(_ => Json((HttpStatusCode)412,
                "{\"type\":\"urn:exponential:problem:conflict\",\"title\":\"Conflict\",\"status\":412,\"code\":\"conflict\"}", "application/problem+json"));
            using var client = Client(stub, new ExponentialClientOptions());

            var e = await Assert.ThrowsAnyAsync<ExponentialApiException>(() => client.EditorialDraftsPublishAsync(101, 3, ifMatch: "\"d3\""));

            Assert.Equal(412, e.StatusCode);
            Assert.Equal("\"d3\"", stub.Last!.Headers.GetValues("If-Match").Single());
        }

        [Fact]
        public async Task CancellationIsPassedOn()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, VersionJson));
            using var client = Client(stub, new ExponentialClientOptions());
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetVersionAsync(cancelled.Token));
        }

        [Fact]
        public async Task ReadsFieldsThroughTheContext()
        {
            const string json =
                "{\"id\":1,\"remoteId\":\"r\",\"classIdentifier\":\"article\",\"className\":\"Article\",\"name\":\"N\",\"language\":\"eng-GB\"," +
                "\"languages\":[\"eng-GB\"],\"mainLanguage\":\"eng-GB\",\"published\":\"2026-12-01T10:00:00+00:00\",\"modified\":null," +
                "\"ownerId\":14,\"sectionId\":1,\"mainLocationId\":2,\"url\":\"/\",\"location\":null,\"href\":\"h\",\"fields\":{" +
                "\"title\":\"Hello\",\"count\":3,\"body\":{\"html\":\"<p>x</p>\",\"text\":\"x\",\"xml\":null,\"links\":[]}," +
                "\"tags\":[\"a\",\"b\"],\"none\":null}}";
            var stub = new StubHandler(_ => Json(HttpStatusCode.OK, json));
            using var client = Client(stub, new ExponentialClientOptions());

            var content = await client.GetContentAsync(1);

            Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero), content.Published);
            Assert.Null(content.Modified);
            Assert.Null(content.Location);
            Assert.Equal("Hello", content.GetField<string>("title"));
            Assert.Equal(3L, content.GetField<long>("count"));
            Assert.Equal("x", content.GetField<RichText>("body")!.Text);
            Assert.Equal(new List<string> { "a", "b" }, content.GetField<List<string>>("tags"));
            Assert.Null(content.GetField<RichText>("none"));
            Assert.Null(content.GetField<RichText>("missing"));
            Assert.Equal("x", content.GetText("body"));
            Assert.Equal("3", content.GetText("count"));
            Assert.True(content.HasField("none"));
            Assert.Throws<NotSupportedException>(() => content.GetField<Uri>("title"));
        }

        [Fact]
        public void KnowsItsContract()
        {
            Assert.Matches("^[0-9a-f]{12}$", ExponentialClient.ContractSchemaHash);
        }

        private static ExponentialClient Client(StubHandler stub, ExponentialClientOptions options)
        {
            options.BaseUrl ??= new Uri("https://www.example.com");
            return new ExponentialClient(new HttpClient(stub), options);
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body, string mediaType = "application/json")
        {
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        }

        [Fact]
        public async Task PostsAJsonBody()
        {
            string? sent = null;
            string? contentType = null;
            var stub = new StubHandler(request =>
            {
                sent = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                contentType = request.Content.Headers.ContentType!.MediaType;
                return Json(HttpStatusCode.OK,
                    "{\"id\":5,\"kind\":\"node\",\"nodeId\":59,\"name\":\"About us\",\"folderId\":0,\"readable\":true,\"url\":\"/About-us\"}");
            });
            using var client = Client(stub, new ExponentialClientOptions());

            var bookmark = await client.BookmarksAddAsync(new BookmarksAddRequest { NodeId = 59 });

            Assert.Equal(5L, bookmark.Id);
            Assert.Equal(HttpMethod.Post, stub.Last!.Method);
            Assert.Equal("https://www.example.com/api/content/v1/bookmarks/bookmarks", stub.Last.RequestUri!.ToString());
            Assert.Equal("application/json", contentType);
            Assert.Contains("\"nodeId\":59", sent);
        }

        [Fact]
        public async Task ResolveSendsTheAliasAsUrlAliasAndPath()
        {
            var stub = new StubHandler(_ => Json(HttpStatusCode.NotFound,
                "{\"type\":\"urn:exponential:problem:not_found\",\"title\":\"Not found\",\"status\":404,\"code\":\"not_found\"}", "application/problem+json"));
            using var client = Client(stub, new ExponentialClientOptions());

            await Assert.ThrowsAsync<ExponentialNotFoundException>(() => client.ResolveAsync("/About-us"));

            var query = Uri.UnescapeDataString(stub.Last!.RequestUri!.Query);
            Assert.Contains("urlAlias=/About-us", query);
            Assert.Contains("path=/About-us", query);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = answer;

            public HttpRequestMessage? Last { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Last = request;
                return Task.FromResult(_answer(request));
            }
        }
    }
}

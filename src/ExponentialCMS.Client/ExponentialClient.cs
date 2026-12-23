// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace ExponentialCMS.Client
{
    /// <summary>
    /// The client of the Exponential content REST API (<c>/api/content/v1</c>) of one installation. One instance per site
    /// is meant to live as long as the application: it is safe to use from several threads at once.
    /// </summary>
    /// <example>
    /// <code>
    /// using var client = new ExponentialClient(new ExponentialClientOptions
    /// {
    ///     BaseUrl = new Uri("https://demo.exponential.earth"),
    ///     ApiKey = Environment.GetEnvironmentVariable("EXP_API_KEY"), // optional
    /// });
    /// ContractVersion version = await client.GetVersionAsync();
    /// ContentPage page = await client.ListChildrenAsync(2, limit: 20);
    /// </code>
    /// </example>
    public sealed partial class ExponentialClient : IDisposable
    {
        private const string JsonMediaType = "application/json";
        private const string ProblemMediaType = "application/problem+json";

        private readonly HttpClient _http;
        private readonly bool _ownsHttpClient;

        /// <summary>Creates a client with its own <see cref="HttpClient"/>, disposed with the client.</summary>
        /// <param name="options">The site and the credentials.</param>
        public ExponentialClient(ExponentialClientOptions options)
            : this(new HttpClient(), options, true)
        {
            if (options.Timeout is TimeSpan timeout)
            {
                _http.Timeout = timeout;
            }
        }

        /// <summary>Creates a client for a site without credentials (anonymous reads).</summary>
        /// <param name="baseUrl">The address of the site (https://www.example.com) or of its API.</param>
        public ExponentialClient(Uri baseUrl)
            : this(new ExponentialClientOptions { BaseUrl = baseUrl })
        {
        }

        /// <summary>
        /// Creates a client on an <see cref="HttpClient"/> the caller owns (from <c>IHttpClientFactory</c>, or with its own
        /// handler); it is not disposed with the client.
        /// </summary>
        /// <param name="httpClient">The HTTP client to send the requests with.</param>
        /// <param name="options">The site and the credentials.</param>
        public ExponentialClient(HttpClient httpClient, ExponentialClientOptions options)
            : this(httpClient, options, false)
        {
        }

        private ExponentialClient(HttpClient httpClient, ExponentialClientOptions options, bool ownsHttpClient)
        {
            _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            Options = options ?? throw new ArgumentNullException(nameof(options));
            _ownsHttpClient = ownsHttpClient;
            ApiBaseUrl = BuildApiBaseUrl(options);
        }

        /// <summary>The options the client was created with.</summary>
        public ExponentialClientOptions Options { get; }

        /// <summary>The address every operation is relative to, ending in <c>/api/content/v1/</c>.</summary>
        public Uri ApiBaseUrl { get; }

        /// <summary>The schema hash of the contract this client was generated from (<c>schema/SOURCE.json</c>).</summary>
        public static string ContractSchemaHash => GeneratedContract.SchemaHash;

        /// <summary>Disposes the HTTP client when the client created it.</summary>
        public void Dispose()
        {
            if (_ownsHttpClient)
            {
                _http.Dispose();
            }
        }

        internal static Uri BuildApiBaseUrl(ExponentialClientOptions options)
        {
            if (options.BaseUrl is null)
            {
                throw new ArgumentException("ExponentialClientOptions.BaseUrl is required.", nameof(options));
            }

            if (!options.BaseUrl.IsAbsoluteUri)
            {
                throw new ArgumentException("ExponentialClientOptions.BaseUrl must be an absolute address.", nameof(options));
            }

            var apiPath = (options.ApiPath ?? ExponentialClientOptions.DefaultApiPath).Trim('/');
            var builder = new UriBuilder(options.BaseUrl) { Query = string.Empty, Fragment = string.Empty };
            var path = builder.Path.TrimEnd('/');
            if (!path.EndsWith("/" + apiPath, StringComparison.OrdinalIgnoreCase))
            {
                path = path + "/" + apiPath;
            }

            builder.Path = path + "/";
            return builder.Uri;
        }

        internal static string PathSegment(long value) => value.ToString(CultureInfo.InvariantCulture);

        internal static string PathSegment(string value)
        {
            if (value is null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            return Uri.EscapeDataString(value);
        }

        internal async Task<ExponentialResponse<T>> SendAsync<T>(
            string method,
            string relativePath,
            QueryBuilder query,
            string? ifNoneMatch,
            string? ifMatch,
            byte[]? body,
            JsonTypeInfo<T> typeInfo,
            CancellationToken cancellationToken)
        {
            var uri = new Uri(ApiBaseUrl, relativePath + query.ToQueryString());
            using var request = new HttpRequestMessage(new HttpMethod(method), uri);
            if (body is not null)
            {
                request.Content = new ByteArrayContent(body);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue(JsonMediaType);
            }

            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(ProblemMediaType));
            request.Headers.TryAddWithoutValidation("User-Agent", Options.UserAgent ?? ExponentialClientOptions.DefaultUserAgent);
            if (!string.IsNullOrEmpty(ifNoneMatch))
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
            }

            if (!string.IsNullOrEmpty(ifMatch))
            {
                request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            }

            var token = await GetTokenAsync(cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new ExponentialResponse<T>(status, default, true, response);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw await CreateExceptionAsync(response, cancellationToken).ConfigureAwait(false);
            }

            if (response.Content is null)
            {
                throw new ExponentialApiException(status, null, null, "The answer of " + uri.AbsolutePath + " is empty.");
            }

            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            T? value;
            try
            {
                value = await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException e)
            {
                throw new ExponentialApiException(
                    status,
                    null,
                    null,
                    "The answer of " + uri.AbsolutePath + " is not the JSON the contract describes: " + e.Message,
                    e);
            }

            if (value is null)
            {
                throw new ExponentialApiException(status, null, null, "The answer of " + uri.AbsolutePath + " is empty.");
            }

            return new ExponentialResponse<T>(status, value, false, response);
        }

        private async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
        {
            if (Options.TokenProvider is { } provider)
            {
                var token = await provider(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(token))
                {
                    return token;
                }
            }

            return !string.IsNullOrEmpty(Options.AccessToken) ? Options.AccessToken : Options.ApiKey;
        }

        private static async Task<ExponentialApiException> CreateExceptionAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
        {
            var status = (int)response.StatusCode;
            string? body = null;
            Problem? problem = null;
            try
            {
                body = response.Content is null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (body is not null && body.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    problem = JsonSerializer.Deserialize(body, ExponentialJsonContext.Default.Problem);
                }
            }
            catch (JsonException)
            {
                problem = null;
            }
            catch (IOException)
            {
                body = null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (problem is not null && string.IsNullOrEmpty(problem.Title) && string.IsNullOrEmpty(problem.Code))
            {
                problem = null;
            }

            TimeSpan? retryAfter = null;
            if (response.Headers.RetryAfter is { } header)
            {
                if (header.Delta is TimeSpan delta)
                {
                    retryAfter = delta;
                }
                else if (header.Date is DateTimeOffset date)
                {
                    var wait = date - DateTimeOffset.UtcNow;
                    retryAfter = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
                }
            }

            var snippet = body is null ? null : (body.Length > 2000 ? body.Substring(0, 2000) : body);
            return ExponentialApiException.Create(status, problem, snippet, retryAfter, response.RequestMessage?.RequestUri);
        }

        /// <summary>
        /// The content at a URL alias of the site (<c>GET /resolve</c>), e.g. <c>/About-us</c>. The alias is sent as
        /// <c>urlAlias</c> and as the deprecated <c>path</c>: a kernel before the 6.0.15 contract knows only
        /// <c>path</c>, a current one takes <c>urlAlias</c> when both are sent.
        /// </summary>
        /// <param name="urlAlias">The URL alias; / is the root of the siteaccess.</param>
        /// <param name="lang">The translation to read; default: the client's language.</param>
        /// <param name="imageAliases">Comma separated image aliases each image field lists.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The content at the alias.</returns>
        public Task<Content> ResolveAsync(string urlAlias, string? lang = null, string? imageAliases = null,
            CancellationToken cancellationToken = default)
            => ResolvePathAsync(urlAlias, urlAlias, lang, imageAliases, cancellationToken);
    }

    /// <summary>The settings of an <see cref="ExponentialClient"/>.</summary>
    public sealed class ExponentialClientOptions
    {
        /// <summary>The path of the content API below the site, used when <see cref="BaseUrl"/> does not end in it.</summary>
        public const string DefaultApiPath = "api/content/v1";

        /// <summary>The User-Agent sent when <see cref="UserAgent"/> is not set.</summary>
        public static readonly string DefaultUserAgent = "ExponentialCMS.Client/" +
            (typeof(ExponentialClientOptions).Assembly.GetName().Version?.ToString(3) ?? "0");

        /// <summary>
        /// The address of the site (https://www.example.com, or a siteaccess such as https://www.example.com/eng) or
        /// directly of its API (https://www.example.com/api/content/v1).
        /// </summary>
        public Uri? BaseUrl { get; set; }

        /// <summary>The path of the API below <see cref="BaseUrl"/> (default <c>api/content/v1</c>).</summary>
        public string? ApiPath { get; set; }

        /// <summary>
        /// A personal API key (<c>expk_...</c>, scope <c>read</c>); sent as <c>Authorization: Bearer</c>. Without a key or
        /// token the requests run as the anonymous user of the site.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>An OAuth2 access token; sent as <c>Authorization: Bearer</c> and preferred to <see cref="ApiKey"/>.</summary>
        public string? AccessToken { get; set; }

        /// <summary>
        /// Called before every request for a current bearer token (an OAuth2 token that is refreshed); when it answers
        /// null or empty, <see cref="AccessToken"/> and then <see cref="ApiKey"/> are used.
        /// </summary>
        public Func<CancellationToken, Task<string?>>? TokenProvider { get; set; }

        /// <summary>The translation to read (eng-GB) when an operation is not given one; default: the siteaccess languages.</summary>
        public string? Language { get; set; }

        /// <summary>Comma separated image aliases image fields list when an operation is not given any.</summary>
        public string? ImageAliases { get; set; }

        /// <summary>The timeout of the HTTP client the client creates (default 100 seconds); not applied to a given one.</summary>
        public TimeSpan? Timeout { get; set; }

        /// <summary>The User-Agent header (default <c>ExponentialCMS.Client/&lt;version&gt;</c>).</summary>
        public string? UserAgent { get; set; }
    }

    /// <summary>An answer with its status and the headers the contract names.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    public sealed class ExponentialResponse<T>
    {
        internal ExponentialResponse(int statusCode, T? value, bool notModified, HttpResponseMessage response)
        {
            StatusCode = statusCode;
            Value = value;
            NotModified = notModified;
            ETag = response.Headers.ETag?.ToString() ?? Header(response, "ETag");
            SchemaHash = Header(response, "X-Exponential-Schema");
            CacheTags = Header(response, "X-Exponential-Cache-Tags");
        }

        /// <summary>The HTTP status (200, or 304 when <see cref="NotModified"/>).</summary>
        public int StatusCode { get; }

        /// <summary>The value; default when <see cref="NotModified"/>.</summary>
        public T? Value { get; }

        /// <summary>True when the ETag given as If-None-Match is still current: the caller's copy is up to date.</summary>
        public bool NotModified { get; }

        /// <summary>The ETag of the answer, for the next If-None-Match.</summary>
        public string? ETag { get; }

        /// <summary>
        /// The schema hash of the contract the server follows (X-Exponential-Schema). When it differs from
        /// <see cref="ExponentialClient.ContractSchemaHash"/>, the server's contract changed since this client was generated.
        /// </summary>
        public string? SchemaHash { get; }

        /// <summary>The cache tags of the answer (X-Exponential-Cache-Tags), for purging.</summary>
        public string? CacheTags { get; }

        private static string? Header(HttpResponseMessage response, string name)
        {
            if (response.Headers.TryGetValues(name, out var values))
            {
                return values.FirstOrDefault();
            }

            // .NET Framework leaves Content null on answers without a body (304).
            return response.Content is not null && response.Content.Headers.TryGetValues(name, out var contentValues)
                ? contentValues.FirstOrDefault()
                : null;
        }
    }
}

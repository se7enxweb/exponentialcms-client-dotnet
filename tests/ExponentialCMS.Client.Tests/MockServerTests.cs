// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExponentialCMS.Client;
using Xunit;

namespace ExponentialCMS.Client.Tests
{
    /// <summary>
    /// The client against tests/mock_server.py (a stand-in for an installation): run when EXP_MOCK_URL names it
    /// (CI starts it), passed over without it.
    /// </summary>
    public class MockServerTests
    {
        private static readonly string? MockUrl = Environment.GetEnvironmentVariable("EXP_MOCK_URL");

        [Fact]
        public async Task Version()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var answer = await client.GetVersionWithResponseAsync();
            Assert.Equal(1L, answer.Value!.Api);
            Assert.Equal(answer.Value.SchemaHash, answer.SchemaHash);
            Assert.Equal("6.0.15stable", answer.Value.Kernel);
        }

        [Fact]
        public async Task ContentByIdRemoteIdPathAndLocation()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var byId = await client.GetContentAsync(101);
            Assert.Equal("Fitness basics", byId.Name);
            Assert.Equal(201L, byId.Location!.Id);
            Assert.Equal("How to start with fitness.", byId.GetField<RichText>("body")!.Text);
            var image = byId.GetField<Image>("image")!;
            Assert.Equal(1200L, image.Width);
            Assert.Equal(40L, image.FocalPoint!.Y);
            Assert.Equal("small", image.Variations.Single().Alias);
            Assert.Null((await client.GetContentAsync(102)).GetField<Image>("image"));

            Assert.Equal(103L, (await client.GetContentByRemoteIdAsync("remote-103")).Id);
            Assert.Equal(102L, (await client.ResolvePathAsync("/healthy-breakfast")).Id);
            Assert.Equal(1L, (await client.ResolvePathAsync("/")).Id);
            Assert.Equal("Home", (await client.GetLocationAsync(2)).Name);
        }

        [Fact]
        public async Task ChildrenPageByPage()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var first = await client.ListChildrenAsync(2, limit: 2);
            Assert.Equal(3L, first.Total);
            Assert.Equal(2, first.Items.Count);
            Assert.NotNull(first.NextCursor);

            var all = new List<string>();
            await foreach (var item in client.EnumerateChildrenAsync(2, pageSize: 2))
            {
                all.Add(item.Name);
            }

            Assert.Equal(new[] { "Fitness basics", "Healthy breakfast", "Running in winter" }, all);

            var folders = await client.ListChildrenAsync(2, classes: "folder");
            Assert.Equal("Running in winter", folders.Items.Single().Name);
        }

        [Fact]
        public async Task Search()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var hits = await client.SearchAsync("fitness");
            Assert.Equal(2L, hits.Total);

            var all = new List<long>();
            await foreach (var item in client.EnumerateSearchAsync("fitness", pageSize: 1))
            {
                all.Add(item.Id);
            }

            Assert.Equal(new[] { 101L, 102L }, all);
        }

        [Fact]
        public async Task ClassesAndContract()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var classes = await client.ListClassesAsync();
            Assert.Equal(new[] { "article", "folder" }, classes.Items.Select(c => c.Identifier));
            Assert.True((await client.GetClassAsync("folder")).Container);
            await Assert.ThrowsAsync<ExponentialNotFoundException>(() => client.GetClassAsync("nothing"));

            var document = await client.GetOpenApiDocumentAsync();
            Assert.StartsWith("3.1", document.GetProperty("openapi").GetString());
        }

        [Fact]
        public async Task ETagsAndErrors()
        {
            using var client = Client();
            if (client is null)
            {
                return;
            }

            var answer = await client.GetContentWithResponseAsync(101);
            Assert.NotNull(answer.ETag);
            Assert.NotNull(answer.CacheTags);
            var again = await client.GetContentWithResponseAsync(101, ifNoneMatch: answer.ETag);
            Assert.True(again.NotModified);

            var missing = await Assert.ThrowsAsync<ExponentialNotFoundException>(() => client.GetLocationAsync(999));
            Assert.Equal("mock-1", missing.RequestId);

            using var badKey = Client("expk_wrong")!;
            var unauthorized = await Assert.ThrowsAsync<ExponentialUnauthorizedException>(() => badKey.GetVersionAsync());
            Assert.Equal(ProblemCodes.Unauthorized, unauthorized.Code);

            using var goodKey = Client("expk_test")!;
            Assert.Equal(1L, (await goodKey.GetVersionAsync()).Api);
        }

        private static ExponentialClient? Client(string? apiKey = null)
        {
            if (string.IsNullOrEmpty(MockUrl))
            {
                return null;
            }

            return new ExponentialClient(new ExponentialClientOptions { BaseUrl = new Uri(MockUrl), ApiKey = apiKey });
        }
    }
}

// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
// Reads a site: its contract version, the content below a location and a search.
// Usage: dotnet run --project examples/ExponentialCMS.Example -- [site address] [location id] [search words]
using System;
using System.Threading.Tasks;
using ExponentialCMS.Client;

var site = args.Length > 0 ? args[0] : "https://demo.exponential.earth";
var locationId = args.Length > 1 ? long.Parse(args[1]) : 2;
var words = args.Length > 2 ? args[2] : "fitness";

using var client = new ExponentialClient(new ExponentialClientOptions
{
    BaseUrl = new Uri(site),
    ApiKey = Environment.GetEnvironmentVariable("EXP_API_KEY"),
});

try
{
    var version = await client.GetVersionWithResponseAsync();
    Console.WriteLine($"{site}: kernel {version.Value!.Kernel}, API {version.Value.Api}, schema {version.SchemaHash}" +
        (version.SchemaHash == ExponentialClient.ContractSchemaHash ? string.Empty : $" (this client: {ExponentialClient.ContractSchemaHash})"));

    var location = await client.GetLocationAsync(locationId);
    Console.WriteLine($"{location.Name} ({location.ClassIdentifier}):");
    await foreach (var item in client.EnumerateChildrenAsync(locationId, pageSize: 25))
    {
        Console.WriteLine($"  {item.Location?.Id,6}  {item.ClassIdentifier,-16} {item.Name}");
    }

    var hits = await client.SearchAsync(words, limit: 5);
    Console.WriteLine($"Search \"{words}\": {hits.Total} hits");
    foreach (var hit in hits.Items)
    {
        Console.WriteLine($"  {hit.Name}: {Shorten(hit.GetText("body") ?? hit.GetText("description"))}");
    }

    return 0;
}
catch (ExponentialApiException e)
{
    Console.Error.WriteLine($"{e.GetType().Name}: {e.Message}");
    return 1;
}

static string Shorten(string? text) => text is null ? string.Empty : (text.Length > 60 ? text.Substring(0, 60) + "..." : text);

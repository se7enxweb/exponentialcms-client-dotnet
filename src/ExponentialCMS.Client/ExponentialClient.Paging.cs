// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace ExponentialCMS.Client
{
    public sealed partial class ExponentialClient
    {
        /// <summary>
        /// All content below a location, page by page (following <see cref="ContentPage.NextCursor"/>) as the items are
        /// consumed: <c>await foreach (var item in client.EnumerateChildrenAsync(2)) { ... }</c>.
        /// </summary>
        /// <param name="locationId">The location (node) id.</param>
        /// <param name="classes">Comma separated class identifiers: only these.</param>
        /// <param name="depth">How deep (default 1: the children).</param>
        /// <param name="sort">What the list is sorted by; default: the sorting of the parent location.</param>
        /// <param name="order">ASC or DESC (with sort).</param>
        /// <param name="pageSize">Items per request (default: the server's).</param>
        /// <param name="lang">The translation to read; default: <see cref="ExponentialClientOptions.Language"/>.</param>
        /// <param name="cancellationToken">Cancels the requests.</param>
        /// <returns>The items, in the order of the server.</returns>
        public async IAsyncEnumerable<Content> EnumerateChildrenAsync(
            long locationId,
            string? classes = null,
            int? depth = null,
            SortField? sort = null,
            SortOrder? order = null,
            int? pageSize = null,
            string? lang = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string? cursor = null;
            do
            {
                var page = await ListChildrenAsync(
                    locationId, lang: lang, limit: pageSize, cursor: cursor, sort: sort, order: order, classes: classes,
                    depth: depth, cancellationToken: cancellationToken).ConfigureAwait(false);
                foreach (var item in page.Items)
                {
                    yield return item;
                }

                cursor = page.Items.Count == 0 ? null : page.NextCursor;
            }
            while (cursor is not null);
        }

        /// <summary>All search hits, page by page (following <see cref="ContentPage.NextCursor"/>) as they are consumed.</summary>
        /// <param name="q">The words to search for.</param>
        /// <param name="classes">Comma separated class identifiers: only these.</param>
        /// <param name="parentLocationId">Only items below this location (default: the root of the siteaccess).</param>
        /// <param name="pageSize">Items per request (default: the server's).</param>
        /// <param name="lang">The translation to read; default: <see cref="ExponentialClientOptions.Language"/>.</param>
        /// <param name="cancellationToken">Cancels the requests.</param>
        /// <returns>The hits, best first.</returns>
        public async IAsyncEnumerable<Content> EnumerateSearchAsync(
            string q,
            string? classes = null,
            long? parentLocationId = null,
            int? pageSize = null,
            string? lang = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string? cursor = null;
            do
            {
                var page = await SearchAsync(
                    q, classes: classes, parentLocationId: parentLocationId, lang: lang, limit: pageSize, cursor: cursor,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                foreach (var item in page.Items)
                {
                    yield return item;
                }

                cursor = page.Items.Count == 0 ? null : page.NextCursor;
            }
            while (cursor is not null);
        }
    }
}

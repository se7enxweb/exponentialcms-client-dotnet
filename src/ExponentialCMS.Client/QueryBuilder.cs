// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ExponentialCMS.Client
{
    /// <summary>The query string of a request; parameters without a value are left out.</summary>
    internal sealed class QueryBuilder
    {
        private readonly List<KeyValuePair<string, string>> _parameters = new List<KeyValuePair<string, string>>();

        public void Add(string name, string? value)
        {
            if (value is not null)
            {
                _parameters.Add(new KeyValuePair<string, string>(name, value));
            }
        }

        public void Add(string name, long? value) => Add(name, value?.ToString(CultureInfo.InvariantCulture));

        public void Add(string name, int? value) => Add(name, value?.ToString(CultureInfo.InvariantCulture));

        public void Add(string name, bool? value) => Add(name, value is null ? null : (value.Value ? "true" : "false"));

        public string ToQueryString()
        {
            if (_parameters.Count == 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            foreach (var parameter in _parameters)
            {
                builder.Append(builder.Length == 0 ? '?' : '&');
                builder.Append(Uri.EscapeDataString(parameter.Key));
                builder.Append('=');
                builder.Append(Uri.EscapeDataString(parameter.Value));
            }

            return builder.ToString();
        }
    }
}

// SPDX-License-Identifier: MIT OR LGPL-2.1-or-later OR GPL-2.0-or-later
using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ExponentialCMS.Client
{
    /// <summary>Reading the fields of content: their values depend on the class, so they arrive as JSON.</summary>
    public partial class ContentBase
    {
        /// <summary>Whether the content has a field with this identifier.</summary>
        /// <param name="identifier">The field identifier (title, body, image ...).</param>
        /// <returns>True when the field is there (its value may be null).</returns>
        public bool HasField(string identifier) => Fields.ContainsKey(identifier);

        /// <summary>
        /// The value of a field as a type of the contract (<see cref="RichText"/>, <see cref="Image"/>,
        /// <see cref="Link"/>, <c>List&lt;ContentReference&gt;</c>, <c>string</c>, <c>long</c> ...), read without
        /// reflection through <see cref="ExponentialJsonContext"/>.
        /// </summary>
        /// <typeparam name="T">A type registered in <see cref="ExponentialJsonContext"/>.</typeparam>
        /// <param name="identifier">The field identifier.</param>
        /// <returns>The value; default when the field is not there or null.</returns>
        /// <exception cref="NotSupportedException">The type is not one of the contract.</exception>
        /// <exception cref="JsonException">The value is not of that type.</exception>
        public T? GetField<T>(string identifier)
        {
            if (!Fields.TryGetValue(identifier, out var element) || element.ValueKind == JsonValueKind.Null
                || element.ValueKind == JsonValueKind.Undefined)
            {
                return default;
            }

            if (ExponentialJsonContext.Default.GetTypeInfo(typeof(T)) is not JsonTypeInfo<T> typeInfo)
            {
                throw new NotSupportedException(typeof(T).FullName + " is not a type of ExponentialJsonContext.");
            }

            return JsonSerializer.Deserialize(element, typeInfo);
        }

        /// <summary>The value of a field with your own type information (a context of your own for your own types).</summary>
        /// <typeparam name="T">The type to read.</typeparam>
        /// <param name="identifier">The field identifier.</param>
        /// <param name="typeInfo">The type information to read it with.</param>
        /// <returns>The value; default when the field is not there or null.</returns>
        public T? GetField<T>(string identifier, JsonTypeInfo<T> typeInfo)
        {
            if (!Fields.TryGetValue(identifier, out var element) || element.ValueKind == JsonValueKind.Null
                || element.ValueKind == JsonValueKind.Undefined)
            {
                return default;
            }

            return JsonSerializer.Deserialize(element, typeInfo);
        }

        /// <summary>
        /// The text of a field: a string or number as it is, the plain text of a rich text field, the <c>text</c> or
        /// <c>name</c> of other values; null when there is none.
        /// </summary>
        /// <param name="identifier">The field identifier.</param>
        /// <returns>The text, or null.</returns>
        public string? GetText(string identifier)
        {
            if (!Fields.TryGetValue(identifier, out var element))
            {
                return null;
            }

            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    return element.GetString();
                case JsonValueKind.Number:
                case JsonValueKind.True:
                case JsonValueKind.False:
                    return element.GetRawText();
                case JsonValueKind.Object:
                    foreach (var name in new[] { "text", "name", "title", "url" })
                    {
                        if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                        {
                            return value.GetString();
                        }
                    }

                    return null;
                default:
                    return null;
            }
        }
    }
}

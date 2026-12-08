// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Collections.Specialized;
using System.Globalization;
using System.Web;

namespace Refit.Documentation.Paging;

/// <summary>Reads the parts of a request that the mocked services answer from.</summary>
internal static class MockQuery
{
    /// <summary>Gets the request URI.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The request URI.</returns>
    /// <exception cref="InvalidOperationException">The request has no URI.</exception>
    internal static Uri RequestUri(HttpRequestMessage request) =>
        request.RequestUri ?? throw new InvalidOperationException("The mocked service needs a request URI.");

    /// <summary>Parses the request's query string.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The query values by name.</returns>
    internal static NameValueCollection Parse(HttpRequestMessage request) =>
        HttpUtility.ParseQueryString(RequestUri(request).Query);

    /// <summary>Reads a query value that the client always sends.</summary>
    /// <param name="query">The query values.</param>
    /// <param name="name">The query name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">The query value is missing.</exception>
    internal static string Required(NameValueCollection query, string name) =>
        query[name] ?? throw new InvalidOperationException($"The mocked service needs the '{name}' query value.");

    /// <summary>Reads a whole-number query value that the client always sends.</summary>
    /// <param name="query">The query values.</param>
    /// <param name="name">The query name.</param>
    /// <returns>The number.</returns>
    internal static int RequiredInt(NameValueCollection query, string name) =>
        int.Parse(Required(query, name), CultureInfo.InvariantCulture);

    /// <summary>Reads a query value that is absent on the first page.</summary>
    /// <param name="query">The query values.</param>
    /// <param name="name">The query name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or empty.</returns>
    internal static string? Optional(NameValueCollection query, string name) =>
        query[name] is { Length: > 0 } value ? value : null;
}

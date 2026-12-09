// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>An interface exercised through both the generated client and the reflection request builder.</summary>
public interface IGeneratedParityApi
{
    /// <summary>Sends a request with one path placeholder.</summary>
    /// <param name="id">The path value; the parity tests also send <see langword="null"/>.</param>
    /// <returns>The response text.</returns>
    [Get("/items/{id}")]
    Task<string> ById(string? id);

    /// <summary>Sends a request with two path placeholders.</summary>
    /// <param name="id">The first path value; the parity tests also send <see langword="null"/>.</param>
    /// <param name="count">The second path value.</param>
    /// <returns>The response text.</returns>
    [Get("/items/{id}/{count}")]
    Task<string> ByIdAndCount(string? id, int count);

    /// <summary>Sends a request with an optional path placeholder.</summary>
    /// <param name="id">The path value, or <see langword="null"/>.</param>
    /// <returns>The response text.</returns>
    [Get("/maybe/{id?}")]
    Task<string> Optional(string? id);

    /// <summary>Sends a request with a catch-all path placeholder.</summary>
    /// <param name="path">The path value; the parity tests also send <see langword="null"/>.</param>
    /// <returns>The response text.</returns>
    [Get("/files/{**path}")]
    Task<string> CatchAll(string? path);

    /// <summary>Sends a request with a path value taken from an object property.</summary>
    /// <param name="path">The object containing the path value.</param>
    /// <returns>The response text.</returns>
    [Get("/object-path/{path.name}")]
    Task<string> ByObjectProperty(ParityQueryObject path);

    /// <summary>Sends a request with scalar query values.</summary>
    /// <param name="q">The text.</param>
    /// <param name="page">The number.</param>
    /// <param name="kind">The enum value.</param>
    /// <param name="when">The date.</param>
    /// <returns>The response text.</returns>
    [Get("/search")]
    Task<string> Scalars(string? q, int? page, TestEnum? kind, DateTime? when);

    /// <summary>Sends a request with a repeated query key.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The response text.</returns>
    [Get("/multi")]
    Task<string> Multi([Query(CollectionFormat.Multi)] string?[] values);

    /// <summary>Sends a request with comma-joined query values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The response text.</returns>
    [Get("/csv")]
    Task<string> Csv([Query(CollectionFormat.Csv)] string?[] values);

    /// <summary>Sends a request with space-joined query values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The response text.</returns>
    [Get("/ssv")]
    Task<string> Ssv([Query(CollectionFormat.Ssv)] string?[] values);

    /// <summary>Sends a request with tab-joined query values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The response text.</returns>
    [Get("/tsv")]
    Task<string> Tsv([Query(CollectionFormat.Tsv)] string?[] values);

    /// <summary>Sends a request with pipe-joined query values.</summary>
    /// <param name="values">The values.</param>
    /// <returns>The response text.</returns>
    [Get("/pipes")]
    Task<string> Pipes([Query(CollectionFormat.Pipes)] string?[] values);

    /// <summary>Sends a request whose query comes from an object.</summary>
    /// <param name="query">The query object.</param>
    /// <returns>The response text.</returns>
    [Get("/object")]
    Task<string> QueryObject(ParityQueryObject query);

    /// <summary>Sends a request with static, dynamic and collection headers.</summary>
    /// <param name="value">The dynamic header value.</param>
    /// <param name="extra">The extra headers.</param>
    /// <returns>The response text.</returns>
    [Get("/headers")]
    [Headers("X-Static: fixed")]
    Task<string> Headers([Header("X-Dynamic")] string? value, [HeaderCollection] IDictionary<string, string> extra);

    /// <summary>Posts a URL-encoded dictionary.</summary>
    /// <param name="form">The form fields.</param>
    /// <returns>The response text.</returns>
    [Post("/form")]
    Task<string> UrlEncoded([Body(BodySerializationMethod.UrlEncoded)] Dictionary<string, string?> form);

    /// <summary>Posts a URL-encoded object.</summary>
    /// <param name="form">The form object.</param>
    /// <returns>The response text.</returns>
    [Post("/formobject")]
    Task<string> UrlEncodedObject([Body(BodySerializationMethod.UrlEncoded)] ParityQueryObject form);
}

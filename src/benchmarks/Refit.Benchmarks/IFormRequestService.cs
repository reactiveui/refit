// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit.Benchmarks;

/// <summary>The form-body and enum request shapes measured by <see cref="GeneratedFormRequestBuildingBenchmarks"/>.</summary>
public interface IFormRequestService
{
    /// <summary>Posts a flat form body.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The HTTP response message.</returns>
    [Post("/form/flat")]
    Task<HttpResponseMessage> FlatAsync([Body(BodySerializationMethod.UrlEncoded)] FormBenchmarkModel body);

    /// <summary>Posts a form body with nested objects.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The HTTP response message.</returns>
    [Post("/form/nested")]
    Task<HttpResponseMessage> NestedAsync([Body(BodySerializationMethod.UrlEncoded)] FormNestedBenchmarkModel body);

    /// <summary>Posts a form body with collection fields.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The HTTP response message.</returns>
    [Post("/form/collections")]
    Task<HttpResponseMessage> CollectionsAsync([Body(BodySerializationMethod.UrlEncoded)] FormCollectionBenchmarkModel body);

    /// <summary>Posts a form body with dictionary fields.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The HTTP response message.</returns>
    [Post("/form/dictionaries")]
    Task<HttpResponseMessage> DictionariesAsync([Body(BodySerializationMethod.UrlEncoded)] FormDictionaryBenchmarkModel body);

    /// <summary>Posts a form body with enum fields.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The HTTP response message.</returns>
    [Post("/form/enums")]
    Task<HttpResponseMessage> EnumsAsync([Body(BodySerializationMethod.UrlEncoded)] FormEnumBenchmarkModel body);

    /// <summary>Sends an enum in the path.</summary>
    /// <param name="sort">The sort order.</param>
    /// <returns>The HTTP response message.</returns>
    [Get("/items/{sort}")]
    Task<HttpResponseMessage> EnumPathAsync(QuerySort sort);

    /// <summary>Sends an enum and an enum collection in the query.</summary>
    /// <param name="sort">The sort order.</param>
    /// <param name="sorts">The further sort orders.</param>
    /// <returns>The HTTP response message.</returns>
    [Get("/items")]
    Task<HttpResponseMessage> EnumQueryAsync(QuerySort sort, [Query(CollectionFormat.Multi)] QuerySort[] sorts);
}

// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;

namespace Refit;

/// <summary>Request body content creation for source-generated requests: JSON, JSON Lines, and URL-encoded forms.</summary>
public static partial class GeneratedRequestRunner
{
    /// <summary>The stack buffer length used to join the rendered elements of a form collection.</summary>
    private const int JoinStackBufferLength = 256;

    /// <summary>Wraps a caller-supplied stream in HTTP content that does not dispose it.</summary>
    /// <param name="stream">The caller-owned request-body stream.</param>
    /// <returns>Stream content that leaves <paramref name="stream"/> open when the request is disposed.</returns>
    /// <remarks>
    /// The stream belongs to the caller, so it is wrapped in a <see cref="NonDisposingStream"/>: disposing the
    /// request (and thus its content) closes only the wrapper, never the caller's stream. Streams Refit opens
    /// itself are sent through a plain owning <c>StreamContent</c> so Refit still closes them.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HttpContent CreateStreamContent(Stream stream) =>
        new StreamContent(new NonDisposingStream(stream));

    /// <summary>Applies the request body coding a body parameter or the settings asked for.</summary>
    /// <param name="content">The content to compress.</param>
    /// <param name="settings">The Refit settings supplying the instance-wide default.</param>
    /// <param name="compression">The coding the body parameter declared, or <see cref="RequestCompression.Default"/> to take the settings'.</param>
    /// <param name="level">How hard to compress, used only when <paramref name="compression"/> names a coding.</param>
    /// <returns>The compressing content, or <paramref name="content"/> unchanged when no coding applies.</returns>
    /// <exception cref="PlatformNotSupportedException">This target framework cannot produce the resolved coding.</exception>
    public static HttpContent CompressBodyContent(
        HttpContent content,
        RefitSettings settings,
        RequestCompression compression,
        CompressionLevel level)
    {
        var (resolved, resolvedLevel) = RequestContentCoding.Resolve(settings, compression, level);

        return resolved is RequestCompression.Default or RequestCompression.None
            ? content
            : RequestContentCoding.Wrap(content, settings, resolved, resolvedLevel);
    }

    /// <summary>Serializes a generated request body using Refit body rules.</summary>
    /// <typeparam name="TBody">The declared body type.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The body value.</param>
    /// <param name="serializationMethod">The configured body serialization method.</param>
    /// <param name="streamBody">Whether serialized content should be streamed into the request.</param>
    /// <returns>The HTTP content for the body.</returns>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by generated callers.")]
    public static HttpContent CreateBodyContent<TBody>(
        RefitSettings settings,
        TBody body,
        BodySerializationMethod serializationMethod,
        bool streamBody)
    {
        if (body is HttpContent httpContent)
        {
            return httpContent;
        }

        if (body is Stream stream)
        {
            return CreateStreamContent(stream);
        }

        if (serializationMethod == BodySerializationMethod.Default && body is string stringBody)
        {
            return new StringContent(stringBody);
        }

        var content = CreateSerializedBodyContent(settings, body, serializationMethod);

        // A synchronously-serialized body is already a buffer (and lets the fast-path engage), so never re-stream it.
        return streamBody && !UsesSynchronousSerialization(settings) ? StreamBodyContent(content) : content;
    }

    /// <summary>Serializes a generated request body as JSON Lines (newline-delimited JSON).</summary>
    /// <typeparam name="TBody">The declared body type.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The enumerable body value.</param>
    /// <returns>The HTTP content for the JSON Lines body.</returns>
    public static HttpContent CreateJsonLinesBodyContent<TBody>(
        RefitSettings settings,
        TBody body)
    {
        if (body is HttpContent httpContent)
        {
            return httpContent;
        }

        if (body is Stream stream)
        {
            return CreateStreamContent(stream);
        }

        var items = body is IEnumerable enumerable and not string
            ? enumerable
            : new[] { (object?)body };

        return new JsonLinesContent(items, settings.ContentSerializer);
    }

    /// <summary>Serializes a generated JSON Lines body declared as a synchronous sequence of a sealed or value element type.</summary>
    /// <typeparam name="TElement">The declared element type.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The sequence body value.</param>
    /// <returns>The HTTP content for the JSON Lines body.</returns>
    /// <remarks>
    /// Elements are serialized as <typeparamref name="TElement"/> only when that writes the same JSON as
    /// <see cref="CreateJsonLinesBodyContent{TBody}"/>, which serializes each element as <see cref="object"/>: the
    /// element type has no derived types and the serializer is the built-in <see cref="SystemTextJsonContentSerializer"/>
    /// with no converter for <see cref="object"/>. Otherwise the body is written exactly as that method writes it.
    /// </remarks>
    public static HttpContent CreateTypedJsonLinesBodyContent<TElement>(
        RefitSettings settings,
        IEnumerable<TElement>? body) =>
        body is null or HttpContent or Stream
            || settings.ContentSerializer is not SystemTextJsonContentSerializer serializer
            || !SystemTextJsonContentSerializer.WritesDeclaredTypeAsObject(typeof(TElement))
            ? CreateJsonLinesBodyContent(settings, body)
            : new JsonLinesContent<TElement>(body, serializer);

    /// <summary>Serializes a generated JSON Lines body declared as an asynchronous sequence.</summary>
    /// <typeparam name="TElement">The declared element type, passed to the serializer for every element.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The asynchronous sequence body value.</param>
    /// <returns>Single-use HTTP content that writes the sequence as it is produced.</returns>
    /// <remarks>A <see langword="null"/> body is written as a single <c>null</c> line, as <see cref="CreateJsonLinesBodyContent{TBody}"/> writes it.</remarks>
    public static HttpContent CreateAsyncJsonLinesBodyContent<TElement>(
        RefitSettings settings,
        IAsyncEnumerable<TElement>? body) =>
        body is null or HttpContent or Stream
            ? CreateJsonLinesBodyContent(settings, body)
            : new JsonLinesContent<TElement>(body, settings.ContentSerializer);

    /// <summary>Serializes a generated URL-encoded request body using the declared body type.</summary>
    /// <typeparam name="TBody">The declared body type.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The body value.</param>
    /// <returns>The HTTP content for the URL-encoded body.</returns>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Generated callers specify the declared body type for AOT-safe form property discovery.")]
    public static HttpContent CreateUrlEncodedBodyContent<TBody>(
        RefitSettings settings,
        TBody body)
    {
        if (body is HttpContent httpContent)
        {
            return httpContent;
        }

        if (body is Stream stream)
        {
            return CreateStreamContent(stream);
        }

        return body is string stringBody
            ? new StringContent(
                StringHelpers.EscapeDataString(stringBody),
                Encoding.UTF8,
                "application/x-www-form-urlencoded")
            : new FormUrlEncodedContent(FormValueMultimap.Create(body, settings));
    }

    /// <summary>Serializes a generated URL-encoded request body using source-generated field descriptors.</summary>
    /// <typeparam name="TBody">The declared body type.</typeparam>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="body">The body value.</param>
    /// <param name="fields">The compile-time field descriptors for the body type.</param>
    /// <returns>The HTTP content for the URL-encoded body.</returns>
    /// <remarks>
    /// The reflection-free path runs only when the configured content serializer resolves field names purely
    /// from attributes the generator already inlined (the built-in <see cref="SystemTextJsonContentSerializer"/>).
    /// For any other serializer the field-name hook may need the runtime <see cref="System.Reflection.PropertyInfo"/>,
    /// so this falls back to the reflection-based <see cref="FormValueMultimap"/>.
    /// </remarks>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Generated callers specify the declared body type for AOT-safe form property discovery.")]
    public static HttpContent CreateUrlEncodedBodyContent<TBody>(
        RefitSettings settings,
        TBody body,
        FormField<TBody>[] fields)
    {
        if (body is HttpContent httpContent)
        {
            return httpContent;
        }

        if (body is Stream stream)
        {
            return CreateStreamContent(stream);
        }

        if (body is string stringBody)
        {
            return new StringContent(
                StringHelpers.EscapeDataString(stringBody),
                Encoding.UTF8,
                "application/x-www-form-urlencoded");
        }

        // The descriptor path only matches the reflection path when the serializer resolves field names from
        // attributes the generator already inlined (a serializer that reports its name style); otherwise fall back.
        var useDescriptors = body is not null and not System.Collections.IDictionary
                             && settings.ContentSerializer is IContentSerializerNameStyle;

        return new FormUrlEncodedContent(
            useDescriptors
                ? FormValueMultimap.CreateFromFields(body, fields, settings, ((IContentSerializerNameStyle)settings.ContentSerializer).NameStyle)
                : FormValueMultimap.Create(body, settings));
    }

    /// <summary>
    /// Finishes a collection whose rendered elements a generated form body added one entry each: keeps them repeated,
    /// or replaces them with one joined entry, per the collection format.
    /// </summary>
    /// <param name="entries">The form entries the generated body is collecting.</param>
    /// <param name="start">The index of the collection's first element entry; the entries from it to the end are its elements.</param>
    /// <param name="key">The form key the collection is added under.</param>
    /// <param name="collection">The collection itself, formatted whole only for a collection format this version does not know.</param>
    /// <param name="format">The value format applied when the collection itself is formatted.</param>
    /// <param name="explicitFormat">The collection format the field declared, or <see langword="null"/> to use the settings' format.</param>
    /// <param name="settings">The Refit settings supplying the default collection format and the form formatter.</param>
    /// <remarks>The elements are rendered straight into <paramref name="entries"/>, so a repeated collection needs no
    /// second list and a joined one reads its values back from the entries it replaces.</remarks>
    public static void AddFormCollection(
        List<KeyValuePair<string?, string?>> entries,
        int start,
        string? key,
        object collection,
        string? format,
        CollectionFormat? explicitFormat,
        RefitSettings settings)
    {
        var collectionFormat = explicitFormat ?? settings.CollectionFormat;
        if (collectionFormat == CollectionFormat.Multi)
        {
            return;
        }

        // A genuinely out-of-range CollectionFormat value falls back to formatting the collection object itself.
        var value = collectionFormat is CollectionFormat.RefitParameterFormatter
            or CollectionFormat.Csv
            or CollectionFormat.Ssv
            or CollectionFormat.Tsv
            or CollectionFormat.Pipes
            ? JoinFormEntryValues(entries, start, FormValueMultimap.GetDelimiter(collectionFormat))
            : settings.FormUrlEncodedParameterFormatter.Format(collection, format);

        entries.RemoveRange(start, entries.Count - start);
        entries.Add(new(key, value));
    }

    /// <summary>Determines whether a form body can be serialized by the generated straight-line unrolled fast path.</summary>
    /// <param name="body">The body instance.</param>
    /// <returns><see langword="true"/> when the body is a plain object the unrolled path can flatten field-by-field;
    /// <see langword="false"/> for the <see langword="null"/>, <see cref="HttpContent"/>, <see cref="Stream"/>,
    /// <see cref="string"/>, and <see cref="System.Collections.IDictionary"/> bodies the reflection path special-cases.</returns>
    /// <remarks>The <see cref="NotNullWhenAttribute"/> lets generated code dereference the body directly inside the guard.</remarks>
    public static bool CanUnrollForm([NotNullWhen(true)] object? body) =>
        body is not null
        && body is not HttpContent
        && body is not Stream
        && body is not string
        && body is not System.Collections.IDictionary;

    /// <summary>Joins the values of the entries from an index to the end.</summary>
    /// <param name="entries">The form entries.</param>
    /// <param name="start">The index of the first entry to join.</param>
    /// <param name="delimiter">The delimiter placed between values.</param>
    /// <returns>The joined values, where a <see langword="null"/> value contributes nothing.</returns>
    internal static string JoinFormEntryValues(List<KeyValuePair<string?, string?>> entries, int start, string delimiter)
    {
        if (start >= entries.Count)
        {
            return string.Empty;
        }

        var builder = new ValueStringBuilder(stackalloc char[JoinStackBufferLength]);
        builder.Append(entries[start].Value);
        for (var i = start + 1; i < entries.Count; i++)
        {
            builder.Append(delimiter);
            builder.Append(entries[i].Value);
        }

        return builder.ToString();
    }

    /// <summary>Wraps serialized content so it is copied into the request stream when the request is sent.</summary>
    /// <param name="content">The serialized content.</param>
    /// <returns>Content that pushes <paramref name="content"/> to the request stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static HttpContent StreamBodyContent(HttpContent content) =>
        new PushStreamContent(
            async (stream, _, _) =>
            {
#if NET8_0_OR_GREATER
                await using (stream.ConfigureAwait(false))
#else
                using (stream)
#endif
                {
                    await content.CopyToAsync(stream).ConfigureAwait(false);
                }
            },
            content.Headers.ContentType);
}

// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using CsCheck;
using Microsoft.AspNetCore.WebUtilities;

namespace Refit.Tests;

/// <summary>Checks the JSON query converter on cyclic and shared object graphs.</summary>
public sealed partial class SystemTextJsonQueryConverterTests
{
    /// <summary>The scalar on the root and each of its two acyclic branches.</summary>
    private const int AcyclicFieldCount = 3;

    /// <summary>The explicit resolver used to isolate object graph traversal from resolver setup.</summary>
    private static readonly JsonSerializerOptions QueryGraphOptions = new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    /// <summary>Verifies cycles are skipped while the same child can appear in distinct branches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Flatten_CyclesAndSharedObjects_OnlySkipsAncestorReferences() =>
        Gen.Select(Gen.Int, Gen.Int, Gen.Bool).SampleAsync(static async (rootValue, childValue, useCycle) =>
        {
            var child = new QueryGraphNode(childValue, null);
            var root = new QueryGraphNode(rootValue, child) { UseCycle = useCycle };
            var builder = new GeneratedQueryStringBuilder("/items");
            var settings = new RefitSettings { ContentSerializer = new SystemTextJsonContentSerializer(QueryGraphOptions) };
            new SystemTextJsonQueryConverter<QueryGraphNode>().Flatten(root, string.Empty, ref builder, settings);
            var query = QueryHelpers.ParseQuery(builder.Build().Split('?')[1]);

            await Assert.That(query.Count).IsEqualTo(useCycle ? 1 : AcyclicFieldCount);
            await Assert.That(query["number"].ToString()).IsEqualTo(rootValue.ToString(CultureInfo.InvariantCulture));
            if (!useCycle)
            {
                var expected = childValue.ToString(CultureInfo.InvariantCulture);
                await Assert.That(query["left.number"].ToString()).IsEqualTo(expected);
                await Assert.That(query["right.number"].ToString()).IsEqualTo(expected);
            }
        });

    /// <summary>Verifies the query converter can run before another operation initializes the default JSON resolver.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Flatten_DefaultSerializationOptions_UsesRegisteredResolver() =>
        Gen.Int.SampleAsync(static async number =>
        {
            var builder = new GeneratedQueryStringBuilder("/items");
            var source = new QueryGraphNode(number, null);
            new SystemTextJsonQueryConverter<QueryGraphNode>().Flatten(source, string.Empty, ref builder, new());
            await Assert.That(builder.Build()).IsEqualTo($"/items?number={number.ToString(CultureInfo.InvariantCulture)}");
        });

    /// <summary>A query node with two links to either itself or the same child.</summary>
    /// <param name="number">The scalar property value.</param>
    /// <param name="child">The shared child when the graph is acyclic.</param>
    private sealed class QueryGraphNode(int number, QueryGraphNode? child)
    {
        /// <summary>Stops a broken traversal quickly rather than growing an exponential query.</summary>
        private const int ReadBudget = 64;

        /// <summary>The number of reads of both links.</summary>
        private int _reads;

        /// <summary>Gets a scalar included in the query.</summary>
        public int Number { get; } = number;

        /// <summary>Gets the first link.</summary>
        public QueryGraphNode? Left => ReadLink();

        /// <summary>Gets the second link.</summary>
        public QueryGraphNode? Right => ReadLink();

        /// <summary>Gets or sets whether links point back to this node.</summary>
        internal bool UseCycle { get; init; }

        /// <summary>Returns the link and enforces the test's traversal budget.</summary>
        /// <returns>The shared child or a cycle.</returns>
        /// <exception cref="InvalidOperationException">The traversal exceeds the test budget.</exception>
        private QueryGraphNode? ReadLink()
        {
            _reads++;
            if (_reads > ReadBudget)
            {
                throw new InvalidOperationException("Query traversal exceeded the getter budget.");
            }

            return UseCycle ? this : child;
        }
    }
}

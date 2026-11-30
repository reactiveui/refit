// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace Refit.Reflection.Tests;

/// <summary>Tests for the hook through which core Refit reaches the reflection form flattening, and the shared response helpers.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed class ReflectionHooksFlattenTests
{
    /// <summary>Verifies the flattener hook returns the entries of a nested value under the given key prefix.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FlattenReturnsNestedEntriesUnderThePrefix()
    {
        var source = new NestedValue { Child = new() };

        var entries = ReflectionHooks.Flatten(source, typeof(NestedValue), new(), "root", ".", 0).ToList();

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo("root.Child.Name");
        await Assert.That(entries[0].Value).IsEqualTo("n");
    }

    /// <summary>Verifies a nested form value flattens through the reflection flattener without a prefix.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedFormValueFlattensWithoutPrefix()
    {
        var entries = ReflectionHooks.Flatten(new NestedValue { Child = new() }, typeof(NestedValue), new(), null, null, 0).ToList();

        await Assert.That(entries.Single().Key).IsEqualTo("Child.Name");
    }

    /// <summary>Verifies the flattener hook hands its entries over as a collection, which core Refit copies in one block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FlattenReturnsACollection()
    {
        var entries = ReflectionHooks.Flatten(new NestedValue { Child = new() }, typeof(NestedValue), new(), null, null, 0);

        await Assert.That(entries is ICollection<KeyValuePair<string?, string?>>).IsTrue();
    }

    /// <summary>Verifies a form map takes every entry of a sequence in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FormMapAddRangeKeepsEntryOrder()
    {
        FormValueMultimap map = new(null, new());
        map.Add("first", "1");

        map.AddRange([new("second", "2"), new("third", "3")]);

        await Assert.That(string.Join(',', map.Keys)).IsEqualTo("first,second,third");
    }

    /// <summary>Verifies the registered flattener instance is shared.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequireFormObjectFlattenerReturnsOneInstance() =>
        await Assert.That(ReflectionHooks.RequireFormObjectFlattener()).IsSameReferenceAs(ReflectionHooks.RequireFormObjectFlattener());

    /// <summary>Verifies EnsureResponseContent substitutes empty content when the response has none.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task EnsureResponseContentSubstitutesEmptyWhenNull()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = null! };

        var content = RequestExecutionHelpers.EnsureResponseContent(response);

        await Assert.That(await content.ReadAsStringAsync()).IsEqualTo(string.Empty);
    }

    /// <summary>Verifies EnsureResponseContent returns the existing content untouched.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task EnsureResponseContentReturnsExistingContent()
    {
        using var original = new StringContent("hi");
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = original };

        var content = RequestExecutionHelpers.EnsureResponseContent(response);

        await Assert.That(ReferenceEquals(content, original)).IsTrue();
    }

    /// <summary>Form value whose property is a complex object, which needs the reflection flattener.</summary>
    private sealed class NestedValue
    {
        /// <summary>Gets or sets the nested complex value.</summary>
        public Inner? Child { get; set; }
    }

    /// <summary>Complex value nested in <see cref="NestedValue"/>.</summary>
    private sealed class Inner
    {
        /// <summary>Gets or sets a scalar the flattener would emit.</summary>
        public string? Name { get; set; } = "n";
    }
}

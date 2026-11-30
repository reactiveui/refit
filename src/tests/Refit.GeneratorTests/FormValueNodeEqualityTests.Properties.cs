// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.GeneratorTests;

/// <summary>Checks the incremental cache key for nested form fields.</summary>
public sealed partial class FormValueNodeEqualityTests
{
    /// <summary>Verifies form shapes compare array contents and invalidate cached output on a field edit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Equals_ClonedFields_ChangesOnlyWhenFieldContentChanges() =>
        Gen.OneOf("field", "Name", "identifier", "alias").Array[1, 8].SampleAsync(static async names =>
        {
            var fields = names.Select(static name => Field with { PropertyName = name }).ToArray();
            var node = Baseline with { Fields = fields };
            var copy = node with { Fields = fields.Select(static field => field with { }).ToArray() };
            var change = node with { Fields = [fields[0] with { PropertyName = "changed" }, .. fields[1..]] };

            await Assert.That(node.Equals(copy) && copy.Equals(node)).IsTrue();
            await Assert.That(node.GetHashCode()).IsEqualTo(copy.GetHashCode());
            await Assert.That(node.Equals(change)).IsFalse();
        });
}

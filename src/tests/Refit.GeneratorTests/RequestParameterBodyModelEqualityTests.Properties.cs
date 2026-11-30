// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks that form body model identity is based on field content.</summary>
public sealed partial class RequestParameterBodyModelEqualityTests
{
    /// <summary>Verifies rebuilt field arrays compare equally but changes to their field settings invalidate the model.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Equals_StructuralFieldArray_DetectsChangedField() =>
        Gen.OneOf("a", "b", "name", "count").Array[1, 8].SampleAsync(static async names =>
        {
            var fields = names.Select(static name => new FormFieldModel(name, null, null, null, null, false, true, null, null, null, null)).ToArray();
            var body = Baseline with { FormFields = fields };
            var copy = body with { FormFields = fields.Select(static field => field with { }).ToArray() };
            var different = body with { FormFields = [fields[0] with { SerializeNull = true }, .. fields[1..]] };

            await Assert.That(body.Equals(copy) && copy.Equals(body)).IsTrue();
            await Assert.That(body.GetHashCode()).IsEqualTo(copy.GetHashCode());
            await Assert.That(body.Equals(different)).IsFalse();
        });
}

// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks equality and hashing when cached models are rebuilt with independent backing arrays.</summary>
public partial class GeneratorModelEqualityTests
{
    /// <summary>Verifies structural array equality, hash agreement and null handling on the required-array path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task SequenceComparers_ClonesAndMutations_MatchOrderedModel() =>
        Gen.Select(Gen.Int.Array[0, 15], Gen.OneOf("a", "b", "B", "é").Array[0, 15]).SampleAsync(static async (numbers, names) =>
        {
            await AssertSequencePropertyAsync(numbers, ~numbers.FirstOrDefault());
            await AssertSequencePropertyAsync(names, "not-sampled");
            var absent = numbers.Length == 0 ? null : numbers;
            await Assert.That(GeneratorModelEquality.SequenceEquals(absent, numbers)).IsTrue();
            await Assert.That(GeneratorModelEquality.GetSequenceHashCode(absent)).IsEqualTo(GeneratorModelEquality.GetSequenceHashCode(numbers));
        });

    /// <summary>Verifies a deep clone of model bindings matches while changing a nested member invalidates equality.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task RequestBindings_StructuralClones_EqualUntilNestedContentChanges() =>
        Gen.OneOf("alpha", "beta", "Gamma", "_delta").Array[1, 8].SampleAsync(static async names =>
        {
            var format = new InlineValueFormatModel(InlineFormatKind.String, null, StringTypeName, false, null);
            var properties = names.Select(name => new QueryObjectPropertyModel(new(name, null, null, null), false, true, null, format)).ToArray();
            var query = new QueryParameterModel("query", QueryParameterShape.Object, new(false, false, null, true, format), properties);
            var queryCopy = query with { ObjectProperties = properties.Select(static property => property with { }).ToArray() };
            var queryChanged = query with { ObjectProperties = [properties[0] with { SerializeNull = true }, .. properties[1..]] };
            await VerifyEqualityAsync(query, queryCopy, [queryChanged]);

            var attribute = new ParameterAttributeModel(AttributeTypeExpression, [.. names], []);
            var parameter = new RequestParameterModel(new(ParameterName, StringTypeName, true), default, [attribute], RequestParameterKind.Query, default, "option", default)
            { Query = query };
            var parameterCopy = parameter with { Attributes = [attribute with { ConstructorArguments = [.. names] }], Query = queryCopy };
            var parameterChanged = parameter with { Attributes = [attribute with { ConstructorArguments = [.. names, OtherAttributeValueExpression] }] };
            await VerifyEqualityAsync(parameter, parameterCopy, [parameterChanged, parameter with { Query = queryChanged }]);
        });

    /// <summary>Verifies reconstructed interfaces preserve deeply nested method identity and detect edits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task InterfaceModel_DeepClones_DetectChangedMethodAndAlias() =>
        Gen.OneOf("arg", "other", "dependency", "query").Array[1, 9].SampleAsync(static async names =>
        {
            var parameters = names.Select(static name => new ParameterModel(name, StringTypeName, true, false)).ToArray();
            var method = new MethodModel("Get", "Task<string>", "IApi", "Get", ReturnTypeInfo.AsyncResult, RequestModel.Empty, parameters, [], default);
            var methodCopy = method with { Parameters = [.. parameters] };
            var methodChanged = method with { Parameters = [parameters[0] with { MetadataName = "changed" }, .. parameters[1..]] };
            await VerifyEqualityAsync(method, methodCopy, [methodChanged]);

            var model = new InterfaceModel("IApi.g.cs", default, default, new([], ["Get"], [], [], [method], []), Nullability.Enabled, false, [.. names]);
            var copy = model with { ExternAliases = [.. names], Members = model.Members with { RefitMethods = [methodCopy] } };
            await VerifyEqualityAsync(model, copy, [model with { ExternAliases = [.. names, "changed"] }, model with { Members = model.Members with { RefitMethods = [methodChanged] } }]);
        });

    /// <summary>Compares structural arrays by identity-independent contents.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="values">The sampled values.</param>
    /// <param name="changed">A value different from the first element when one exists.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertSequencePropertyAsync<T>(T[] values, T changed)
    {
        var comparer = ArraySequenceComparer<T>.Instance;
        T[] firstClone = [.. values];
        T[] secondClone = [.. firstClone];
        await Assert.That(comparer.Equals(values, values) && comparer.Equals(values, firstClone) && comparer.Equals(firstClone, values)).IsTrue();
        await Assert.That(comparer.Equals(firstClone, secondClone) && comparer.Equals(values, secondClone)).IsTrue();
        await Assert.That(comparer.GetHashCode(values)).IsEqualTo(comparer.GetHashCode(firstClone));
        await Assert.That(comparer.Equals(values, [.. values, changed])).IsFalse();
        if (values.Length == 0)
        {
            return;
        }

        secondClone[0] = changed;
        await Assert.That(comparer.Equals(values, secondClone)).IsFalse();
    }
}

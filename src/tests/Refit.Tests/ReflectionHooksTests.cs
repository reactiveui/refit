// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization.Metadata;

namespace Refit.Tests;

/// <summary>Verifies the hooks through which core Refit reaches the reflection fallbacks that Refit.Reflection registers.</summary>
public sealed class ReflectionHooksTests
{
    /// <summary>Fallbacks that answer every question with a fixed, recognisable result.</summary>
    private static readonly ReflectionFallbacks FakeFallbacks = new(
        static (_, _) => "fake-member",
        static (_, _, _, prefix, _, _) => [new(prefix, "fake-value")],
        static () => new DefaultJsonTypeInfoResolver());

    /// <summary>Verifies a missing flattener fails with a message that explains how to enable the reflection support.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task MissingFlattenerExplainsHowToEnableIt()
    {
        var exception = await Assert
            .That(static () => ReflectionHooks.RequireFormObjectFlattener(null))
            .ThrowsExactly<NotSupportedException>();

        await Assert.That(exception?.Message).Contains("ReflectionSupport.EnsureRegistered");
    }

    /// <summary>Verifies missing JSON type metadata fails with a message that names the context and the reflection registration.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task MissingJsonResolverExplainsHowToSupplyMetadata()
    {
        var exception = await Assert
            .That(static () => ReflectionHooks.CreateDefaultJsonResolver(null))
            .ThrowsExactly<NotSupportedException>();

        await Assert.That(exception?.Message).Contains("JsonSerializerContext");
        await Assert.That(exception?.Message).Contains("ReflectionSupport.EnsureRegistered");
    }

    /// <summary>Verifies the default serializer reads and writes JSON once the reflection support is registered.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task DefaultSerializerUsesRegisteredReflectionResolver()
    {
        ReflectionSupport.EnsureRegistered();
        var serializer = new SystemTextJsonContentSerializer();

        var roundTrip = serializer.DeserializeFromString<NestedValue>("""{"child":{"name":"x"}}""");

        await Assert.That(roundTrip?.Child?.Name).IsEqualTo("x");
        await Assert.That(serializer.SerializerOptions.TypeInfoResolver).IsNotNull();
    }

    /// <summary>Verifies a nested form value flattens once the reflection support is registered.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task NestedFormValueFlattensWhenSupportIsRegistered()
    {
        ReflectionSupport.EnsureRegistered();

        var map = new FormValueMultimap(new NestedValue { Child = new() }, new RefitSettings());

        await Assert.That(map.Keys.Single()).IsEqualTo("Child.Name");
    }

    /// <summary>Verifies the flattener built from fallbacks adds each entry the fallback returns.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task FlattenerAddsTheEntriesTheFallbackReturns()
    {
        FormValueMultimap map = new(null, new());

        ReflectionHooks.RequireFormObjectFlattener(FakeFallbacks).AddObject(map, new(), typeof(object), new(), "key", ".", 0);

        var entry = map.Single();

        await Assert.That(entry.Key).IsEqualTo("key");
        await Assert.That(entry.Value).IsEqualTo("fake-value");
    }

    /// <summary>Verifies the registered fallbacks are themselves the flattener, so asking for it allocates nothing.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task FlattenerIsTheRegisteredFallbacks() =>
        await Assert.That(ReflectionHooks.RequireFormObjectFlattener(FakeFallbacks)).IsSameReferenceAs(FakeFallbacks);

    /// <summary>Verifies a form map exposes its entries as the collection another form map copies.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task FormMapCollectionHoldsItsEntries()
    {
        FormValueMultimap map = new(null, new());
        map.Add("key", "value");

        await Assert.That(map.AsCollection().Single().Key).IsEqualTo("key");
    }

    /// <summary>Verifies a second registration keeps the first fallbacks.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task RegisteringTwiceKeepsTheFirstFallbacks()
    {
        ReflectionSupport.EnsureRegistered();
        var first = ReflectionHooks.Current;

        var second = ReflectionHooks.Register(FakeFallbacks);
        RestService.RegisterReflectionFallbacks(FakeFallbacks.EnumMemberValue, FakeFallbacks.FlattenFormObject, FakeFallbacks.CreateDefaultJsonResolver);

        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsSameReferenceAs(first);
        await Assert.That(ReflectionHooks.Current).IsSameReferenceAs(first);
    }

    /// <summary>Verifies registering a missing fallback is rejected.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task RegisteringAMissingFallbackThrows()
    {
        await Assert.That(static () => RestService.RegisterReflectionFallbacks(
                NullArgument.Of<Func<Type, object, string?>>(),
                FakeFallbacks.FlattenFormObject,
                FakeFallbacks.CreateDefaultJsonResolver))
            .ThrowsExactly<ArgumentNullException>();
        await Assert.That(static () => RestService.RegisterReflectionFallbacks(
                FakeFallbacks.EnumMemberValue,
                NullArgument.Of<Func<object, Type, RefitSettings, string?, string?, int, IEnumerable<KeyValuePair<string?, string?>>>>(),
                FakeFallbacks.CreateDefaultJsonResolver))
            .ThrowsExactly<ArgumentNullException>();
        await Assert.That(static () => RestService.RegisterReflectionFallbacks(
                FakeFallbacks.EnumMemberValue,
                FakeFallbacks.FlattenFormObject,
                NullArgument.Of<Func<IJsonTypeInfoResolver>>()))
            .ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>Verifies no reflection resolver is reported and no modifiers move when nothing is registered.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task UnregisteredResolverHooksDoNothing()
    {
        var resolver = new DefaultJsonTypeInfoResolver();

        await Assert.That(ReflectionHooks.IsReflectionResolver(null, resolver)).IsFalse();
        await Assert.That(ReflectionHooks.CarryModifiers(null, resolver, [resolver])).IsSameReferenceAs(resolver);
    }

    /// <summary>Verifies registered fallbacks recognise reflection resolvers and carry their modifiers over.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task RegisteredResolverHooksRecogniseAndCarryModifiers()
    {
        var reflective = new DefaultJsonTypeInfoResolver();
        reflective.Modifiers.Add(static _ => { });
        var target = new DefaultJsonTypeInfoResolver();

        var carried = ReflectionHooks.CarryModifiers(FakeFallbacks, target, [reflective]);

        await Assert.That(ReflectionHooks.IsReflectionResolver(FakeFallbacks, reflective)).IsTrue();
        await Assert.That(carried).IsNotSameReferenceAs(target);
        await Assert.That(ReflectionHooks.IsReflectionResolver(FakeFallbacks, new EmptyResolver())).IsFalse();
    }

    /// <summary>Verifies the registered fallbacks supply the enum member value, and nothing is read without them.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task EnumMemberValueComesFromTheFallbacks()
    {
        await Assert.That(ReflectionHooks.GetEnumMemberValue(FakeFallbacks, typeof(DayOfWeek), DayOfWeek.Friday)).IsEqualTo("fake-member");
        await Assert.That(ReflectionHooks.GetEnumMemberValue(null, typeof(DayOfWeek), DayOfWeek.Friday)).IsNull();
    }

    /// <summary>Verifies the default resolver factory comes from the fallbacks.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task DefaultJsonResolverComesFromTheFallbacks() =>
        await Assert.That(ReflectionHooks.CreateDefaultJsonResolver(FakeFallbacks)).IsTypeOf<DefaultJsonTypeInfoResolver>();

    /// <summary>A resolver that is not the reflection resolver.</summary>
    private sealed class EmptyResolver : IJsonTypeInfoResolver
    {
        /// <inheritdoc/>
        public JsonTypeInfo? GetTypeInfo(Type type, System.Text.Json.JsonSerializerOptions options) => null;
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

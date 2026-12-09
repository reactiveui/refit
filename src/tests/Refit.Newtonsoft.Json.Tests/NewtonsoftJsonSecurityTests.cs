// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Refit.Tests;

/// <summary>Verifies the Newtonsoft serializer does not inherit an unsafe global <c>TypeNameHandling</c>.</summary>
[NotInParallel] // Keyless: the process-wide JsonConvert.DefaultSettings is read by every other test here.
public sealed class NewtonsoftJsonSecurityTests
{
    /// <summary>Gets every <c>TypeNameHandling</c> value that writes type metadata.</summary>
    /// <returns>Each value other than <c>None</c>.</returns>
    public static IEnumerable<TypeNameHandling> TypeMetadataValues() =>
        Enum.GetValues<TypeNameHandling>().Where(static value => value != TypeNameHandling.None);

    /// <summary>Verifies a globally configured unsafe <c>TypeNameHandling</c> is forced off when no explicit settings are supplied.</summary>
    /// <param name="unsafeValue">The unsafe value configured in the global settings.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(TypeMetadataValues))]
    public async Task GlobalTypeNameHandlingIsForcedOffWhenNoExplicitSettings(TypeNameHandling unsafeValue)
    {
        var previous = JsonConvert.DefaultSettings;
        JsonConvert.DefaultSettings = () => CreateSettings(unsafeValue);

        try
        {
            var serializer = new NewtonsoftJsonContentSerializer();

            var json = await serializer.ToHttpContent(CreateTypedModel()).ReadAsStringAsync();

            await Assert.That(json).DoesNotContain("$type");
        }
        finally
        {
            JsonConvert.DefaultSettings = previous;
        }
    }

    /// <summary>Verifies the serializer uses fresh settings when no global settings factory is configured.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingGlobalSettingsFactoryFallsBackToNewSettings()
    {
        var previous = JsonConvert.DefaultSettings;
        JsonConvert.DefaultSettings = null;

        try
        {
            var serializer = new NewtonsoftJsonContentSerializer();

            var json = await serializer.ToHttpContent(new SampleModel { Name = "unset" }).ReadAsStringAsync();

            await Assert.That(json).Contains("unset");
        }
        finally
        {
            JsonConvert.DefaultSettings = previous;
        }
    }

    /// <summary>Verifies a global settings factory that returns <see langword="null"/> falls back to fresh settings.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GlobalSettingsFactoryReturningNullFallsBackToNewSettings()
    {
        var previous = JsonConvert.DefaultSettings;
        JsonConvert.DefaultSettings = static () => NullArgument.Of<JsonSerializerSettings>();

        try
        {
            var serializer = new NewtonsoftJsonContentSerializer();

            var json = await serializer.ToHttpContent(new SampleModel { Name = "fallback" }).ReadAsStringAsync();

            await Assert.That(json).Contains("fallback");
        }
        finally
        {
            JsonConvert.DefaultSettings = previous;
        }
    }

    /// <summary>Verifies a caller that explicitly opts into <c>TypeNameHandling</c> is honored.</summary>
    /// <param name="explicitValue">The value the caller opts into.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <remarks>Every value writes type metadata for <see cref="CreateTypedModel"/>, so the forced-off test is meaningful for each one.</remarks>
    [Test]
    [MethodDataSource(nameof(TypeMetadataValues))]
    public async Task ExplicitTypeNameHandlingIsHonored(TypeNameHandling explicitValue)
    {
        var serializer = new NewtonsoftJsonContentSerializer(CreateSettings(explicitValue));

        var json = await serializer.ToHttpContent(CreateTypedModel()).ReadAsStringAsync();

        await Assert.That(json).Contains("$type");
    }

    /// <summary>Creates settings that write type metadata but only bind the test model types.</summary>
    /// <param name="typeNameHandling">The type metadata mode.</param>
    /// <returns>The settings.</returns>
    private static JsonSerializerSettings CreateSettings(TypeNameHandling typeNameHandling) =>
        new() { TypeNameHandling = typeNameHandling, SerializationBinder = new SampleTypesBinder() };

    /// <summary>Creates a model that makes every <c>TypeNameHandling</c> value except <c>None</c> write type metadata.</summary>
    /// <returns>A model with a collection and a property whose runtime type differs from its declared type.</returns>
    private static SampleModel CreateTypedModel() =>
        new() { Name = "value", Child = new SampleChild { Name = "child" } };

    /// <summary>A model used to observe whether type metadata is written.</summary>
    private sealed class SampleModel
    {
        /// <summary>Gets or sets the name.</summary>
        public string? Name { get; set; }

        /// <summary>Gets a collection, which <c>Arrays</c> wraps with type metadata.</summary>
        public List<string> Tags { get; } = ["a", "b"];

        /// <summary>Gets or sets a value declared as <see cref="object"/>, which <c>Auto</c> tags with its runtime type.</summary>
        public object? Child { get; set; }
    }

    /// <summary>The runtime type stored in <see cref="SampleModel.Child"/>.</summary>
    private sealed class SampleChild
    {
        /// <summary>Gets or sets the name.</summary>
        public string? Name { get; set; }
    }

    /// <summary>Binds only the test model types, so the settings never resolve an arbitrary type from JSON.</summary>
    private sealed class SampleTypesBinder : ISerializationBinder
    {
        /// <summary>The types the binder accepts.</summary>
        private static readonly Type[] _allowedTypes = [typeof(SampleModel), typeof(SampleChild), typeof(List<string>)];

        /// <inheritdoc/>
        public Type BindToType(string? assemblyName, string typeName)
        {
            foreach (var type in _allowedTypes)
            {
                if (type.FullName == typeName && type.Assembly.GetName().Name == assemblyName)
                {
                    return type;
                }
            }

            throw new JsonSerializationException($"Type '{typeName}' is not allowed.");
        }

        /// <inheritdoc/>
        public void BindToName(Type serializedType, out string? assemblyName, out string? typeName)
        {
            assemblyName = serializedType.Assembly.GetName().Name;
            typeName = serializedType.FullName;
        }
    }
}

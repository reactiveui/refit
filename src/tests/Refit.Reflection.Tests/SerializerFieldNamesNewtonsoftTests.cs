// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Newtonsoft.Json;

namespace Refit.Reflection.Tests;

/// <summary>Tests for resolving serialized field names through the Newtonsoft content serializer.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed class SerializerFieldNamesNewtonsoftTests
{
    /// <summary>Verifies that Refit resolves the JsonProperty name for a property with the Newtonsoft serializer.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task SerializerFieldNames_Newtonsoft_ReturnsJsonPropertyName()
    {
        var serializer = new NewtonsoftJsonContentSerializer();
        var property = typeof(NewtonsoftFieldNameModel).GetProperty(
            nameof(NewtonsoftFieldNameModel.Name));

        var propertyValue = await Assert.That(property).IsNotNull();
        var fieldName = SerializerFieldNames.Resolve(serializer, propertyValue);

        await Assert.That(fieldName).IsEqualTo("json_name");
    }

    /// <summary>Verifies that Refit resolves no name when no JsonProperty attribute exists.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task SerializerFieldNames_Newtonsoft_ReturnsNullWithoutJsonPropertyAttribute()
    {
        var serializer = new NewtonsoftJsonContentSerializer();
        var property = typeof(NewtonsoftFieldNameModel).GetProperty(
            nameof(NewtonsoftFieldNameModel.Unaliased));

        var propertyValue = await Assert.That(property).IsNotNull();
        var fieldName = SerializerFieldNames.Resolve(serializer, propertyValue);

        await Assert.That(fieldName).IsNull();
    }

    /// <summary>Model used to verify Newtonsoft field-name resolution.</summary>
    private sealed class NewtonsoftFieldNameModel
    {
        /// <summary>Gets or sets the aliased name property.</summary>
        [JsonProperty(PropertyName = "json_name")]
        public string? Name { get; set; }

        /// <summary>Gets or sets the unaliased property; present only so reflection can resolve a property without a JsonProperty attribute.</summary>
        public string? Unaliased { get; set; } = string.Empty;
    }
}

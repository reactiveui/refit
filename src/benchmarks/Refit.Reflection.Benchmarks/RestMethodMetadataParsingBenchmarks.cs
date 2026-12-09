// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;
using Refit.Benchmarks;

namespace Refit.Reflection.Benchmarks;

/// <summary>
/// EventPipe GC-verbose allocation profile of the individual reflective metadata sub-parsers used while
/// constructing a <see cref="RestMethodInfoInternal"/>: header parsing, parameter/property/query map building,
/// body/authorization/URL/cancellation-token discovery, and return-type classification.
/// </summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[ShortRunJob]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.GcVerbose)]
public class RestMethodMetadataParsingBenchmarks
{
    /// <summary>The byte count of the generated bearer token, giving a 10-character hex value.</summary>
    private const int CredentialBytes = 5;

    /// <summary>The mapped parameters of the header method.</summary>
    private ParameterInfo[]? _headerParameters;

    /// <summary>The mapped parameters of the request-property method.</summary>
    private ParameterInfo[]? _propertyParameters;

    /// <summary>The mapped parameters of the body method.</summary>
    private ParameterInfo[]? _bodyParameters;

    /// <summary>The mapped parameters of the absolute-URL method.</summary>
    private ParameterInfo[]? _urlParameters;

    /// <summary>The raw parameters of the cancellation-token method, including the token.</summary>
    private ParameterInfo[]? _cancelableRawParameters;

    /// <summary>The header method's reflected information.</summary>
    private MethodInfo? _headerMethod;

    /// <summary>The cancellation-token method's reflected information.</summary>
    private MethodInfo? _cancelableMethod;

    /// <summary>The dynamic-route method's reflected information, used to classify the return type.</summary>
    private MethodInfo? _returnTypeMethod;

    /// <summary>A representative multi-header attribute to parse into a header map.</summary>
    private HeadersAttribute? _headersAttribute;

    /// <summary>The parsed body method used for the instance body-discovery benchmarks.</summary>
    private RestMethodInfoInternal? _bodyMethodInfo;

    /// <summary>The parsed scalar-query method used for the query-map benchmark.</summary>
    private RestMethodInfoInternal? _scalarQueryMethodInfo;

    /// <summary>The parsed multipart method used for the attachment-name-map benchmark.</summary>
    private RestMethodInfoInternal? _multipartMethodInfo;

    /// <summary>Prepares reflected metadata and parsed methods before the benchmarks run.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var settings = ReflectionBenchmarkFixtures.CreateSettings();

        _headerParameters = ReflectionBenchmarkFixtures.MappedParameters(nameof(IReflectionRequestService.HeaderAsync));
        _propertyParameters = ReflectionBenchmarkFixtures.MappedParameters(nameof(IReflectionRequestService.PropertyAsync));
        _bodyParameters = ReflectionBenchmarkFixtures.MappedParameters(nameof(IReflectionRequestService.CreateUserAsync));
        _urlParameters = ReflectionBenchmarkFixtures.MappedParameters(nameof(IReflectionRequestService.AbsoluteUrlAsync));
        _cancelableRawParameters = ReflectionBenchmarkFixtures.Method(nameof(IReflectionRequestService.CancelableAsync)).GetParameters();

        _headerMethod = ReflectionBenchmarkFixtures.Method(nameof(IReflectionRequestService.HeaderAsync));
        _cancelableMethod = ReflectionBenchmarkFixtures.Method(nameof(IReflectionRequestService.CancelableAsync));
        _returnTypeMethod = ReflectionBenchmarkFixtures.Method(nameof(IReflectionRequestService.UserByIdAsync));

        _headersAttribute = new($"Authorization: Bearer {Convert.ToHexString(RandomNumberGenerator.GetBytes(CredentialBytes))}", "X-Trace: enabled", "X-Blank");

        _bodyMethodInfo = ReflectionBenchmarkFixtures.Build(nameof(IReflectionRequestService.CreateUserAsync), settings);
        _scalarQueryMethodInfo = ReflectionBenchmarkFixtures.Build(nameof(IReflectionRequestService.ScalarQueryAsync), settings);
        _multipartMethodInfo = ReflectionBenchmarkFixtures.Build(nameof(IReflectionRequestService.UploadAsync), settings);
    }

    /// <summary>Reads every parameter's request-shaping attributes in a single metadata pass.</summary>
    /// <returns>The classified attribute set per parameter, returned as an object to keep the internal type off the public benchmark surface.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public object BuildParameterAttributeSets() =>
        RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_headerParameters));

    /// <summary>Parses the static headers declared across the interface hierarchy and the method.</summary>
    /// <returns>The parsed header map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Dictionary<string, string?> ParseHeaders() =>
        RestMethodInfoInternal.ParseHeaders(typeof(IReflectionRequestService), GlobalSetupState.Require(_headerMethod));

    /// <summary>Parses a multi-entry header attribute into a header map.</summary>
    /// <returns>The accumulated header map.</returns>
    [Benchmark]
    public Dictionary<string, string?> AddHeaders()
    {
        Dictionary<string, string?>? result = null;
        RestMethodInfoInternal.AddHeaders(GlobalSetupState.Require(_headersAttribute), ref result);
        return GlobalSetupState.Require(result);
    }

    /// <summary>Reads the attribute sets and builds the map of parameter indexes to header names, measuring the classifier's
    /// true per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The header parameter map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Dictionary<int, string> BuildHeaderParameterMap() =>
        RestMethodInfoInternal.BuildHeaderParameterMap(
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_headerParameters)));

    /// <summary>Reads the attribute sets and builds the map of parameter indexes to request property keys, measuring the
    /// classifier's true per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The request property map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Dictionary<int, string> BuildRequestPropertyMap() =>
        RestMethodInfoInternal.BuildRequestPropertyMap(
            GlobalSetupState.Require(_propertyParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_propertyParameters)));

    /// <summary>Strips cancellation-token parameters, exercising the array-copy path.</summary>
    /// <returns>The parameters used for request mapping.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public ParameterInfo[] GetNonCancellationTokenParameters() =>
        RestMethodInfoInternal.GetNonCancellationTokenParameters(GlobalSetupState.Require(_cancelableRawParameters));

    /// <summary>Reads the attribute sets and finds the header-collection parameter index, measuring the classifier's true
    /// per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The index of the header-collection parameter.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int GetHeaderCollectionParameterIndex() =>
        RestMethodInfoInternal.GetHeaderCollectionParameterIndex(
            GlobalSetupState.Require(_headerParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_headerParameters)));

    /// <summary>Classifies the method's return, result, and deserialized result types.</summary>
    /// <returns>The classified return type tuple.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public (Type ReturnType, Type ReturnResultType, Type DeserializedResultType) DetermineReturnTypeInfo() =>
        RestMethodInfoInternal.DetermineReturnTypeInfo(GlobalSetupState.Require(_returnTypeMethod), null);

    /// <summary>Reads the attribute sets and scans the body method's parameters for an explicit body attribute, measuring
    /// the classifier's true per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The body attribute match tuple.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public (BodyAttribute? Attribute, int Index, bool HasMultiple) FindBodyAttribute() =>
        RestMethodInfoInternal.FindBodyAttribute(
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_bodyParameters)));

    /// <summary>Reads the attribute sets and finds the body parameter for a POST method, measuring the classifier's true
    /// per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The body parameter information.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Tuple<BodySerializationMethod, bool, int>? FindBodyParameter() =>
        GlobalSetupState.Require(_bodyMethodInfo).FindBodyParameter(
            GlobalSetupState.Require(_bodyParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_bodyParameters)),
            false,
            HttpMethod.Post);

    /// <summary>Reads the attribute sets and finds the implicit body parameter for a POST method, measuring the classifier's
    /// true per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The body parameter information.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Tuple<BodySerializationMethod, bool, int>? FindImplicitBodyParameter() =>
        GlobalSetupState.Require(_bodyMethodInfo).FindImplicitBodyParameter(
            GlobalSetupState.Require(_bodyParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_bodyParameters)));

    /// <summary>Reads the attribute sets and finds the authorization parameter, measuring the classifier's true per-call
    /// cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The authorization parameter information.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Tuple<string, int>? FindAuthorizationParameter() =>
        RestMethodInfoInternal.FindAuthorizationParameter(
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_headerParameters)));

    /// <summary>Finds the single cancellation-token parameter.</summary>
    /// <returns>The cancellation-token parameter.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public ParameterInfo? FindCancellationTokenParameter() =>
        RestMethodInfoInternal.FindCancellationTokenParameter(GlobalSetupState.Require(_cancelableMethod));

    /// <summary>Reads the attribute sets and finds the <c>[Url]</c> parameter index, measuring the classifier's true per-call
    /// cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The URL parameter index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int FindUrlParameter() =>
        RestMethodInfoInternal.FindUrlParameter(
            GlobalSetupState.Require(_urlParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_urlParameters)));

    /// <summary>Reads the attribute sets and resolves the <c>[Url]</c> parameter against an empty path template, measuring
    /// the classifier's true per-call cost including the single attribute pass a real parse performs first.</summary>
    /// <returns>The URL parameter index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int ResolveUrlParameter() =>
        RestMethodInfoInternal.ResolveUrlParameter(
            GlobalSetupState.Require(_urlParameters),
            RestMethodInfoInternal.BuildParameterAttributeSets(GlobalSetupState.Require(_urlParameters)),
            string.Empty);

    /// <summary>Builds the map of parameter indexes to query-string names.</summary>
    /// <returns>The query parameter map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Dictionary<int, string> BuildQueryParameterMap() =>
        GlobalSetupState.Require(_scalarQueryMethodInfo).BuildQueryParameterMap();

    /// <summary>Builds the map of parameter indexes to multipart attachment names.</summary>
    /// <returns>The attachment name map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public Dictionary<int, Tuple<string, string>> BuildAttachmentNameMap() =>
        GlobalSetupState.Require(_multipartMethodInfo).BuildAttachmentNameMap();
}

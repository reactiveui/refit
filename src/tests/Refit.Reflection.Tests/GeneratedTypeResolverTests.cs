// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Reflection.Tests;

/// <summary>Tests for creating generated clients by their emitted names.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed class GeneratedTypeResolverTests
{
    /// <summary>The HTTP client every created client shares; no test sends a request.</summary>
    private static readonly HttpClient Client = new();

    /// <summary>A Refit interface with a generated client, passed as a run-time type.</summary>
    private static readonly Type ApiType = typeof(IAuthorizeHeaderApi);

    /// <summary>Verifies each call over a request builder creates a new client of the same generated type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForBuilderReturnsANewClientOfTheSameGeneratedTypePerCall()
    {
        var builder = RequestBuilder.ForType<IAuthorizeHeaderApi>();

        var first = RestService.For(ApiType, Client, builder);
        var second = RestService.For(ApiType, Client, builder);

        await Assert.That(first).IsNotSameReferenceAs(second);
        await Assert.That(first.GetType()).IsEqualTo(second.GetType());
        await Assert.That(first is IAuthorizeHeaderApi).IsTrue();
    }

    /// <summary>Verifies the generated type and its request builder constructor are resolved once per interface.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResolveBuilderClientReturnsTheSameActivatorPerInterface()
    {
        var first = GeneratedTypeResolver.ResolveBuilderClient(typeof(IAuthorizeHeaderApi));
        var second = GeneratedTypeResolver.ResolveBuilderClient(typeof(IAuthorizeHeaderApi));

        await Assert.That(first.Activator).IsNotNull();
        await Assert.That(second.Activator).IsSameReferenceAs(first.Activator);
        await Assert.That(second.GeneratedType).IsEqualTo(first.GeneratedType);
    }

    /// <summary>Verifies a type that carries a generated name without the request builder constructor raises the late-bound error on every call.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForBuilderKeepsTheMissingConstructorErrorOnEveryCall()
    {
        var builder = RequestBuilder.ForType<IAuthorizeHeaderApi>();

        await Assert.That(() => RestService.For(typeof(IBuilderlessGeneratedApi), Client, builder)).ThrowsExactly<MissingMethodException>();
        await Assert.That(() => RestService.For(typeof(IBuilderlessGeneratedApi), Client, builder)).ThrowsExactly<MissingMethodException>();
    }

    /// <summary>Verifies an interface with no generated type reports the missing generated client on every call.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForBuilderReportsAMissingGeneratedClientOnEveryCall()
    {
        var builder = RequestBuilder.ForType<IAuthorizeHeaderApi>();

        await Assert.That(() => RestService.For(typeof(IDisposable), Client, builder)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => RestService.For(typeof(IDisposable), Client, builder)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>Verifies an interface with no inline generated client is reported as such on every call.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCreateInlineReturnsFalseOnEveryCallWithoutAnInlineClient()
    {
        await Assert.That(GeneratedTypeResolver.TryCreateInline(typeof(IDisposable), Client, new(), out var first)).IsFalse();
        await Assert.That(GeneratedTypeResolver.TryCreateInline(typeof(IBuilderlessGeneratedApi), Client, new(), out var second)).IsFalse();
        await Assert.That(first).IsNull();
        await Assert.That(second).IsNull();
    }
}

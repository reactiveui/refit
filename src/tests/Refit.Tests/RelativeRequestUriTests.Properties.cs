// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Fuzzes caller values that try to move a relative request to another host.</summary>
public partial class RelativeRequestUriTests
{
    /// <summary>The most pieces one generated value joins.</summary>
    private const int MaxPieces = 10;

    /// <summary>Gets a generator of values built from the pieces that change how a relative reference is read:
    /// separators, dot segments, scheme and user-info markers, and their percent-encoded forms.</summary>
    private static Gen<string> AuthorityAttackGen { get; } =
        Gen.OneOf(
                Gen.Const("/"),
                Gen.Const("//"),
                Gen.Const("\\"),
                Gen.Const("."),
                Gen.Const(".."),
                Gen.Const(":"),
                Gen.Const("@"),
                Gen.Const("?"),
                Gen.Const("#"),
                Gen.Const("%2F"),
                Gen.Const("%2f"),
                Gen.Const("%5C"),
                Gen.Const("%2E"),
                Gen.Const("%40"),
                Gen.Const("%252F"),
                Gen.Const("http:"),
                Gen.Const("https:"),
                Gen.Const("attacker.example"),
                Gen.Const("user:pass@"),
                Gen.Const(":8080"),
                Gen.Char['a', 'z'].Select(char.ToString))
            .Array[0, MaxPieces]
            .Select(string.Concat);

    /// <summary>Verifies the guard leaves every path that doesn't start with two separators unchanged, and that any guarded
    /// path that parses as a relative reference resolves on the base address's authority.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task PreventNetworkPathReference_AnyPath_ResolvesOnBaseAuthority() =>
        AuthorityAttackGen.SampleAsync(static async path =>
        {
            var guarded = RelativeRequestUri.PreventNetworkPathReference(path);

            if (path.Length < 2 || path[0] is not ('/' or '\\') || path[1] is not ('/' or '\\'))
            {
                await Assert.That(guarded).IsEqualTo(path);
            }

            // A value that can't be read as a relative reference, or can't be merged (for example a "http:" scheme
            // with no host against an https base), never produces a request, which is a safe outcome.
            if (!Uri.TryCreate(guarded, UriKind.Relative, out var relative)
                || !Uri.TryCreate(new(BaseAddress), relative, out var resolved))
            {
                return;
            }

            using (Assert.Multiple())
            {
                await Assert.That(resolved.Authority).IsEqualTo(ConfiguredAuthority);
                await Assert.That(resolved.UserInfo).IsEmpty();
            }
        });

    /// <summary>Verifies no caller value sends a request off the configured host, through either request builder, either
    /// URL resolution mode, and every route shape. Refit may reject a value before sending, but never redirect it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AnyBuilderAndRoute_AnyCallerValue_NeverLeavesConfiguredHost() =>
        Gen.Select(
                Gen.Bool,
                Gen.OneOf(UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986),
                Gen.Enum<FixtureRoute>(),
                AuthorityAttackGen)
            .SampleAsync(static async (useReflection, urlResolution, route, value) =>
            {
                List<string> sent;
                try
                {
                    sent = await SendAsync(useReflection, urlResolution, route, value);
                }
                catch (Exception ex) when (ex is UriFormatException or ArgumentException or ApiRequestException { InnerException: UriFormatException })
                {
                    // Rejecting a malformed value, a slash-less route under legacy resolution, or a reference HttpClient
                    // can't merge with the base address is a safe outcome: nothing is sent.
                    return;
                }

                await Assert.That(sent).All().Satisfy(
                    static uri => $"{new Uri(uri).UserInfo}@{new Uri(uri).Authority}",
                    static target => target.IsEqualTo($"@{ConfiguredAuthority}"));
            });
}

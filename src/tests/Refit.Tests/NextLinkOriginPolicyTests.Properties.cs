// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the origin rules <see cref="NextLinkOriginPolicy"/> applies to random links.</summary>
public partial class NextLinkOriginPolicyTests
{
    /// <summary>The highest port number a generated origin may use before the test adds one to it.</summary>
    private const int HighestBasePort = 65_534;

    /// <summary>Gets a generator of host labels.</summary>
    private static Gen<string> LabelGen { get; } = Gen.Char["abcdefghijklmnopqrstuvwxyz"].Array[1, 10].Select(static characters => new string(characters));

    /// <summary>Gets a generator of path and query text valid in an absolute URI.</summary>
    private static Gen<string> PathAndQueryGen { get; } = Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789/-_=&"].Array[0, 20].Select(static characters => new string(characters));

    /// <summary>Gets a generator of http and https schemes.</summary>
    private static Gen<string> SchemeGen { get; } = Gen.OneOf("http", "https");

    /// <summary>Verifies a link naming an allowed scheme, host and port is allowed whatever follows the origin and however the host is cased.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Allow_AnyPathOnAllowedOrigin_IsAllowed() =>
        Gen.Select(SchemeGen, LabelGen, Gen.Int[1, HighestBasePort], PathAndQueryGen, Gen.Bool).SampleAsync(static async (scheme, label, port, path, upperCaseHost) =>
        {
            var host = $"{label}.example";
            Uri origin = new($"{scheme}://{host}:{port}/base/");
            var policy = NextLinkOriginPolicy.Allow(origin);
            var linkHost = upperCaseHost ? host.ToUpperInvariant() : host;

            await Assert.That(policy.IsAllowed(new($"{scheme}://{linkHost}:{port}/{path}"))).IsTrue();
        });

    /// <summary>Verifies a link on a different host, scheme or port from the only allowed origin is refused.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Allow_AnyDifferentOrigin_IsRefused() =>
        Gen.Select(LabelGen, LabelGen, Gen.Int[1, HighestBasePort], PathAndQueryGen).SampleAsync(static async (first, second, port, path) =>
        {
            Uri origin = new($"https://{first}.example:{port}/");
            var policy = NextLinkOriginPolicy.Allow(origin);

            using var scope = Assert.Multiple();
            await Assert.That(policy.IsAllowed(new($"https://{first}x.{second}.example:{port}/{path}"))).IsFalse();
            await Assert.That(policy.IsAllowed(new($"http://{first}.example:{port}/{path}"))).IsFalse();
            await Assert.That(policy.IsAllowed(new($"https://{first}.example:{port + 1}/{path}"))).IsFalse();
        });

    /// <summary>Verifies user information always refuses a link, even under the unrestricted policy.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task IsAllowed_LinkWithUserInfo_IsAlwaysRefused() =>
        Gen.Select(SchemeGen, LabelGen, LabelGen, PathAndQueryGen).SampleAsync(static async (scheme, user, host, path) =>
        {
            Uri link = new($"{scheme}://{user}:secret@{host}.example/{path}");
            Uri origin = new($"{scheme}://{host}.example/");
            var restricted = NextLinkOriginPolicy.Allow(origin);

            using var scope = Assert.Multiple();
            await Assert.That(NextLinkOriginPolicy.Unrestricted.IsAllowed(link)).IsFalse();
            await Assert.That(restricted.IsAllowed(link)).IsFalse();
        });

    /// <summary>Verifies the unrestricted policy allows every plain http or https link, and refuses other schemes and relative links.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task IsAllowed_Unrestricted_AllowsOnlyAbsoluteHttpLinks() =>
        Gen.Select(SchemeGen, LabelGen, PathAndQueryGen).SampleAsync(static async (scheme, host, path) =>
        {
            using var scope = Assert.Multiple();
            await Assert.That(NextLinkOriginPolicy.Unrestricted.IsAllowed(new($"{scheme}://{host}.example/{path}"))).IsTrue();
            await Assert.That(NextLinkOriginPolicy.Unrestricted.IsAllowed(new($"ftp://{host}.example/{path}"))).IsFalse();
            await Assert.That(NextLinkOriginPolicy.Unrestricted.IsAllowed(new($"/{path}", UriKind.Relative))).IsFalse();
        });

    /// <summary>Verifies a relative link resolves onto the origin of the page it came from, and never onto another.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Resolve_RelativeLink_StaysOnReferrerOrigin() =>
        Gen.Select(SchemeGen, LabelGen, LabelGen, LabelGen).SampleAsync(static async (scheme, host, directory, leaf) =>
        {
            Uri referrer = new($"{scheme}://{host}.example/{directory}/");
            var policy = NextLinkOriginPolicy.Allow(referrer);

            var resolved = policy.Resolve(new($"{leaf}?page=2", UriKind.Relative), referrer);
            var fromOrigin = policy.Resolve(new($"/{leaf}", UriKind.Relative), referrer: null);

            using var scope = Assert.Multiple();
            await Assert.That(resolved.IsAbsoluteUri).IsTrue();
            await Assert.That(resolved.Authority).IsEqualTo(referrer.Authority);
            await Assert.That(resolved.Scheme).IsEqualTo(scheme);
            await Assert.That(fromOrigin.Authority).IsEqualTo(referrer.Authority);
        });

    /// <summary>Verifies a link is refused with an exception exactly when the policy would not allow it.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Resolve_AbsoluteLink_ThrowsExactlyWhenNotAllowed() =>
        Gen.Select(LabelGen, LabelGen, Gen.Bool).SampleAsync(static async (allowedHost, linkHost, sameHost) =>
        {
            Uri origin = new($"https://{allowedHost}.example/");
            var policy = NextLinkOriginPolicy.Allow(origin);
            Uri link = new($"https://{(sameHost ? allowedHost : $"{linkHost}.other")}.example/items");
            var allowed = policy.IsAllowed(link);

            var threw = false;
            try
            {
                _ = policy.Resolve(link, referrer: null);
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }

            await Assert.That(threw).IsEqualTo(!allowed);
        });

    /// <summary>Verifies a policy description never contains a path or query, so tokens in links never reach a message.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ToString_AnyOrigin_NamesOnlySchemeAndAuthority() =>
        Gen.Select(SchemeGen, LabelGen, LabelGen).SampleAsync(static async (scheme, host, secret) =>
        {
            Uri origin = new($"{scheme}://{host}.example/path?token={secret}");
            var policy = NextLinkOriginPolicy.Allow(origin);

            await Assert.That(policy.ToString()).IsEqualTo($"Allow({scheme}://{host}.example)");
        });
}

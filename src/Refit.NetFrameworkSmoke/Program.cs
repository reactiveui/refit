// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Refit;
using Refit.NetFrameworkSmoke;

const int ExpectedTodoId = 42;

const int SearchPage = 3;

const string MissingClientFragment = "doesn't look like a Refit interface";

const string ConfiguredAuthority = "netfx.refit.test";

const int StalledCancelAfterMilliseconds = 200;

const int StalledTimeoutSeconds = 30;

// The smoke types have no source-generated JSON context, so typed replies need the reflection-based metadata.
ReflectionSupport.EnsureRegistered();

var handler = new NetFrameworkSmokeHandler();

using var client = new HttpClient(handler) { BaseAddress = new("https://netfx.refit.test") };

// .NET Framework does not define [ModuleInitializer], so the generator declares the attribute itself. The compiler still
// lowers it into the module constructor, which registers the generated factories when ForGenerated runs it.
var api = RestService.ForGenerated<INetFrameworkSmokeApi>(client);

var fetched = await api.GetTodoAsync(ExpectedTodoId).ConfigureAwait(false);

if (fetched.Id != ExpectedTodoId || fetched.Title != "fetched on net framework")
{
    throw new InvalidOperationException("The .NET Framework GET response was not deserialized correctly.");
}

var created = await api.CreateTodoAsync(new(ExpectedTodoId, "prove net framework")).ConfigureAwait(false);

if (created.Id != ExpectedTodoId || created.Title != "prove net framework")
{
    throw new InvalidOperationException("The .NET Framework POST response was not deserialized correctly.");
}

if (!handler.SawPostBody)
{
    throw new InvalidOperationException("The .NET Framework request body was not serialized through Refit.");
}

var searched = await api.SearchAsync("a b", SearchPage).ConfigureAwait(false);

if (searched != "found" || !handler.SawExpectedQuery)
{
    throw new InvalidOperationException("The .NET Framework generated query string was not constructed correctly.");
}

// A caller value that expands to "//host" or "\/host" must not replace the configured host. .NET Framework parses
// relative references with its own Uri rules, so check both URL resolution modes here as well.
string[] networkPathValues = ["/attacker.example/collect", "\\/attacker.example/collect", "\\attacker.example/", "%2Fattacker.example/collect"];

foreach (var urlResolution in new[] { UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986 })
{
    var guarded = RestService.ForGenerated<INetFrameworkSmokeApi>(client, new RefitSettings { UrlResolution = urlResolution });
    foreach (var value in networkPathValues)
    {
        await RequireConfiguredHostAsync(() => guarded.GetCatchAllAsync(value), urlResolution, value).ConfigureAwait(false);
        await RequireConfiguredHostAsync(() => guarded.GetEncodedCatchAllAsync(value), urlResolution, value).ConfigureAwait(false);
        await RequireConfiguredHostAsync(() => guarded.GetEncodedUnescapedCatchAllAsync(value), urlResolution, value).ConfigureAwait(false);
    }
}

// A body that stops arriving must not keep the bounded buffer read alive after the caller cancels. The .NET Framework
// buffering overload takes no token, so Refit disposes the content to end the read.
using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(StalledCancelAfterMilliseconds)))
{
    var stalled = api.GetStalledTodoAsync(cancellation.Token);
    var finished = await Task.WhenAny(stalled, Task.Delay(TimeSpan.FromSeconds(StalledTimeoutSeconds))).ConfigureAwait(false);
    if (finished != stalled)
    {
        throw new InvalidOperationException("The .NET Framework bounded response read did not stop when the request was cancelled.");
    }

    try
    {
        _ = await stalled.ConfigureAwait(false);
        throw new InvalidOperationException("The .NET Framework stalled response unexpectedly completed.");
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested && handler.StalledBody.IsDisposed)
    {
        // Expected: the read was abandoned and its body released.
    }
}

// Sends one request and throws when it reached a host other than the configured one. The status is irrelevant: the
// smoke handler answers unknown paths with 404, and only the URI the request reached is checked.
async Task RequireConfiguredHostAsync(Func<Task<string>> send, UrlResolutionMode urlResolution, string value)
{
    try
    {
        _ = await send().ConfigureAwait(false);
    }
    catch (ApiException)
    {
        // A 404 still proves which host the request reached.
    }

    if (handler.LastRequestUri?.Authority != ConfiguredAuthority)
    {
        throw new InvalidOperationException(
            $"The .NET Framework {urlResolution} request for '{value}' reached '{handler.LastRequestUri}' instead of the configured host.");
    }
}

// Resolving the same interface twice must reuse the cached generated type rather than resolving it again.
if (RestService.ForGenerated<INetFrameworkSmokeApi>(client) is null)
{
    throw new InvalidOperationException("The .NET Framework repeat lookup did not return a generated client.");
}

// An interface the generator never saw must still report that clearly instead of failing some other way.
string? missingClientMessage = null;

try
{
    _ = RestService.ForGenerated<INoGeneratedClientApi>(client);
}
catch (InvalidOperationException ex)
{
    missingClientMessage = ex.Message;
}

if (missingClientMessage?.IndexOf(MissingClientFragment, StringComparison.Ordinal) < 0
    || missingClientMessage is null)
{
    throw new InvalidOperationException("The .NET Framework lookup for a missing generated client did not report it.");
}

Console.WriteLine("Refit .NET Framework smoke test passed.");

/// <summary>The generated top-level program's declaring type, sealed so the JIT can devirtualize its members.</summary>
internal sealed partial class Program
{
    /// <summary>Initializes a new instance of the <see cref="Program"/> class. Unused; the entry point is the generated top-level <c>Main</c>.</summary>
    private Program()
    {
    }
}

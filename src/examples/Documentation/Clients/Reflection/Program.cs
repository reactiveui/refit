// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Refit.Documentation;

using SampleHost host = new();

await ReflectionClients.RunAsync(host);

Console.WriteLine("Reflection client examples passed.");

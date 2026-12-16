// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks the generator's name and text buffers with repeated operations.</summary>
public static partial class GeneratorComponentTests
{
    /// <summary>Checks that reserving and allocating names agrees with a set model.</summary>
    public partial class UniqueNameBuilderTests
    {
        /// <summary>Verifies that a free name is returned unchanged, otherwise the first free numeric suffix is used.</summary>
        /// <returns>A task representing the asynchronous test.</returns>
        [Test]
        public Task New_ReservationsAndAllocations_UseFirstFreeName() =>
            Gen.Select(Gen.Bool, Gen.OneOf("path", "path0", "path1", "Path", "arg")).Array[1, 35].SampleAsync(static async steps =>
            {
                var builder = new UniqueNameBuilder();
                var reserved = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (reserve, name) in steps)
                {
                    if (reserve)
                    {
                        builder.Reserve(name);
                        _ = reserved.Add(name);
                        await Assert.That(builder.Contains(name)).IsTrue();
                    }
                    else
                    {
                        var expected = Enumerable.Range(0, reserved.Count + 1)
                            .Select(index => index == 0 ? name : $"{name}{(index - 1).ToString(CultureInfo.InvariantCulture)}")
                            .First(candidate => !reserved.Contains(candidate));
                        await Assert.That(builder.New(name)).IsEqualTo(expected);
                        _ = reserved.Add(expected);
                    }
                }
            });
    }

    /// <summary>Checks emitted text across buffer growth and several append forms.</summary>
    public partial class PooledStringBuilderTests
    {
        /// <summary>Verifies append operations and buffer growth preserve the same text as a standard string builder.</summary>
        /// <returns>A task representing the asynchronous test.</returns>
        [Test]
        public Task Append_OperationSequence_MatchesStringBuilder() =>
            Gen.Select(Gen.Char, Gen.Int, Gen.Char.Array[1, 60], Gen.Bool).Array[8, 20].SampleAsync(static async operations =>
            {
                var builder = new PooledStringBuilder();
                var model = new StringBuilder();
                foreach (var (character, number, characters, line) in operations)
                {
                    var text = new string(characters);
                    _ = builder.Append(character).Append(number);
                    _ = model.Append(character).Append(number.ToString(CultureInfo.InvariantCulture));
                    if (line)
                    {
                        _ = builder.AppendLine(text);
                        _ = model.Append(text).Append('\n');
                    }
                    else
                    {
                        var transferred = new PooledStringBuilder().Append(text);
                        _ = builder.Append(transferred);
                        _ = model.Append(text);
                        await Assert.That(transferred.ToString()).IsEqualTo(string.Empty);
                    }
                }

                await Assert.That(builder.ToString()).IsEqualTo(model.ToString());
            });

        /// <summary>Verifies appending a null or empty string adds nothing and returns the same builder.</summary>
        /// <returns>A task representing the asynchronous test.</returns>
        [Test]
        public async Task AppendNullOrEmptyAddsNothing()
        {
            var builder = new PooledStringBuilder().Append("ab");

            var afterNull = builder.Append((string?)null);
            var afterEmpty = builder.Append(string.Empty);

            await Assert.That(afterNull).IsSameReferenceAs(builder);
            await Assert.That(afterEmpty).IsSameReferenceAs(builder);
            await Assert.That(builder.Length).IsEqualTo("ab".Length);
            await Assert.That(builder.ToString()).IsEqualTo("ab");
        }
    }
}

// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks buffer edits against the same operations on a standard string builder.</summary>
public sealed partial class ValueStringBuilderTests
{
    /// <summary>A buffer that can hold only a few characters before it grows.</summary>
    private const int SmallStackCapacity = 4;

    /// <summary>A buffer large enough for most short edit sequences.</summary>
    private const int LargeStackCapacity = 256;

    /// <summary>Operations that modify a string buffer.</summary>
    private enum BufferEdit
    {
        /// <summary>Appends one character.</summary>
        AppendChar = 0,
        /// <summary>Appends a string.</summary>
        AppendString = 1,
        /// <summary>Appends a span.</summary>
        AppendSpan = 2,
        /// <summary>Appends a repeated character.</summary>
        AppendRepeated = 3,
        /// <summary>Inserts a string.</summary>
        InsertString = 4,
        /// <summary>Inserts a repeated character.</summary>
        InsertRepeated = 5,
        /// <summary>Reserves and fills a span.</summary>
        FillSpan = 6,
        /// <summary>Shortens the text.</summary>
        Truncate = 7,
    }

    /// <summary>Verifies editing across stack and pooled storage does not change the resulting text.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Edit_OperationSequence_MatchesStringBuilder() =>
        Gen.Select(Gen.Enum<BufferEdit>(), Gen.Char.Array[1, 20], Gen.Int[0, 30])
            .Array[1, 45].SampleAsync(static async operations =>
            {
                var expected = new StringBuilder();
                foreach (var (edit, chars, length) in operations)
                {
                    ApplyModelEdit(expected, edit, chars, length);
                }

                await Assert.That(ApplyBufferEdits(operations, 0)).IsEqualTo(expected.ToString());
                await Assert.That(ApplyBufferEdits(operations, SmallStackCapacity)).IsEqualTo(expected.ToString());
                await Assert.That(ApplyBufferEdits(operations, LargeStackCapacity)).IsEqualTo(expected.ToString());
            });

    /// <summary>Applies all edits to the stack-backed buffer.</summary>
    /// <param name="operations">The sampled edits.</param>
    /// <param name="capacity">The size of the initial stack buffer.</param>
    /// <returns>The final text.</returns>
    private static string ApplyBufferEdits((BufferEdit Edit, char[] Chars, int Count)[] operations, int capacity)
    {
        Span<char> storage = stackalloc char[LargeStackCapacity];
        var buffer = new ValueStringBuilder(storage[..capacity]);
        try
        {
            foreach (var (edit, chars, count) in operations)
            {
                ApplyBufferEdit(ref buffer, edit, chars, count);
            }

            return buffer.ToString();
        }
        finally
        {
            buffer.Dispose();
        }
    }

    /// <summary>Applies one sampled operation to the pooled buffer.</summary>
    /// <param name="buffer">The buffer under test.</param>
    /// <param name="edit">The operation to apply.</param>
    /// <param name="chars">The characters to write.</param>
    /// <param name="count">The repeat count or position seed.</param>
    private static void ApplyBufferEdit(ref ValueStringBuilder buffer, BufferEdit edit, char[] chars, int count)
    {
        var position = count % (buffer.Length + 1);
        switch (edit)
        {
            case BufferEdit.AppendChar:
                {
                    buffer.Append(chars[0]);
                    break;
                }

            case BufferEdit.AppendString:
                {
                    buffer.Append(new string(chars));
                    break;
                }

            case BufferEdit.AppendSpan:
                {
                    buffer.Append(chars.AsSpan());
                    break;
                }

            case BufferEdit.AppendRepeated:
                {
                    buffer.Append(chars[0], count);
                    break;
                }

            case BufferEdit.InsertString:
                {
                    buffer.Insert(position, new(chars));
                    break;
                }

            case BufferEdit.InsertRepeated:
                {
                    buffer.Insert(position, chars[0], count);
                    break;
                }

            case BufferEdit.FillSpan:
                {
                    chars.CopyTo(buffer.AppendSpan(chars.Length));
                    break;
                }

            case BufferEdit.Truncate:
                {
                    buffer.Length = position;
                    break;
                }
        }
    }

    /// <summary>Updates the reference text for one edit.</summary>
    /// <param name="model">The reference text.</param>
    /// <param name="edit">The operation to apply.</param>
    /// <param name="chars">The characters to write.</param>
    /// <param name="count">The repeat count or position seed.</param>
    private static void ApplyModelEdit(StringBuilder model, BufferEdit edit, char[] chars, int count)
    {
        var position = count % (model.Length + 1);
        switch (edit)
        {
            case BufferEdit.AppendChar:
                {
                    _ = model.Append(chars[0]);
                    break;
                }

            case BufferEdit.AppendRepeated:
                {
                    _ = model.Append(chars[0], count);
                    break;
                }

            case BufferEdit.InsertString:
                {
                    _ = model.Insert(position, chars);
                    break;
                }

            case BufferEdit.InsertRepeated:
                {
                    _ = model.Insert(position, new string(chars[0], count));
                    break;
                }

            case BufferEdit.Truncate:
                {
                    model.Length = position;
                    break;
                }

            default:
                {
                    _ = model.Append(chars);
                    break;
                }
        }
    }
}

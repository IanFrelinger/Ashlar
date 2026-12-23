using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Ashlar.Manifest;

/// <summary>
/// Pre-parse guards both loaders apply before YAML ever reaches the deserializer.
///
/// <para>Five rules, all fail-closed. SIZE: a manifest or policy over 1 MB is rejected —
/// no honest configuration document is that large, and the cap bounds parser work on
/// garbage. ALIASES: YAML anchors/aliases are rejected outright, because YamlDotNet
/// expands them and a small document can be crafted to expand exponentially (the classic
/// billion-laughs shape); ashlar documents never need them. The scan is textual and
/// deliberately a little over-eager — a scalar that genuinely needs a token shaped like
/// <c>&amp;name</c> or <c>*name</c> in anchor position does not belong in these files, and
/// the rejection says exactly what to change. DUPLICATE KEYS: a mapping with the same key
/// twice is refused rather than resolved last-one-wins. The safety documents are the one
/// place an ambiguity must never quietly pick the more permissive reading — a duplicate
/// <c>mode:</c> in a merge-conflicted or tampered policy would otherwise silently arm the
/// second value. DEPTH: at most 64 nested mappings/sequences are allowed, counted in the
/// iterative event scan before a deserializer can exhaust the process stack. KEPT REFUSALS:
/// shapes an earlier parser refused stay refused; see <c>YamlGuard.KeptRefusals.cs</c>.</para>
/// </summary>
public static partial class YamlGuard
{
    /// <summary>1 MB. Configuration, not cargo.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <summary>Maximum number of simultaneously open YAML mappings and sequences.</summary>
    public const int MaxDepth = 64;

    [GeneratedRegex(@"(^|[\s\[,{])[&*][A-Za-z0-9_]", RegexOptions.Multiline)]
    private static partial Regex AnchorOrAlias();

    /// <summary>
    /// Returns false with a reason when the raw document violates a guard.
    /// </summary>
    public static bool Check(string yaml, string documentName, out string reason)
    {
        if (yaml.Length > MaxBytes)
        {
            reason = $"REJECTED: {documentName} is {yaml.Length:N0} characters; the limit is {MaxBytes:N0}. "
                   + "These are configuration documents — if something this large seems necessary, it belongs elsewhere.";
            return false;
        }

        var match = AnchorOrAlias().Match(yaml);
        if (match.Success)
        {
            reason = $"REJECTED: {documentName} contains a YAML anchor or alias ('{match.Value.Trim()}…'). "
                   + "Anchors and aliases are not permitted — they enable exponential-expansion attacks and "
                   + "ashlar documents never need them. Write the value out literally.";
            return false;
        }

        if (!CheckStructure(yaml, documentName, out reason))
        {
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Walks the event stream without recursive deserialization. Rejects excessive container
    /// depth and duplicate scalar keys. Malformed YAML is left to the loader's parse-error
    /// handling, but a depth violation already observed is never passed to the deserializer.
    /// </summary>
    private static bool CheckStructure(string yaml, string documentName, out string reason)
    {
        reason = string.Empty;
        try
        {
            var parser = new Parser(new StringReader(yaml));
            // One frame per open container. IsMapping distinguishes mappings (alternating
            // key/value) from sequences; ExpectingKey tracks whether the next scalar in a
            // mapping is a key. Keys is the set of keys already seen in that mapping.
            var stack = new Stack<Frame>();
            var nullKeys = new List<Mark>();
            var needsTokenScan = false;

            while (parser.MoveNext())
            {
                if (parser.Current is MappingStart or SequenceStart && stack.Count >= MaxDepth)
                {
                    reason = $"REJECTED: {documentName} exceeds the YAML nesting depth limit of {MaxDepth}. "
                           + "Reduce nested mappings and sequences before loading this document.";
                    return false;
                }

                switch (parser.Current)
                {
                    case MappingStart:
                        ConsumeValueSlot(stack);
                        stack.Push(new Frame(isMapping: true));
                        break;
                    case SequenceStart:
                        ConsumeValueSlot(stack);
                        stack.Push(new Frame(isMapping: false));
                        break;
                    case MappingEnd:
                    case SequenceEnd:
                        if (stack.Count > 0) stack.Pop();
                        break;
                    case Scalar scalar:
                        needsTokenScan |= scalar.Style is ScalarStyle.Literal or ScalarStyle.Folded || !scalar.Anchor.IsEmpty;
                        if (scalar is { IsKey: true, Style: ScalarStyle.Plain } && ReadsAsNull(scalar.Value))
                        {
                            nullKeys.Add(scalar.Start);
                        }

                        if (stack.Count > 0 && stack.Peek() is { IsMapping: true } frame && frame.ExpectingKey)
                        {
                            if (!frame.Keys.Add(scalar.Value))
                            {
                                reason = $"REJECTED: {documentName} defines the key '{scalar.Value}' more than once in the same mapping. "
                                       + "The safety envelope must be unambiguous — a duplicate key is refused, not silently resolved to "
                                       + "the last value. Remove the duplicate (a stray one is usually a merge-conflict artifact).";
                                return false;
                            }
                            frame.ExpectingKey = false;   // the next scalar/container is this key's value
                        }
                        else
                        {
                            ConsumeValueSlot(stack);       // a scalar value, or a sequence item
                        }
                        break;
                }
            }

            // Only now: the token scan costs more per level of nesting, and the depth is known to be bounded.
            if ((needsTokenScan || nullKeys.Count > 0) && FindKeptRefusal(yaml, nullKeys) is { } kept)
            {
                reason = $"REJECTED: {documentName} could not be parsed: {kept}";
                return false;
            }
        }
        catch (YamlException)
        {
            return true;   // let the deserializer report the malformed-document error
        }
        catch (InvalidOperationException)
        {
            // The scanner throws this, not a YamlException, for flow text left of its block's indentation.
            reason = $"REJECTED: {documentName} could not be parsed: text inside brackets is not indented far enough.";
            return false;
        }

        return true;
    }

    // After a mapping value (scalar, or a whole nested container) is consumed, the parent
    // mapping expects a key again.
    private static void ConsumeValueSlot(Stack<Frame> stack)
    {
        if (stack.Count > 0 && stack.Peek() is { IsMapping: true } frame && !frame.ExpectingKey)
        {
            frame.ExpectingKey = true;
        }
    }

    private sealed class Frame
    {
        public Frame(bool isMapping)
        {
            IsMapping = isMapping;
            ExpectingKey = isMapping;
        }

        public bool IsMapping { get; }
        public bool ExpectingKey { get; set; }
        public HashSet<string> Keys { get; } = new(StringComparer.Ordinal);
    }
}

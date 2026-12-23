using YamlDotNet.Core;
using YamlDotNet.Core.Tokens;

namespace Ashlar.Manifest;

/// <summary>
/// Refusals YamlDotNet 13.7.1 made that 18.1.2 no longer does.
///
/// <para>A parser update must not be what makes a refused policy valid, so the loaders keep refusing
/// these. They follow the 13.7.1 rules and are stricter in one spelling only, noted under KEYS:</para>
/// <list type="bullet">
/// <item>KEYS: a plain mapping key that reads as null (empty, <c>~</c>, <c>null</c>, <c>Null</c>,
/// <c>NULL</c>) is refused unless a <c>:</c> marks it as a key: <c>{null: b}</c> loads, while
/// <c>{? null : b}</c>, <c>{null}</c> and <c>{a: "m", : }</c> do not. In a block mapping <c>? null</c>
/// loads when its <c>:</c> follows. 13.7.1 did load <c>{? null : b}</c> where the <c>{</c> itself could
/// have started a key, such as on a line of its own; here it is refused wherever it stands.</item>
/// <item>BLOCK SCALARS: a literal (<c>|</c>) whose first line holds only spaces, two or more of them and
/// at least two beyond any stated indentation, is refused. So is a folded one (<c>&gt;</c>) that starts
/// with a blank line and has a leading blank line wider than the line that follows them.</item>
/// <item>ANCHORS: an anchored scalar as the last value of a flow mapping (<c>{a: &amp;-x b}</c>) is refused.
/// Only names the textual anchor rule does not recognise get this far.</item>
/// </list>
/// </summary>
public static partial class YamlGuard
{
    private static bool ReadsAsNull(string value) => value is "" or "~" or "null" or "Null" or "NULL";

    /// <summary>
    /// Describes the first kept refusal in a document that already passed the structure scan, or
    /// returns null. <paramref name="nullKeys"/> holds the start of every plain null-like mapping key.
    /// </summary>
    private static string? FindKeptRefusal(string yaml, List<Mark> nullKeys)
    {
        var marked = new HashSet<long>();       // starts of keys that a ':' marks as keys
        var indents = new Stack<long>();        // columns of the open block collections
        var flowLevel = 0;
        Key? key = null;                        // a key token whose node has not been scanned yet
        long nodeStart = -1;                    // where the current node starts: its tag, anchor or text
        long awaitingValue = -1;                // a key that counts as marked if a ':' comes next
        var isValue = false;                    // the current node follows a ':'
        Mark? anchor = null;                    // the anchor of the current node
        Mark? anchoredValue = null;             // the anchor of the scalar value just scanned

        var scanner = new Scanner(new StringReader(yaml));
        while (scanner.MoveNext())
        {
            var token = scanner.Current!;
            if (token is Value && awaitingValue >= 0) marked.Add(awaitingValue);
            awaitingValue = -1;

            if (token is FlowMappingEnd && anchoredValue is { } at)
            {
                return $"({at}): an anchor is not permitted here. Write the value out literally.";
            }
            anchoredValue = null;

            if (nodeStart < 0) nodeStart = token.Start.Index;

            switch (token)
            {
                case Key next:
                    key = next;
                    nodeStart = -1;
                    continue;
                case Tag:
                    continue;
                case Anchor:
                    anchor = token.Start;
                    continue;
                case BlockMappingStart or BlockSequenceStart:
                    indents.Push(token.Start.Column - 1);
                    break;
                case BlockEnd:
                    if (indents.Count > 0) indents.Pop();
                    break;
                case FlowMappingStart or FlowSequenceStart:
                    flowLevel++;
                    break;
                case FlowMappingEnd or FlowSequenceEnd:
                    flowLevel--;
                    break;
                case Scalar scalar:
                    if (scalar.Style is ScalarStyle.Literal or ScalarStyle.Folded
                        && HasRefusedLeadingBlank(yaml, (int)scalar.Start.Index, indents.Count > 0 ? indents.Peek() : -1))
                    {
                        return $"({scalar.Start}): a block scalar must not start with a blank line that is indented. "
                             + "Remove the spaces from that line, or the line itself.";
                    }

                    if (isValue)
                    {
                        anchoredValue = anchor;
                    }
                    else if (key is null)
                    {
                        // A flow mapping key whose ':' is on a later line has no key token.
                        if (flowLevel > 0) awaitingValue = nodeStart;
                    }
                    // An implicit key has no text of its own; an explicit one is the '?'.
                    else if (key.Start.Index == key.End.Index) marked.Add(nodeStart);
                    else if (flowLevel == 0) awaitingValue = nodeStart;
                    break;
            }

            isValue = token is Value;
            key = null;
            anchor = null;
            nodeStart = -1;
        }

        foreach (var start in nullKeys)
        {
            if (!marked.Contains(start.Index))
            {
                return $"({start}): a mapping key is empty or null. Quote the name if it is meant as text.";
            }
        }

        return null;
    }

    /// <summary>The leading-line rules of the 13.7.1 block scalar scanner, applied at the indicator.</summary>
    private static bool HasRefusedLeadingBlank(string yaml, int indicator, long parentIndent)
    {
        char At(int i) => i < yaml.Length ? yaml[i] : '\0';
        bool IsBreak(int i) => At(i) is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';
        int PastBreak(int i) => At(i) == '\r' && At(i + 1) == '\n' ? i + 2 : i + 1;

        var literal = At(indicator) == '|';
        var at = indicator + 1;
        long stated = 0;
        for (; At(at) is '+' or '-' or (>= '1' and <= '9'); at++)
        {
            if (char.IsAsciiDigit(At(at))) stated = Math.Max(parentIndent, 0) + (At(at) - '0');
        }

        while (at < yaml.Length && !IsBreak(at)) at++;
        if (at >= yaml.Length) return false;
        at = PastBreak(at);

        long firstBlank = -1, widest = 0, column;
        for (var first = true; ; first = false)
        {
            for (column = 0; (stated == 0 || column < stated) && At(at) == ' '; at++) column++;
            widest = Math.Max(widest, column);
            if (!IsBreak(at))
            {
                var spaces = 0;
                while (At(at + spaces) == ' ') spaces++;
                if (literal && first && spaces > 0 && IsBreak(at + spaces)) firstBlank = column + spaces;
                break;
            }

            if (first) firstBlank = column;
            at = PastBreak(at);
        }

        return literal
            ? firstBlank > 1 && stated < firstBlank - 1
            : firstBlank >= 0 && widest > column;
    }
}

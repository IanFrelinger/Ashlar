using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Ashlar.Manifest;
using FluentAssertions;
using Xunit;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Ashlar.Tests.Kernel;

/// <summary>
/// What YamlDotNet 13.7.1 made of a fixed set of documents, held against the version now pinned.
///
/// <para><c>YamlCompat/yamldotnet-13.7.1.json</c> was recorded by running this same class on 13.7.1.
/// Each case goes through every way this repository reads YAML: <see cref="PolicyLoader"/>,
/// <see cref="ManifestLoader"/> and <see cref="YamlStream"/> (tests only). A parser update that
/// changes a value, or accepts what was refused, fails here by case name. Parser wording is not
/// compared: the loaders pass it through and it is not a contract.</para>
///
/// <para><c>YamlCompat/reviewed-differences.json</c> holds every case where the result now differs. Any
/// other difference fails, and so does one of these going away. For the loaders they are all refusals of
/// documents that were accepted: an empty, <c>~</c> or <c>null</c> key in a flow-sequence pair
/// (<c>[a, : b]</c>) and an explicit key inside an explicit key, both only under a key the manifest loader
/// ignores, and <c>{? null : b}</c> where 13.7.1 let it through. Nothing here that the loaders refused is
/// accepted: 18.1.2 would, and <see cref="YamlGuard"/> keeps those refusals (<c>YamlKeptRefusalTests</c>).</para>
/// <para>The rest is <see cref="YamlStream"/> only: it reads some literal blocks, empty nested keys and
/// anchored values it refused before, groups nested explicit keys differently, and limits nesting.</para>
///
/// <para>Every run writes what it observed to <c>yaml-compat-observed.json</c> next to the test
/// assembly. A new case needs its 13.7.1 result recorded that way, with the kept-refusal check in
/// <see cref="YamlGuard"/> taken out so that the old parser alone decides, not copied from the current
/// version.</para>
/// </summary>
public sealed class YamlParserCompatibilityTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public void Every_reader_agrees_with_the_13_7_1_recording()
    {
        var observed = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, yaml) in Cases())
        {
            observed[name + " | policy"] = Policy(yaml);
            observed[name + " | manifest"] = Manifest(yaml);
            observed[name + " | stream"] = Stream(yaml);
        }

        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "yaml-compat-observed.json"),
            JsonSerializer.Serialize(observed, Json));

        var recorded = Read("yamldotnet-13.7.1.json");
        observed.Keys.Should().BeEquivalentTo(recorded.Keys, "every case needs a 13.7.1 recording, and none may be dropped");
        recorded.Count.Should().BeGreaterThan(200, "a near-empty recording would compare nothing");
        recorded.Values.Should().Contain(v => v.StartsWith("accepted", StringComparison.Ordinal))
            .And.Contain(v => v.StartsWith("refused", StringComparison.Ordinal));

        var differences = observed
            .Where(o => recorded[o.Key] != o.Value)
            .ToDictionary(o => o.Key, o => o.Value, StringComparer.Ordinal);
        differences.Should().BeEquivalentTo(Read("reviewed-differences.json"));
    }

    /// <summary>
    /// GHSA-r5w3-c3gf-w53h: a sequence that contains itself, used as a mapping key, overflowed the
    /// stack in <c>YamlStream.Load</c> before 18.1.2. That cannot be caught, so it runs in a child.
    /// </summary>
    [Theory]
    [InlineData("sequence-key")]
    [InlineData("mapping-key")]
    public async Task A_self_referencing_key_does_not_terminate_the_process(string shape)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        var probe = Path.Combine(AppContext.BaseDirectory, "InputSafetyProbe", "InputSafetyProbe.dll");
        File.Exists(probe).Should().BeTrue("the test build must include the child-process probe");
        foreach (var argument in new[] { probe, "yaml-stream", shape })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start YAML probe.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("YAML probe did not exit within 30 seconds.");
        }
        var output = await stdout + await stderr;
        process.ExitCode.Should().Be(0, output.Length > 2000 ? output[..2000] : output);
        output.Should().Contain("survived");
    }

    // ---------------------------------------------------------------- readers

    private static string Policy(string yaml) =>
        PolicyLoader.TryLoad(yaml, out var policy, out var reason)
            ? "accepted: " + JsonSerializer.Serialize(policy) : Refusal(reason);

    private static string Manifest(string yaml) =>
        ManifestLoader.TryLoad(yaml, out var manifest, out var reason)
            ? "accepted: " + JsonSerializer.Serialize(manifest) : Refusal(reason);

    private static string Refusal(string reason)
    {
        var at = reason.IndexOf("could not be parsed", StringComparison.Ordinal);
        return "refused: " + (at < 0 ? reason : reason[..at] + "could not be parsed");
    }

    private static string Stream(string yaml)
    {
        try
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(yaml));
            var tree = new StringBuilder();
            foreach (var document in stream.Documents) Write(document.RootNode, tree.Append("---"), 0);
            var text = tree.ToString();
            return text.Length <= 600 ? "accepted: " + text
                : $"accepted: {text.Length} chars, sha256 {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}";
        }
        catch (Exception ex) when (ex is YamlException or ArgumentException or InvalidOperationException)
        {
            return "refused";
        }
    }

    private static void Write(YamlNode node, StringBuilder to, int depth)
    {
        if (depth > 200) { to.Append("<deep>"); return; }
        var tag = node.Tag.IsEmpty ? "" : node.Tag.ToString();
        var anchor = node.Anchor.IsEmpty ? "" : "&" + node.Anchor;
        switch (node)
        {
            case YamlScalarNode scalar:
                to.Append($"{anchor}{tag}{scalar.Style}({JsonSerializer.Serialize(scalar.Value)})");
                break;
            case YamlSequenceNode sequence:
                to.Append(anchor).Append(tag).Append('[');
                foreach (var child in sequence.Children) { Write(child, to, depth + 1); to.Append(','); }
                to.Append(']');
                break;
            case YamlMappingNode mapping:
                to.Append(anchor).Append(tag).Append('{');
                foreach (var pair in mapping.Children)
                {
                    Write(pair.Key, to, depth + 1);
                    to.Append(':');
                    Write(pair.Value, to, depth + 1);
                    to.Append(',');
                }
                to.Append('}');
                break;
            default: to.Append(node.GetType().Name); break;
        }
    }

    private static Dictionary<string, string> Read(string name) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Fixture(name)))!;

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "YamlCompat", name);

    // ---------------------------------------------------------------- cases

    private const string ValidPolicy =
        "apiVersion: ashlar/v1\nkind: Policy\nsandbox:\n  root: /srv/app\n  writable: [/srv/app/bricks]\n"
        + "  enforceWritableAllowlist: true\nselfExtend:\n  mode: proposing\n  budget:\n    extensions: 3\n"
        + "    window: 24h\n  mayAdd: [brick]\n  gatesRequired: [sandbox, tests]\nnever:\n  - modify_gate\n"
        + "  - widen_sandbox\n  - access_signing_keys\n  - truncate_ledger\n  - grant_capability\n";

    private const string ValidManifest =
        "apiVersion: ashlar/v1\nkind: Application\nmetadata:\n  name: invoice-triage\n  version: 0.4.1\n"
        + "agents:\n  - id: classifier\n    model:\n      provider: ollama\n      id: llama3\n"
        + "    tools: [repo.fs.read, model.infer]\n    gates: [tests, security]\n"
        + "bricks:\n  - id: invoice.parse\n    version: 2.1.0\n    certified: ed25519:9f3c\n"
        + "targets:\n  - name: prod\n    platform: aws.fargate\n    profile: full\n";

    private static string With(string document, string old, string replacement)
    {
        document.Should().Contain(old, "a case that replaces nothing tests the unmodified document");
        return document.Replace(old, replacement, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Cases()
    {
        var cases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["valid policy"] = ValidPolicy,
            ["valid manifest"] = ValidManifest,
            ["valid policy, CRLF"] = ValidPolicy.Replace("\n", "\r\n", StringComparison.Ordinal),
            ["valid manifest, CRLF"] = ValidManifest.Replace("\n", "\r\n", StringComparison.Ordinal),
            ["valid policy, no final newline"] = ValidPolicy.TrimEnd('\n'),
            ["valid policy, byte order mark"] = "\uFEFF" + ValidPolicy,
            ["valid policy, document markers"] = "%YAML 1.2\n---\n" + ValidPolicy + "...\n",
            ["valid policy, comments"] = "# head\n" + With(ValidPolicy, "kind: Policy", "kind: Policy # tail"),
            ["two documents"] = ValidPolicy + "---\n" + ValidManifest,
            ["comment only"] = "# nothing\n",
            ["empty document"] = "---\n...\n",
            ["scalar root"] = "just text\n",
            ["sequence root"] = "- a\n- b\n",
            // The scaffold is what `ashlar init` really writes.
            ["scaffolded policy"] = Scaffold().Policy,
            ["scaffolded manifest"] = Scaffold().Manifest,

            // Missing and unknown keys.
            ["policy, unknown top-level key"] = ValidPolicy + "surprise: 1\n",
            ["policy, unknown nested key"] = With(ValidPolicy, "  root:", "  rooot: x\n  root:"),
            ["policy, wrong-case key"] = With(ValidPolicy, "selfExtend:", "SelfExtend:"),
            ["policy, no budget"] = With(ValidPolicy, "  budget:\n    extensions: 3\n    window: 24h\n", ""),
            ["policy, no sandbox root"] = With(ValidPolicy, "  root: /srv/app\n", ""),
            ["policy, no never list"] = ValidPolicy[..ValidPolicy.IndexOf("never:", StringComparison.Ordinal)],
            ["manifest, unknown top-level key"] = ValidManifest + "surprise: {a: [1, 2]}\n",
            ["manifest, unknown nested key"] = With(ValidManifest, "    version: 2.1.0", "    version: 2.1.0\n    x: y"),
            ["manifest, policy-owned key"] = ValidManifest + "never: []\n",
            ["manifest, no agents"] = "apiVersion: ashlar/v1\nkind: Application\nmetadata:\n  name: a\n",
            ["manifest, no version"] = With(ValidManifest, "  version: 0.4.1\n", ""),

            // Duplicate keys, anchors, merge keys, tags.
            ["policy, duplicate key"] = With(ValidPolicy, "  mode: proposing", "  mode: sealed\n  mode: proposing"),
            ["policy, duplicate key, one quoted"] = With(ValidPolicy, "  mode: proposing", "  \"mode\": sealed\n  mode: proposing"),
            ["manifest, duplicate unknown key"] = ValidManifest + "x: 1\nx: 2\n",
            ["anchor and alias"] = "a: &x [1, 2]\nb: *x\n",
            ["alias before its anchor"] = "a: *x\nb: &x 1\n",
            ["merge key"] = "base: &b {k: 1}\nuse:\n  <<: *b\n  j: 2\n",
            ["merge key without an alias"] = ValidManifest + "<<: {kind: Policy}\n",
            ["anchor redefined"] = "a: &x 1\nb: &x 2\nc: *x\n",
            ["tag !!str on a number"] = With(ValidPolicy, "window: 24h", "window: !!str 24"),
            ["tag !!int on an int"] = With(ValidPolicy, "extensions: 3", "extensions: !!int 3"),
            ["tag !!str on an int"] = With(ValidPolicy, "extensions: 3", "extensions: !!str 3"),
            ["tag !!int on a string"] = With(ValidManifest, "name: invoice-triage", "name: !!int 7"),
            ["tag unknown, local"] = With(ValidManifest, "name: invoice-triage", "name: !custom x"),
            ["tag unknown, on an ignored key"] = ValidManifest + "x: !Ref Something\n",
            ["tag unknown, verbatim"] = With(ValidManifest, "name: invoice-triage", "name: !<tag:example.com,2026:x> x"),
            ["tag non-specific"] = With(ValidManifest, "name: invoice-triage", "name: ! x"),
            ["tag on a mapping"] = With(ValidManifest, "metadata:", "metadata: !thing"),
            // "gates!!int" is a plain key, not a tag: an unknown key, ignored like any other.
            ["exclamation marks in a key"] = With(ValidManifest, "    gates: [tests, security]", "    gates!!int : [tests, security]"),
            ["tag binary"] = "a: !!binary aGVsbG8=\n",

            // Structure and scanner corners the release notes mention.
            ["key longer than 1024"] = ValidManifest + new string('k', 1500) + ": 1\n",
            ["quoted key longer than 1024"] = ValidManifest + "\"" + new string('k', 1500) + "\": 1\n",
            ["empty key"] = ": value\n",
            ["empty key, nested"] = "a:\n  : value\n",
            ["explicit key"] = "? a\n: b\n",
            ["explicit complex key"] = "? [a, b]\n: c\n",
            ["single pair in a flow sequence"] = "[a: b, c]\n",
            ["empty key in a flow pair"] = "[a, : b]\n",
            ["empty key in a flow pair, under an ignored key"] = ValidManifest + "x: [a, : b]\n",
            ["empty key in a flow pair, under an exclaimed key"] = With(ValidManifest, "    gates: [tests, security]", "    gates!!int : [tests,:  security]"),
            ["tilde key in a flow pair, under an ignored key"] = ValidManifest + "x: [a, ~: b]\n",
            ["null key in a flow pair, under an ignored key"] = ValidManifest + "x: [a, null: b]\n",
            ["empty key in a flow mapping, under an ignored key"] = ValidManifest + "x: {: b}\n",
            ["empty pair after a quoted value in a flow mapping"] = "{a: \"m\", : }\n",
            ["empty pair after a quoted value, under an ignored key"] = ValidManifest + "x: {a: \"m\", : }\n",
            ["empty pair after a single-quoted value, under an ignored key"] = ValidManifest + "x: {a: 'm', : }\n",
            ["empty pair after a plain value, under an ignored key"] = ValidManifest + "x: {a: m, : }\n",
            ["empty pair after a sequence, under an ignored key"] = ValidManifest + "x: {a: [m], : }\n",
            ["empty pair after a mapping, under an ignored key"] = ValidManifest + "x: {a: {b: m}, : }\n",
            ["empty key with a value after a quoted value, under an ignored key"] = ValidManifest + "x: {a: \"m\", : b}\n",
            ["manifest, empty pair after a quoted value"] = With(ValidManifest, "    model:\n      provider: ollama\n      id: llama3", "    model: {provider: ollama, id: \"llama3\", : }"),
            ["policy, empty pair after a quoted value"] = With(ValidPolicy, "  budget:\n    extensions: 3\n    window: 24h", "  budget: {extensions: 3, window: \"24h\", : }"),
            ["policy, empty pair after a quoted clearance"] = ValidPolicy + "clearances:\n  agents: {a: \"Secret\", : }\n",
            ["policy, empty pair after a plain clearance"] = ValidPolicy + "clearances:\n  agents: {a: Secret, : }\n",
            ["empty pair after an empty sequence, under an ignored key"] = ValidManifest + "x: {a: [], : }\n",
            ["null key without a colon, under an ignored key"] = ValidManifest + "x: {a: m, null}\n",
            ["tilde key without a colon, under an ignored key"] = ValidManifest + "x: {~}\n",
            ["explicit null key in a flow mapping, under an ignored key"] = ValidManifest + "x: {? null : b}\n",
            ["explicit null key in a block mapping, under an ignored key"] = ValidManifest + "x:\n  ? null\n  : b\n",
            ["explicit null key without a value, under an ignored key"] = ValidManifest + "x:\n  ? null\n",
            ["policy, agent named null"] = ValidPolicy + "clearances:\n  agents: {null: Secret}\n",
            ["policy, agent named null, explicit key"] = ValidPolicy + "clearances:\n  agents: {? null : Secret}\n",
            ["policy, agent named tilde, explicit key"] = ValidPolicy + "clearances:\n  agents: {? ~ : Secret}\n",
            ["policy, agent named null, explicit tagged key"] = ValidPolicy + "clearances:\n  agents: {? !!str null : Secret}\n",
            ["policy, agent named NULL, explicit key"] = ValidPolicy + "clearances:\n  agents: {a: Secret, ? NULL : Secret}\n",
            ["policy, agent named null, explicit key in a block mapping"] = ValidPolicy + "clearances:\n  agents:\n    ? null\n    : Secret\n",
            ["policy, agent named null, no clearance"] = ValidPolicy + "clearances:\n  agents: {a: Secret, null}\n",
            ["policy, agent with an empty name, explicit key"] = ValidPolicy + "clearances:\n  agents: {? : Secret}\n",
            ["policy, agent named null, explicit key, mapping on its own line"] = ValidPolicy + "clearances:\n  agents:\n    {? null : Secret}\n",
            ["explicit null key in a flow mapping in a sequence, under an ignored key"] = ValidManifest + "x: [{? null : b}]\n",
            ["policy, agent named null, colon on the next line"] = ValidPolicy + "clearances:\n  agents: {null # who\n      : Secret}\n",
            ["policy, anchored agent named null"] = ValidPolicy + "clearances:\n  agents: {&-x null: Secret}\n",
            ["policy, anchored last value in a flow mapping"] = ValidPolicy + "clearances:\n  agents: {a: &-x Secret}\n",
            ["policy, anchored value before another in a flow mapping"] = ValidPolicy + "clearances:\n  agents: {a: &-x Secret, b: Public}\n",
            ["anchored last value in a flow mapping, under an ignored key"] = ValidManifest + "x: {a: &-x b}\n",
            ["explicit key inside an explicit key, under an ignored key"] = ValidManifest + "x:\n  ? ? a\n    : b\n  : c\n",
            ["flow mapping with an explicit key as an explicit key, under an ignored key"] = ValidManifest + "x:\n  ? {? a : b}\n  : c\n",
            ["empty key in a block mapping, under an ignored key"] = ValidManifest + "x:\n  : b\n",
            ["flow key across lines"] = "[a\n]: b\n",
            ["flow key across lines, under an ignored key"] = ValidManifest + "x: {[a,\n  b]: c}\n",
            ["flow, trailing commas"] = "{a: [1, 2,], b: 3,}\n",
            ["flow across lines"] = "a: [1,\n  2,\n  3]\nb: {c: d,\n  e: f}\n",
            ["tab indentation"] = "a:\n\tb: 1\n",
            ["tab after a colon"] = "a:\tb\n",
            ["colon in a plain value"] = "a: b: c\n",
            ["hash in a plain value"] = "a: b#c\nd: e #f\n",
            ["less indented sequence"] = "a:\n- 1\n- 2\nb: 3\n",
            ["bad indentation"] = "a:\n    b: 1\n  c: 2\n",
            ["stray bracket"] = "a: ]\n",
            ["literal"] = "a: |\n  one\n   two\n\n  three\nb: 1\n",
            ["literal, strip"] = "a: |-\n  one\n\n\nb: 1\n",
            ["literal, keep"] = "a: |+\n  one\n\n\nb: 1\n",
            ["literal, only newlines"] = "a: |+\n\n\nb: 1\n",
            ["literal, only newlines, clip"] = "a: |\n\n\nb: 1\n",
            ["literal, only newlines, strip"] = "a: |-\n\n\nb: 1\n",
            ["literal, indentation indicator"] = "a: |2\n    one\n  two\n",
            ["literal, leading spaced empty line"] = "a: |\n    \n  one\nb: 1\n",
            ["literal, first line blank and indented as the text"] = "a: |\n  \n  one\nb: 1\n",
            ["manifest, literal, first line blank and indented as the text"] = With(ValidManifest, "version: 0.4.1", "version: |\n    \n    0.4.1"),
            ["policy, literal, first line blank and indented as the text"] = With(ValidPolicy, "window: 24h", "window: |-\n      \n      24h"),
            ["policy, literal sandbox root, first line blank and indented as the text"] = With(ValidPolicy, "root: /srv/app\n", "root: |-\n    \n    /srv/app\n"),
            ["policy, literal, first line blank, not indented"] = With(ValidPolicy, "window: 24h", "window: |-\n\n      24h"),
            ["policy, folded, first line blank and indented as the text"] = With(ValidPolicy, "root: /srv/app\n", "root: >-\n    \n    /srv/app\n"),
            ["policy, literal of blank lines only"] = ValidPolicy + "clearances:\n  default: |-\n    \n",
            ["policy, folded, blank lines only"] = ValidPolicy + "clearances:\n  default: >-\n    \n",
            ["policy, folded, blank lines only, unindented"] = ValidPolicy + "clearances:\n  default: >-\n\n",
            ["policy, literal, first line one space"] = With(ValidPolicy, "root: /srv/app\n", "root: |-\n \n    /srv/app\n"),
            ["policy, literal with an indicator, first line blank and indented as the text"] = With(ValidPolicy, "root: /srv/app\n", "root: |2-\n    \n    /srv/app\n"),
            ["manifest, literal with an indicator, first line blank and wider than the text"] = With(ValidManifest, "version: 0.4.1", "version: |1\n      \n   0.4.1"),
            ["folded"] = "a: >\n  one\n  two\n\n  three\n    four\nb: 1\n",
            ["folded, strip"] = "a: >-\n  one\n  two\n",
            ["literal, CRLF"] = "a: |\r\n  one\r\n  two\r\nb: 1\r\n",
            ["literal, strip, CRLF"] = "a: |-\r\n  one\r\n\r\nb: 1\r\n",
            ["literal, keep, CRLF"] = "a: |+\r\n  one\r\n\r\nb: 1\r\n",
            ["double-quoted escapes"] = "a: \"tab\\t nl\\n u\\u00e9 x\\x41 e\\e slash\\/ \\U0001F600\"\n",
            ["double-quoted, unknown escape"] = "a: \"\\q\"\n",
            ["double-quoted across lines"] = "a: \"one\n  two\n\n  three \\\n  four\"\n",
            ["single-quoted"] = "a: 'it''s #1: [x]'\n",
            ["unicode"] = "ключ: значение\n名: 値 😀\n",
            ["non-breaking space"] = "a:\u00A0b\nc: d\u00A0\n",
            ["next line character"] = "a: b\u0085c: d\n",

            // Nesting: the guard allows 64 containers and the parser now has a limit of its own.
            ["nested mappings, 60 in an ignored key"] = ValidManifest + "x: " + Nest("{a: ", "}", 60) + "\n",
            ["nested sequences, 63 in an ignored key"] = ValidManifest + "x: " + Nest("[", "]", 63) + "\n",
            ["nested sequences, 64 in an ignored key"] = ValidManifest + "x: " + Nest("[", "]", 64) + "\n",
            ["nested sequences, 64"] = Nest("[", "]", 64),
            ["nested sequences, 65"] = Nest("[", "]", 65),
            ["nested mappings, 64"] = Nest("{a: ", "}", 64),
            ["nested mappings, 65"] = Nest("{a: ", "}", 65),
            ["nested sequences, 120"] = Nest("[", "]", 120),
        };

        foreach (var value in new[] { "", "~", "null", "NULL", "3", "\"3\"", "'3'", "+3", "-1", "0", "007", "0x10", "0o7",
                     "0b11", "1_000", "1,000", "3.0", "3.5", "1e1", ".inf", ".nan", "2147483647", "2147483648",
                     "true", "2026-12-23", "1:30", "[3]", "{a: 3}", "three" })
            cases[$"int {value}"] = With(ValidPolicy, "extensions: 3", "extensions: " + value);

        foreach (var value in new[] { "", "~", "null", "true", "True", "TRUE", "tRuE", "false", "False", "yes", "Yes", "no", "on",
                     "off", "y", "n", "1", "0", "\"true\"", "maybe", "[true]" })
            cases[$"bool {value}"] = With(ValidPolicy, "enforceWritableAllowlist: true", "enforceWritableAllowlist: " + value);

        foreach (var value in new[] { "", "~", "null", "Null", "\"null\"", "\"\"", "''", "true", "yes", "1.0", "1.10", "0.4.1", "012",
                     "0x1F", "1_0", "1e3", "2026-12-23", "2026-12-23T04:05:06Z", "2026-12-23 04:05:06 +02:00", "12:30:45",
                     "a  b", "\" a \"", "\\\\srv\\x", "[a]", "{a: b}", "-", "- a", "@a", "`a`", "%a", "a: b", "=" })
        {
            cases[$"string {value}"] = With(ValidManifest, "version: 0.4.1", "version: " + value);
            cases[$"nullable string {value}"] = With(ValidManifest, "id: llama3", "id: " + value);
        }

        foreach (var value in new[] { "", "~", "[]", "[~]", "[brick, ~]", "brick", "{a: b}", "[[brick]]", "[1, true, 2026-12-23]" })
        {
            cases[$"manifest list {value}"] = With(ValidManifest, "tools: [repo.fs.read, model.infer]", "tools: " + value);
        }

        foreach (var value in new[] { "[]", "[~]", "[brick, ~]", "brick", "{a: b}", "[[brick]]", "[1, true, 2026-12-23]" })
            cases[$"policy list {value}"] = With(ValidPolicy, "mayAdd: [brick]", "mayAdd: " + value);

        foreach (var value in new[] { "", "~", "{}", "[]", "text" })
        {
            cases[$"policy mapping {value}"] = With(ValidPolicy, "  budget:\n    extensions: 3\n    window: 24h", "  budget: " + value);
            cases[$"manifest mapping {value}"] = With(ValidManifest, "    model:\n      provider: ollama\n      id: llama3", "    model: " + value);
            cases[$"clearances {value}"] = ValidPolicy + "clearances: " + value + "\n";
            cases[$"clearance agents {value}"] = ValidPolicy + "clearances:\n  agents: " + value + "\n";
        }

        // The scanner reads in 1024-character blocks; end the document on and around a boundary.
        foreach (var length in new[] { 1023, 1024, 1025, 2047, 2048, 2049, 4096 })
        {
            cases[$"policy of {length} characters"] = ValidPolicy + "#" + new string('x', length - ValidPolicy.Length - 1);
            cases[$"manifest of {length} characters"] = ValidManifest + "x: " + new string('y', length - ValidManifest.Length - 3);
        }

        // Real files, frozen as of the update: later edits to the originals must not move the baseline.
        foreach (var path in Directory.GetFiles(Fixture(""), "*.txt").Order(StringComparer.Ordinal))
            cases["file " + Path.GetFileName(path)] = File.ReadAllText(path).ReplaceLineEndings("\n");
        cases.Keys.Count(k => k.StartsWith("file ", StringComparison.Ordinal)).Should().Be(6);
        return cases;
    }

    private static (string Manifest, string Policy) Scaffold()
    {
        ProjectScaffold.TryScaffold("demo", out var manifest, out var policy, out var reason).Should().BeTrue(reason);
        return (manifest!.ReplaceLineEndings("\n"), policy!.ReplaceLineEndings("\n"));
    }

    private static string Nest(string open, string close, int depth) =>
        string.Concat(Enumerable.Repeat(open, depth)) + "0" + string.Concat(Enumerable.Repeat(close, depth));
}

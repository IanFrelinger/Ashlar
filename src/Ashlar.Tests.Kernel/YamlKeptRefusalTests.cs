using Ashlar.Manifest;
using FluentAssertions;
using Xunit;

namespace Ashlar.Tests.Kernel;

/// <summary>
/// Documents YamlDotNet 13.7.1 refused and 18.1.2 would read. The loaders must go on refusing them: a
/// parser update must not make a refused policy valid. The accepted cases are the nearest spellings
/// 13.7.1 did accept, so the check cannot grow into refusing those.
/// </summary>
public sealed class YamlKeptRefusalTests
{
    private const string Head = "apiVersion: ashlar/v1\nkind: Policy\nsandbox:\n  root: ";
    private const string Tail = "selfExtend:\n  budget:\n    extensions: 3\n    window: 24h\nnever:\n  - modify_gate\n  - widen_sandbox\n  - access_signing_keys\n  - truncate_ledger\n  - grant_capability\n";
    private const string Manifest = "apiVersion: ashlar/v1\nkind: Application\nmetadata:\n  name: demo\n";

    public static TheoryData<string> RefusedKeys => new()
    {
        "{? null : Secret}", "{? ~ : Secret}", "{? NULL : Secret}", "{? Null : Secret}", "{? !!str null : Secret}",
        "{a: Secret, ? null : Secret}", "{? null : Secret, a: Secret}", "{null}", "{a: Secret, ~}",
        "{a: \"Secret\", : }", "\n    ? null\n", "\n    ? null\n    ? a\n    : Secret\n",
        // 13.7.1 did load this one, only because the '{' starts its line. It is refused everywhere.
        "\n    {? null : Secret}",
    };

    [Theory]
    [MemberData(nameof(RefusedKeys))]
    public void A_null_key_that_no_colon_marks_is_refused_by_both_loaders(string agents)
    {
        Refused(Policy("/srv/app\n") + "clearances:\n  agents: " + agents + "\n", "policy", "a mapping key is empty or null");
        Refused(Manifest + "x: " + agents.Replace("\n    ", "\n  ", StringComparison.Ordinal) + "\n", "manifest", "a mapping key is empty or null");
    }

    [Theory]
    [InlineData("{null: Secret}", "null")]
    [InlineData("{null : Secret}", "null")]
    [InlineData("{~: Secret}", "~")]
    [InlineData("{a: \"Secret\", null: Secret}", "null")]
    [InlineData("{? \"null\" : Secret}", "null")]
    [InlineData("{null # who\n      : Secret}", "null")]
    [InlineData("{&-x null: Secret}", "null")]
    [InlineData("{? nullable : Secret}", "nullable")]
    [InlineData("\n    null: Secret", "null")]
    [InlineData("\n    ? null\n    : Secret", "null")]
    [InlineData("\n    ? null # who\n\n    : Secret", "null")]
    public void A_null_key_that_loaded_before_still_loads(string agents, string name)
    {
        PolicyLoader.TryLoad(Policy("/srv/app\n") + "clearances:\n  agents: " + agents + "\n", out var policy, out var reason)
            .Should().BeTrue(reason);
        policy!.Clearances.Agents.Should().ContainKey(name).WhoseValue.Should().Be("Secret");
    }

    [Theory]
    [InlineData("|-\n    \n    /srv/app\n")]
    [InlineData("|\n    \n    /srv/app\n")]
    [InlineData("|-\n  \n    /srv/app\n")]
    [InlineData("|- # the root\n    \n    /srv/app\n")]
    [InlineData("|-\n    \n\n    /srv/app\n")]
    [InlineData("!!str |-\n    \n    /srv/app\n")]
    [InlineData("|1-\n      \n   /srv/app\n")]
    public void A_literal_that_starts_with_an_indented_blank_line_is_refused(string root)
    {
        Refused(Policy(root), "policy", "a block scalar must not start with a blank line that is indented");
        Refused(Policy(root).ReplaceLineEndings("\r\n"), "policy", "a block scalar must not start with a blank line that is indented");
        Refused(Manifest + "  version: " + root, "manifest", "a block scalar must not start with a blank line that is indented");
    }

    // An empty default clearance is allowed, so this one would make the whole policy valid.
    [Theory]
    [InlineData("|-\n    \n")]
    [InlineData(">-\n    \n")]
    public void A_block_scalar_of_indented_blank_lines_only_is_refused(string value) =>
        Refused(Policy("/srv/app\n") + "clearances:\n  default: " + value, "policy", "a block scalar must not start with a blank line that is indented");

    [Theory]
    [InlineData("|-\n    /srv/app\n", "/srv/app")]
    [InlineData("|-\n\n    /srv/app\n", "\n/srv/app")]
    [InlineData("|-\n \n    /srv/app\n", "\n/srv/app")]
    [InlineData("|2-\n    \n    /srv/app\n", "\n/srv/app")]
    [InlineData("|-\n    /srv\n    \n    /app\n", "/srv\n\n/app")]
    [InlineData(">-\n    \n    /srv/app\n", "\n/srv/app")]
    public void A_block_scalar_that_loaded_before_still_loads(string root, string value)
    {
        PolicyLoader.TryLoad(Policy(root), out var policy, out var reason).Should().BeTrue(reason);
        policy!.Sandbox.Root.Should().Be(value);
    }

    // The textual anchor rule looks for a letter, digit or '_' after the '&', so these get past it.
    [Theory]
    [InlineData("{a: &-x Secret}")]
    [InlineData("{a: !!str &-x Secret}")]
    [InlineData("{a: &-x \"Secret\"}")]
    [InlineData("{b: Secret, a: &-x Secret }")]
    [InlineData("\n    {a: &-x\n      Secret}")]
    public void An_anchored_last_value_of_a_flow_mapping_is_refused(string agents)
    {
        Refused(Policy("/srv/app\n") + "clearances:\n  agents: " + agents + "\n", "policy", "an anchor is not permitted here");
        Refused(Manifest + "x: " + agents + "\n", "manifest", "an anchor is not permitted here");
    }

    [Theory]
    [InlineData("\n    a: &-x Secret")]
    [InlineData("{&-x a: Secret}")]
    public void An_anchor_that_loaded_before_still_loads(string agents)
    {
        PolicyLoader.TryLoad(Policy("/srv/app\n") + "clearances:\n  agents: " + agents + "\n", out var policy, out var reason)
            .Should().BeTrue(reason);
        policy!.Clearances.Agents.Should().ContainKey("a").WhoseValue.Should().Be("Secret");
    }

    // The parser throws an InvalidOperationException here, which used to escape TryLoad.
    [Theory]
    [InlineData("{a:\nSecret}")]
    [InlineData("[a,\nb]")]
    public void Flow_text_left_of_its_block_is_a_refusal_and_not_an_exception(string agents)
    {
        const string why = "text inside brackets is not indented far enough";
        PolicyLoader.TryLoad(Policy("/srv/app\n") + "clearances:\n  agents: " + agents + "\n", out _, out var reason).Should().BeFalse();
        reason.Should().Be("REJECTED: policy could not be parsed: " + why + ".");
        ManifestLoader.TryLoad(Manifest + "x:\n  y: " + agents + "\n", out _, out reason).Should().BeFalse();
        reason.Should().Be("REJECTED: manifest could not be parsed: " + why + ".");
    }

    private static string Policy(string root) => Head + root + Tail;

    private static void Refused(string yaml, string document, string why)
    {
        string reason;
        var loaded = document == "policy"
            ? PolicyLoader.TryLoad(yaml, out _, out reason)
            : ManifestLoader.TryLoad(yaml, out _, out reason);
        loaded.Should().BeFalse(yaml);
        reason.Should().StartWith($"REJECTED: {document} could not be parsed: (Line: ").And.Contain(why);
    }
}

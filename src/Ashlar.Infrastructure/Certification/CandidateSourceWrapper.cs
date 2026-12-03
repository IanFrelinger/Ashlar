using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ashlar.Infrastructure.Certification;

/// <summary>
/// The single wrap applied to candidate brick source before any certification-path compile.
///
/// Extracted from <see cref="BrickMutationEngine"/> so the analyzer gate and the mutation
/// engine compile byte-identical candidate text (spec A1.2: analyzer and compiler must see the
/// same bytes). The wrap prepends the global usings generated bricks rely on and injects the
/// deterministic <c>CertAuditContext</c> the witness runner drives mutants with.
/// </summary>
internal static class CandidateSourceWrapper
{
    private const string SystemUsings = """
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DomainBrick = Ashlar.Core.Domain.Bricks.Brick;

""";

    private const string AuditContext = """

internal sealed class CertAuditContext : Ashlar.Core.Domain.Execution.IExecutionContext
{
    public string AgentId => "cert-gate";
    public string BehaviorId => "cert-gate";
    public bool IsAirGapped => true;
    public bool AuditMode => true;
    public string Provider => "deterministic";
    public IReadOnlyDictionary<string, object> Variables { get; } = new Dictionary<string, object>();
}

""";

    /// <summary>Line count the usings preamble shifts every candidate line by.</summary>
    public static int PreambleLineCount { get; } = CountLines(SystemUsings);

    /// <summary>Line count the audit-context insertion additionally shifts post-namespace-brace lines by.</summary>
    public static int AuditContextLineCount { get; } = CountLines(AuditContext);

    private const string DomainBrickAlias = "using DomainBrick = Ashlar.Core.Domain.Bricks.Brick;";

    private static CompilationUnitSyntax Parse(string sourceCode) =>
        SyntaxFactory.ParseCompilationUnit(sourceCode);

    private static BaseNamespaceDeclarationSyntax? FirstNamespace(CompilationUnitSyntax root) =>
        root.Members.OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault();

    /// <summary>Wraps candidate source exactly as every certification-path compile does.</summary>
    public static string Wrap(string sourceCode)
    {
        var root = Parse(sourceCode);
        // Existing bricks may be self-contained. Suppress only the identical top-level
        // alias in the generated preamble, not any candidate text. Preserve its newlines
        // so every candidate coordinate is unchanged. Conflicting aliases still fail.
        var alreadyImportsAlias = root.Usings.Any(u =>
            u.Alias?.Name.Identifier.ValueText == "DomainBrick" &&
            u.Name?.ToString() == "Ashlar.Core.Domain.Bricks.Brick" &&
            u.GlobalKeyword.RawKind == 0);
        var preamble = alreadyImportsAlias
            ? SystemUsings.Replace(DomainBrickAlias, string.Empty, StringComparison.Ordinal)
            : SystemUsings;

        return FirstNamespace(root) switch
        {
            NamespaceDeclarationSyntax n when !n.OpenBraceToken.IsMissing =>
                preamble + sourceCode.Insert(n.OpenBraceToken.Span.End, AuditContext),
            FileScopedNamespaceDeclarationSyntax n when !n.SemicolonToken.IsMissing =>
                preamble + sourceCode + AuditContext,
            _ => preamble + sourceCode
        };
    }

    /// <summary>Maps a wrapped diagnostic line back to the original candidate.</summary>
    public static int MapToCandidateLine(string sourceCode, int wrappedLine)
    {
        var afterPreamble = wrappedLine - PreambleLineCount;
        if (afterPreamble <= 0)
            return 0;

        var ns = FirstNamespace(Parse(sourceCode));
        if (ns is FileScopedNamespaceDeclarationSyntax)
            return afterPreamble <= CountLines(sourceCode) + (sourceCode.EndsWith('\n') ? 0 : 1)
                ? afterPreamble : 0;
        if (ns is not NamespaceDeclarationSyntax block || block.OpenBraceToken.IsMissing)
            return afterPreamble;

        var braceLine = CountLines(sourceCode.Substring(0, block.OpenBraceToken.Span.End));
        if (afterPreamble <= braceLine)
            return afterPreamble;

        var pastAudit = afterPreamble - AuditContextLineCount;
        return pastAudit <= braceLine ? 0 : pastAudit;
    }

    private static int CountLines(string text)
    {
        var count = 0;
        foreach (var c in text)
        {
            if (c == '\n')
                count++;
        }

        return count;
    }
}

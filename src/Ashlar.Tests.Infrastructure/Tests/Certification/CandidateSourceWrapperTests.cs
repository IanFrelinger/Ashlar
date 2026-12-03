using Ashlar.Infrastructure.Certification;
using Xunit;

namespace Ashlar.Tests.Infrastructure.Tests.Certification;

public sealed class CandidateSourceWrapperTests
{
    private const string Alias = "using DomainBrick = Ashlar.Core.Domain.Bricks.Brick;";
    private const string Brick = """
public sealed class SampleBrick : DomainBrick
{
    public SampleBrick() => Id = "sample";
    public override Task<Ashlar.Core.Domain.Execution.BrickOutput> ExecuteAsync(
        Ashlar.Core.Domain.Execution.BrickInput input,
        Ashlar.Core.Domain.Bricks.ImplementationType implementation,
        Ashlar.Core.Domain.Execution.IExecutionContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new Ashlar.Core.Domain.Execution.BrickOutput());
}
""";

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void CandidateCompilesAndKeepsAuditContextAtNamespaceScope(bool fileScoped, bool declaresAlias)
    {
        var source = Source(fileScoped, declaresAlias);
        var emitted = GateEmittedArtifactCompiler.Compile(source, BrickCertificationProjectLoader.DefaultCompilationReferences());

        Assert.Equal("WrapperFixture.SampleBrick", emitted.BrickTypeName);
        var root = Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ParseCompilationUnit(CandidateSourceWrapper.Wrap(source));
        var ns = Assert.IsAssignableFrom<Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax>(Assert.Single(root.Members));
        Assert.Contains(ns.Members, m => m is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax c
            && c.Identifier.ValueText == "CertAuditContext");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MapsCandidateAndInjectedLines(bool fileScoped)
    {
        var source = Source(fileScoped, true);
        var wrapped = CandidateSourceWrapper.Wrap(source);
        Assert.Equal(LineOf(source, "public SampleBrick()"),
            CandidateSourceWrapper.MapToCandidateLine(source, LineOf(wrapped, "public SampleBrick()")));
        Assert.Equal(0,
            CandidateSourceWrapper.MapToCandidateLine(source, LineOf(wrapped, "internal sealed class CertAuditContext")));
    }

    [Fact]
    public void ConflictingAliasIsNotSilentlyReplaced()
    {
        var source = Source(true, true).Replace(Alias, "using DomainBrick = System.Object;", StringComparison.Ordinal);
        var failure = Assert.Throws<InvalidOperationException>(() =>
            GateEmittedArtifactCompiler.Compile(source, BrickCertificationProjectLoader.DefaultCompilationReferences()));
        Assert.Contains("using alias 'DomainBrick' appeared previously", failure.Message, StringComparison.Ordinal);
    }

    private static string Source(bool fileScoped, bool declaresAlias) =>
        (declaresAlias ? Alias + "\n" : "") + (fileScoped
            ? "namespace WrapperFixture;\n" + Brick
            : "namespace WrapperFixture\n{\n" + Brick + "\n}");

    private static int LineOf(string text, string landmark) =>
        Array.FindIndex(text.Split('\n'), line => line.Contains(landmark, StringComparison.Ordinal)) + 1;
}

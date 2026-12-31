using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace CSVM.Tests;

/// <summary>What <see cref="SourceReferenceScan"/> reads out of a file: each spelling a constant of
/// another namespace can have, and the names that are none.</summary>
[Trait("Tier", "Quick")]
public sealed class SourceReferenceScanTests
{
    private const string Upper = """
        namespace CSVM.Upper.Deck;

        public static class Limits
        {
            public const int Most = 4;

            public static class Inner
            {
                public const int Least = 1;
            }
        }

        public sealed class Box<T>
        {
            public const int Size = 2;
        }
        """;

    [Theory]
    [InlineData("", "Upper.Deck.Limits.Most")]
    [InlineData("", "CSVM.Upper.Deck.Limits.Most")]
    [InlineData("", "global::CSVM.Upper.Deck.Limits.Most")]
    [InlineData("using CSVM.Upper.Deck;", "Limits.Most")]
    [InlineData("using CSVM.Upper.Deck;", "Limits.Inner.Least")]
    [InlineData("using CSVM.Upper.Deck;", "2 + Limits.Most.CompareTo(3)")]
    [InlineData("using Cap = CSVM.Upper.Deck.Limits;", "Cap.Most")]
    public void AConstantIsReadInEverySpelling(string directive, string value) =>
        Assert.Equal(new[] { "CSVM.Lower.Reader -> CSVM.Upper.Deck.Limits @ Lower.cs:8" }, Scan(directive, value));

    [Fact]
    public void AConstantOfAGenericTypeIsRead() =>
        Assert.Equal(new[] { "CSVM.Lower.Reader -> CSVM.Upper.Deck.Box @ Lower.cs:8" }, Scan("using CSVM.Upper.Deck;", "Box<string>.Size"));

    [Theory]
    [InlineData("", "Limits.Most")]
    [InlineData("using CSVM.Upper.Deck;", "0; // Limits.Most")]
    [InlineData("using CSVM.Upper.Deck;", "new Reader().Limits.Most")]
    [InlineData("using CSVM.Upper.Deck;", "Own.Limits.Most")]
    public void ANameThatStandsForSomethingElseIsNotRead(string directive, string value) =>
        Assert.Empty(Scan(directive, value));

    [Fact]
    public void ATypeOfTheReadersNamespaceWinsOverAUsing()
    {
        const string Own = "namespace CSVM.Lower;\n\ninternal static class Limits\n{\n    public const int Most = 1;\n}\n";
        Assert.Equal(new[] { "CSVM.Lower.Reader -> CSVM.Lower.Limits @ Lower.cs:8" }, Scan("using CSVM.Upper.Deck;", "Limits.Most", ("Own.cs", Own)));
    }

    [Fact]
    public void ABlockNamespaceIsReadLikeAFileScopedOne()
    {
        const string Block = "namespace CSVM.Lower\n{\n    public static class Old\n    {\n        public const int A = Upper.Deck.Limits.Most;\n    }\n}\n";
        Assert.Contains("CSVM.Lower.Old -> CSVM.Upper.Deck.Limits @ Old.cs:5", Scan(string.Empty, "0", ("Old.cs", Block)));
    }

    [Fact]
    public void AUsingStaticIsListedWithItsPlace()
    {
        var found = SourceReferenceScan.StaticUsings(new[] { ("Lower.cs", Lower("using static CSVM.Upper.Deck.Limits;", "Most")) });
        Assert.Equal(new[] { ("CSVM.Lower", "CSVM.Upper.Deck.Limits", "Lower.cs:2") }, found);
    }

    [Fact]
    public void AFolderWithoutSourceThrows()
    {
        string empty = Directory.CreateTempSubdirectory("csvm-source-scan-").FullName;
        try
        {
            Assert.Throws<InvalidOperationException>(() => SourceReferenceScan.Read(empty));
        }
        finally
        {
            Directory.Delete(empty);
        }
    }

    private static string Lower(string directive, string value) =>
        $"using System;\n{directive}\n\nnamespace CSVM.Lower;\n\npublic sealed class Reader\n{{\n    private static readonly int Value = {value};\n}}\n";

    private static List<string> Scan(string directive, string value, params (string Path, string Text)[] more) =>
        SourceReferenceScan.References(more.Prepend(("Lower.cs", Lower(directive, value))).Prepend(("Upper.cs", Upper)).ToList())
            .Select(r => $"{r.From} -> {r.To} @ {r.Place}")
            .ToList();
}

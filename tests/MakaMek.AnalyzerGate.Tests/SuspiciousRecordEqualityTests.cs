using AnalyzerGate;
using Shouldly;

namespace Sanet.MakaMek.AnalyzerGate.Tests;

public class SuspiciousRecordEqualityTests
{
    [Fact]
    public void FindsCollectionMembersOfRecordType()
    {
        const string source = """
            public record BattleMapData
            {
                public string Biome { get; init; } = "makamek.biomes.grasslands";
                public required List<HexData> HexData { get; init; }
                public List<HexData>? JoinColumn { get; init; }
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => finding.Member).ShouldBe(["HexData", "JoinColumn"]);
        findings.Select(finding => finding.Type).ShouldBe(["List<HexData>", "List<HexData>?"]);
        findings.ShouldAllBe(finding => finding.Record == "BattleMapData");
        findings.ShouldAllBe(finding => finding.Line > 0);
    }

    [Fact]
    public void FindsSuspiciousPrimaryConstructorParameters()
    {
        const string source = """
            public sealed record Payload<T>(
                IReadOnlyList<string> Names,
                Dictionary<string, int> Scores,
                T Value)
            {
                public string Label => Name;
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => finding.Member).ShouldBe(["Names", "Scores"]);
        findings.ShouldAllBe(finding => finding.Record == "Payload");
        findings.ShouldAllBe(finding => !finding.Type.Contains("Value"));
    }

    [Theory]
    [InlineData("public record Example(byte[] Data);", "Data", "byte[]")]
    [InlineData("public record struct Example(List<int> Items);", "Items", "List<int>")]
    [InlineData("public sealed record Example<T>(HashSet<T> Items);", "Items", "HashSet<T>")]
    [InlineData("public record Example\n{\n    private readonly int[] _values = [];\n}", "_values", "int[]")]
    public void FindsArraysAndCollectionsInPrimaryConstructorOrBody(
        string source,
        string expectedMember,
        string expectedType)
    {
        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.ShouldHaveSingleItem().Member.ShouldBe(expectedMember);
        findings.ShouldHaveSingleItem().Type.ShouldBe(expectedType);
    }

    [Fact]
    public void FindsCollectionMemberDeclaredOnRecordDeclarationLine()
    {
        const string source = """
            public record Example { public List<int> Items { get; init; } = []; }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.ShouldHaveSingleItem().Member.ShouldBe("Items");
    }

    [Fact]
    public void FindsCollectionParameterAfterDefaultComparisonExpression()
    {
        const string source = """
            public record Example(bool Flag = 1 < 2, List<int>? Items = null);
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.ShouldHaveSingleItem().Member.ShouldBe("Items");
    }

    [Fact]
    public void IgnoresComputedAndStaticMembers()
    {
        const string source = """
            public record Example
            {
                private static readonly List<int> Cache = [];
                public static List<int> StaticProperty { get; init; } = [];
                public IReadOnlyDictionary<string, int> Map => new Dictionary<string, int>();
                public const string Label = "value";
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void IgnoresBlockBodiedComputedPropertiesButReportsBackedOnes()
    {
        const string source = """
            public record Example
            {
                public List<int> Computed { get { return []; } }
                public List<int> NextLineComputed
                {
                    get
                    {
                        return [];
                    }
                }
                public List<int> ExprAccessor { get => []; }
                public List<int> Auto { get; init; }
                public List<int> WithField { get { return field; } }
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => finding.Member).ShouldBe(["Auto", "WithField"]);
    }

    [Fact]
    public void AcceptsGlobalQualifiedMemberType()
    {
        const string source = """
            public record Example
            {
                public global::System.Collections.Generic.List<int> Items { get; init; }
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldHaveSingleItem().Member.ShouldBe("Items");
    }

    [Fact]
    public void EnumeratesEveryDirectMemberOnSameLine()
    {
        const string source = """
            public record Example { public int First { get; init; } public List<int> Items { get; init; } }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldHaveSingleItem().Member.ShouldBe("Items");
    }

    [Fact]
    public void IgnoresInactiveEqualityAndMemberDeclarations()
    {
        const string source = """
            public partial record Example(List<int> Items);

            #if false
            public partial record Example
            {
                public virtual bool Equals(Example? other) => true;
                public override int GetHashCode() => 0;
            }
            #endif

            public record Active
            {
            #if false
                public List<int> Hidden { get; init; }
            #endif
                public List<int> Visible { get; init; }
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => (finding.Record, finding.Member))
            .ShouldBe([("Example", "Items"), ("Active", "Visible")]);
    }

    [Fact]
    public void IgnoresMultilineTypedEqualsSignature()
    {
        const string source = """
            public record Example(List<int> Items)
            {
                public virtual bool Equals(
                    Example? other) =>
                    other is not null && Items.SequenceEqual(other.Items);

                public override int GetHashCode() => 0;
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void KeepsNestedAndGenericRecordsWithSameNameSeparate()
    {
        const string source = """
            namespace Sample;

            public class First
            {
                public record Payload(List<int> Items);
            }

            public class Second
            {
                public record Payload(List<int> Items)
                {
                    public virtual bool Equals(Payload? other) => other is not null;
                    public override int GetHashCode() => 0;
                }
            }

            public record Pair(List<int> Items);
            public record Pair<T>(List<int> Items)
            {
                public virtual bool Equals(Pair<T>? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => finding.Member).ShouldBe(["Items", "Items"]);
    }

    [Fact]
    public void KeepsRecordIdentitiesScopedToTheirProject()
    {
        const string withoutEquality = """
            namespace Sample;
            public partial record Example(List<int> Items);
            """;
        const string withEquality = """
            namespace Sample;
            public partial record Example
            {
                public virtual bool Equals(Example? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;

        Program.FindSuspiciousRecordMembersInSources(
                [withoutEquality, withEquality], [0, 1])
            .Select(finding => finding.Member)
            .ShouldBe(["Items"]);
        Program.FindSuspiciousRecordMembersInSources(
                [withoutEquality, withEquality], [0, 0])
            .ShouldBeEmpty();
    }

    [Fact]
    public void ReportsUnchangedPartialMembersWhenEqualityIsRemoved()
    {
        const string memberSource = """
            namespace Sample;
            public partial record Example(List<int> Items);
            """;
        const string equalitySource = """
            namespace Sample;
            public partial record Example
            {
                public virtual bool Equals(Example? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;
        const string withoutEquality = """
            namespace Sample;
            public partial record Example;
            """;

        var findings = Program.FindSuspiciousRecordMembersInChanges(
            [memberSource, withoutEquality],
            [0, 0],
            [equalitySource],
            [0],
            new HashSet<int> { 1 });

        findings.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            finding => finding.FileIndex.ShouldBe(0),
            finding => finding.Member.ShouldBe("Items"));
    }

    [Fact]
    public void ReportsUnchangedPartialMembersWhenEqualityFileIsDeleted()
    {
        const string memberSource = """
            namespace Sample;
            public partial record Example(List<int> Items);
            """;
        const string equalitySource = """
            namespace Sample;
            public partial record Example
            {
                public virtual bool Equals(Example? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;

        var findings = Program.FindSuspiciousRecordMembersInChanges(
            [memberSource],
            [0],
            [equalitySource],
            [0],
            new HashSet<int>());

        findings.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            finding => finding.FileIndex.ShouldBe(0),
            finding => finding.Member.ShouldBe("Items"));
    }

    [Fact]
    public void DoesNotReportUnchangedMembersWhileEqualityRemains()
    {
        const string memberSource = """
            namespace Sample;
            public partial record Example(List<int> Items);
            """;
        const string equalitySource = """
            namespace Sample;
            public partial record Example
            {
                public virtual bool Equals(Example? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;

        Program.FindSuspiciousRecordMembersInChanges(
                [memberSource, equalitySource],
                [0, 0],
                [equalitySource],
                [0],
                new HashSet<int> { 1 })
            .ShouldBeEmpty();
    }

    [Fact]
    public void IgnoresStructurallyComparableAndScalarMembers()
    {
        const string source = """
            public record Safe(
                string Name,
                int Count,
                HexCoordinateData Coordinates,
                HexPosition Position,
                Guid Id,
                TerrainData? Terrain)
            {
                public string Text { get; init; } = "List<int>";
                public int? Optional { get; init; }
                public HexCoordinateData Origin { get; init; } = new(1, 1);
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void IgnoresArraysAndCollectionsOutsideRecordMembers()
    {
        const string source = """
            public class NotARecord
            {
                public List<int> Values { get; init; } = [];
            }

            public record Methods(
                string Name)
            {
                public List<int> Values { get; init; } = [];

                public List<int> GetValues()
                {
                    var local = new List<int>();
                    return local;
                }
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.ShouldHaveSingleItem().Member.ShouldBe("Values");
    }

    [Fact]
    public void IgnoresRecordWithExplicitEquality()
    {
        const string source = """
            public record Custom(List<int> Items)
            {
                public virtual bool Equals(Custom? other) =>
                    other is not null && Items.SequenceEqual(other.Items);

                public override int GetHashCode() => 0;
            }

            public record WithOperator(List<int> Items)
            {
                public static bool operator ==(WithOperator? left, WithOperator? right) =>
                    ReferenceEquals(left, right);
                public static bool operator !=(WithOperator? left, WithOperator? right) =>
                    !(left == right);
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void DoesNotExemptUnrelatedEqualsOverloadOrNestedEquals()
    {
        const string source = """
            public record WrongParameter(List<int> Items)
            {
                public bool Equals(int value) => false;
            }

            public record NestedOwner(List<int> Items)
            {
                private sealed class Nested
                {
                    public bool Equals(NestedOwner? other) => false;
                }
            }
            """;

        var findings = Program.FindSuspiciousRecordMembers(source);

        findings.Select(finding => finding.Member).ShouldBe(["Items", "Items"]);
    }

    [Fact]
    public void ResolvesExplicitEqualityInAnotherPartialDeclarationSource()
    {
        const string declaration = """
            public partial record Example(List<int> Items);
            """;
        const string equality = """
            public partial record Example
            {
                public virtual bool Equals(Example? other) =>
                    other is not null && Items.SequenceEqual(other.Items);

                public override int GetHashCode() => 0;
            }
            """;

        Program.FindSuspiciousRecordMembersInSources([declaration, equality]).ShouldBeEmpty();
        Program.FindSuspiciousRecordMembersInSources([declaration, "public partial record Example;"])
            .Select(finding => finding.Member)
            .ShouldBe(["Items"]);
    }

    [Fact]
    public void ResolvesExplicitEqualityInAnotherPartialDeclarationOfSameSource()
    {
        const string source = """
            public partial record Example(List<int> Items);

            public partial record Example
            {
                public virtual bool Equals(Example? other) => other is not null;
                public override int GetHashCode() => 0;
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void IgnoresCommentsAndStringLiterals()
    {
        const string source = """
            // public record Commented(List<int> Items);
            public record Safe
            {
                // public List<int> Commented { get; init; }
                public string Text { get; init; } = "public List<int> NotAProperty { get; init; }";
            }
            """;

        Program.FindSuspiciousRecordMembers(source).ShouldBeEmpty();
    }

    [Fact]
    public void NullOrEmptySource_ReturnsNoFindings()
    {
        Program.FindSuspiciousRecordMembers(null).ShouldBeEmpty();
        Program.FindSuspiciousRecordMembers(string.Empty).ShouldBeEmpty();
    }

    [Fact]
    public void Message_NamesRecordMemberAndType()
    {
        Program.SuspiciousRecordEqualityMessage("BattleMapData", "HexData", "List<HexData>")
            .ShouldBe("Record 'BattleMapData' member 'HexData' uses type 'List<HexData>' with suspicious equality.");
    }
}

using System.Reflection;
using System.Reflection.Emit;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Shouldly;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchModel = ArchUnitNET.Domain.Architecture;

namespace Sanet.MakaMek.Architecture.Tests;

/// <summary>
/// Keeps the Map module at the bottom of the dependency graph and stops the
/// <see cref="Sanet.MakaMek.Map.Models.BattleMap"/> facade from re-acquiring the coupling
/// that was extracted into the pathfinding/LOS collaborators.
/// </summary>
public class MapArchitectureTests
{
    private static readonly ArchModel Architecture = ArchitectureSetup.Architecture;

    private static readonly string[] RemovedBattleMapMembers =
        ["ToData", "ClearMovementCache", "ClearLosCache", "GetAffectedCoordinates", "AddHex"];

    private static readonly string[] CollaboratorTypeNames =
    [
        "HexGrid",
        "MovementPathCache",
        "LineOfSightCache",
        "HexTerrainChangeTracker",
        "HexMovementRules",
        "HexJumpRules",
        "HexPathfinder",
        "JumpPathfinder",
        "HexReachabilityCalculator",
        "LineOfSightCalculator"
    ];

    private static readonly string[] ExpectedMapDataDtos =
    [
        "BattleMapData",
        "HexCoordinateData",
        "HexData",
        "HexPositionData",
        "PathSegmentData",
        "TerrainData"
    ];

    private static readonly IObjectProvider<IType> BotsLayer =
        Types().That().ResideInAssembly(ArchitectureSetup.BotsAssembly).As("Bots");

    private static readonly IObjectProvider<IType> MapGenerators =
        Types().That()
            .ResideInNamespaceMatching("^Sanet\\.MakaMek\\.Map\\.Generators($|\\.)")
            .As("map generators");

    private static readonly IObjectProvider<IType> PresentationHighlightTypes =
        Types().That()
            .ResideInNamespaceMatching("^Sanet\\.MakaMek\\.Presentation\\.Models\\.Highlights($|\\.)")
            .As("presentation highlight types");

    [Fact]
    public void MapDataNamespace_ShouldContainOnlySerializationDtos()
    {
        var mapTypes = ArchitectureSetup.MapAssembly.GetTypes();
        var dataTypes = mapTypes
            .Where(type => !type.IsNested && type.Namespace == "Sanet.MakaMek.Map.Data")
            .Select(type => type.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        dataTypes.ShouldBe(ExpectedMapDataDtos.OrderBy(name => name, StringComparer.Ordinal));

        foreach (var dtoName in ExpectedMapDataDtos)
        {
            var matches = mapTypes
                .Where(type => !type.IsNested && type.Name == dtoName)
                .ToList();
            matches.Count.ShouldBe(1, $"{dtoName} should be declared once in Sanet.MakaMek.Map.Data");
            matches[0].Namespace.ShouldBe("Sanet.MakaMek.Map.Data");
        }
    }

    [Fact]
    public void PlacedMapTypes_ShouldResideInTheirSemanticNamespaces()
    {
        typeof(HexReachabilityData).Namespace.ShouldBe("Sanet.MakaMek.Map.Models");
        typeof(HexRenderData).Namespace.ShouldBe("Sanet.MakaMek.Map.Models");
        typeof(LevelConfiguration).Namespace.ShouldBe("Sanet.MakaMek.Map.Generators");
        typeof(HexRenderConfiguration).Namespace.ShouldBe("Sanet.MakaMek.Presentation");
    }

    [Fact]
    public void Map_ShouldNotContainHighlightTypesOrDependOnPresentationHighlights()
    {
        PresentationHighlightTypes.GetObjects(Architecture).ShouldNotBeEmpty(
            "the guard must match the Presentation-owned highlight types");

        var mapHighlightTypes = Types().That()
            .ResideInAssembly(ArchitectureSetup.MapAssembly)
            .And().ResideInNamespaceMatching("^Sanet\\.MakaMek\\.Map\\.Models\\.Highlights($|\\.)")
            .GetObjects(Architecture);
        mapHighlightTypes.ShouldBeEmpty("highlights are presentation state, not map model state");

        Types().That()
            .ResideInAssembly(ArchitectureSetup.MapAssembly)
            .Should().NotDependOnAny(PresentationHighlightTypes)
            .Because("Map must not depend on Presentation highlight contracts")
            .Check(Architecture);
    }

    [Fact]
    public void Map_ShouldNotDependOnCorePresentationBotsOrAvalonia()
    {
        IArchRule coreOrUi = Types().That()
            .Are(ArchitectureSetup.MapLayer)
            .Should().NotDependOnAny(ArchitectureSetup.CoreLayer)
            .AndShould().NotDependOnAny(ArchitectureSetup.PresentationLayer)
            .AndShould().NotDependOnAny(ArchitectureSetup.UiLayer)
            .Because("Map is a leaf spatial module: it must not reach up into Core, Presentation or any UI assembly");

        IArchRule bots = Types().That()
            .Are(ArchitectureSetup.MapLayer)
            .Should().NotDependOnAny(BotsLayer)
            .Because("Map is a leaf spatial module: it must not depend on the Bots layer");

        coreOrUi.And(bots).Check(Architecture);
    }

    [Fact]
    public void BattleMap_ShouldNotDependOnMapGenerators()
    {
        IObjectProvider<IType> battleMap = Classes().That()
            .ResideInNamespaceMatching("^Sanet\\.MakaMek\\.Map\\.Models$")
            .And().HaveName("BattleMap")
            .As("BattleMap facade");

        // Guard the guard: a renamed/removed type must not make the rule pass vacuously.
        battleMap.GetObjects(Architecture).ShouldNotBeEmpty();

        IArchRule rule = Types().That()
            .Are(battleMap)
            .Should().NotDependOnAny(MapGenerators)
            .Because("BattleMap is a hex-store facade: procedural map generation must stay outside it " +
                     "so the facade keeps its CA1506 coupling budget");

        rule.Check(Architecture);
    }

    [Fact]
    public void IBattleMap_ShouldExposeOnlyTheSlimGameplaySurface()
    {
        var mapInterface = typeof(IBattleMap);

        mapInterface.GetInterfaces().ShouldBe([typeof(IHexMapReader)]);
        mapInterface.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList()
            .ShouldBe(["Biome", "Height", "Width"]);

        var declaredMethods = mapInterface
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .ToList();
        declaredMethods
            .Select(method => method.Name)
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList()
            .ShouldBe(["FindPath", "GetHexes", "GetJumpReachableHexes", "GetLineOfSight", "GetReachableHexes", "IsOnMap"]);
        declaredMethods.Count(method => method.Name == "GetLineOfSight").ShouldBe(2);

        typeof(IHexMapReader)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList()
            .ShouldBe(["GetHex", "GetHexEdges"]);

        foreach (var member in mapInterface.GetMembers())
        {
            RemovedBattleMapMembers.ShouldNotContain(member.Name);
        }
    }

    [Fact]
    public void BattleMap_ShouldHaveOnlyAnInternalConstructorWithInjectedCollaborators()
    {
        typeof(BattleMap).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
        typeof(BattleMap).GetConstructors(BindingFlags.Public | BindingFlags.Static).ShouldBeEmpty();

        var constructors = typeof(BattleMap).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance);
        constructors.Length.ShouldBe(1);
        var constructor = constructors[0];
        constructor.IsAssembly.ShouldBeTrue("BattleMap's constructor must be internal to the factory/testing assembly");

        constructor.GetParameters()
            .Select(parameter => parameter.ParameterType.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList()
            .ShouldBe(
            [
                "HexGrid",
                "HexPathfinder",
                "HexReachabilityCalculator",
                "HexTerrainChangeTracker",
                "JumpPathfinder",
                "LineOfSightCache",
                "LineOfSightCalculator",
                "MovementPathCache"
            ]);

        foreach (var memberName in new[] { "ToData", "ClearMovementCache", "ClearLosCache", "GetAffectedCoordinates" })
        {
            typeof(BattleMap).GetMethod(memberName, BindingFlags.Public | BindingFlags.Instance)
                .ShouldBeNull($"{memberName} must not be a public BattleMap member");
        }
    }

    [Fact]
    public void BattleMap_ShouldNotInstantiateCollaboratorsDirectly()
    {
        var instantiatedTypes = GetNewObjectTypeNames(typeof(BattleMap)).ToList();

        foreach (var collaborator in CollaboratorTypeNames)
        {
            instantiatedTypes.ShouldNotContain(collaborator,
                $"BattleMap must receive {collaborator} through constructor injection");
        }
    }

    private static IEnumerable<string> GetNewObjectTypeNames(Type type)
    {
        const BindingFlags allDeclared = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var methods = type.GetMethods(allDeclared).Cast<MethodBase>().Concat(type.GetConstructors(allDeclared));

        foreach (var method in methods)
        {
            var il = method.GetMethodBody()?.GetILAsByteArray();
            if (il is null) continue;

            var module = method.Module;
            var typeArguments = type.IsGenericType ? type.GetGenericArguments() : null;
            var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;

            foreach (var token in GetNewObjectTokens(il))
            {
                var resolved = module.ResolveMethod(token, typeArguments, methodArguments);
                if (resolved is ConstructorInfo constructor && constructor.DeclaringType is not null)
                {
                    yield return constructor.DeclaringType.Name;
                }
            }
        }
    }

    private static IEnumerable<int> GetNewObjectTokens(byte[] il)
    {
        var offset = 0;
        while (offset < il.Length)
        {
            var first = il[offset++];
            var value = first == 0xfe
                ? (short)(0xfe00 | il[offset++])
                : first;
            var opCode = OpCodesByValue[value];
            var operandSize = GetOperandSize(opCode.OperandType, il, offset);

            if (opCode == OpCodes.Newobj)
            {
                yield return BitConverter.ToInt32(il, offset);
            }

            offset += operandSize;
        }
    }

    private static int GetOperandSize(OperandType operandType, byte[] il, int offset)
    {
        return operandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI or OperandType.InlineBrTarget or OperandType.ShortInlineR or
                OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineType or
                OperandType.InlineTok or OperandType.InlineSig or OperandType.InlineString => 4,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, offset)),
            _ => throw new NotSupportedException($"Unsupported IL operand type {operandType}")
        };
    }

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(opCode => opCode.Value);
}

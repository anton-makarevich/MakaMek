using NSubstitute;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class UnitStateTests
{
    [Fact]
    public void Equals_WhenOtherIsNull_ReturnsFalse()
    {
        var sut = CreateState();

        sut.Equals((UnitState?)null).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenComparedToDifferentType_ReturnsFalse()
    {
        var sut = CreateState();

        sut.Equals("not-a-unit-state").ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenStatesHaveSameValues_ReturnsTrue()
    {
        var unit = SubstituteUnit();
        var position = new HexPosition(new HexCoordinates(2, 3), HexDirection.Top);
        var action = new StateAction("Move", true, () => { });
        var path = CreatePath(1, 1, 1, 2);

        var left = CreateState(
            unitId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
            position: position,
            isDeployed: true,
            selectedUnit: unit,
            selectionKind: UnitSelectionKind.Selected,
            actions: [action],
            isWeaponsPhase: true,
            torsoDirection: HexDirection.Bottom,
            totalMaxArmor: 10,
            totalCurrentArmor: 8,
            totalMaxStructure: 6,
            totalCurrentStructure: 5,
            status: UnitStatus.Active,
            currentHeat: 3,
            movementTaken: path,
            hasDeclaredMovementAttack: true,
            animateMovementDots: true,
            destroyedLocationSignature: 4);
        var right = CreateState(
            unitId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
            position: new HexPosition(new HexCoordinates(2, 3), HexDirection.Top),
            isDeployed: true,
            selectedUnit: unit,
            selectionKind: UnitSelectionKind.Selected,
            actions: [action],
            isWeaponsPhase: true,
            torsoDirection: HexDirection.Bottom,
            totalMaxArmor: 10,
            totalCurrentArmor: 8,
            totalMaxStructure: 6,
            totalCurrentStructure: 5,
            status: UnitStatus.Active,
            currentHeat: 3,
            movementTaken: CreatePath(1, 1, 1, 2),
            hasDeclaredMovementAttack: true,
            animateMovementDots: true,
            destroyedLocationSignature: 4);

        left.Equals(right).ShouldBeTrue();
        left.GetHashCode().ShouldBe(right.GetHashCode());
    }

    [Fact]
    public void Equals_WhenActionsDiffer_ReturnsFalse()
    {
        var action = new StateAction("Move", true, () => { });
        var left = CreateState(actions: [action]);
        var right = CreateState(actions: [new StateAction("Brace", true, () => { })]);

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenActionsHaveSameMetadataWithDifferentDelegates_ReturnsTrue()
    {
        var left = CreateState(actions: [new StateAction("Move", true, () => { }, false, "Reason")]);
        var right = CreateState(actions: [new StateAction("Move", true, () => { }, false, "Reason")]);

        left.Equals(right).ShouldBeTrue();
    }

    [Fact]
    public void Equals_WhenProneOrImmobileDiffers_ReturnsFalse()
    {
        CreateState(isProne: true).Equals(CreateState()).ShouldBeFalse();
        CreateState(isImmobile: true).Equals(CreateState()).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenEventsContainItems_ReturnsFalse()
    {
        var left = CreateState(events: [new UiEvent(UiEventType.ArmorDamage, "CT", 5)]);
        var right = CreateState(events: [new UiEvent(UiEventType.ArmorDamage, "CT", 5)]);

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenMovementPathsDifferByTotalCost_ReturnsFalse()
    {
        var left = CreateState(movementTaken: CreatePath(1, 1, 1, 2, cost: 1));
        var right = CreateState(movementTaken: CreatePath(1, 1, 1, 2, cost: 2));

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenPositionDiffers_ReturnsFalse()
    {
        var left = CreateState(position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
        var right = CreateState(position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Bottom));

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenPositionNullabilityDiffers_ReturnsFalse()
    {
        var left = CreateState(position: null);
        var right = CreateState(position: new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenActionCountsDiffer_ReturnsFalse()
    {
        var left = CreateState(actions: [new StateAction("Move", true, () => { })]);
        var right = CreateState(actions: []);

        left.Equals(right).ShouldBeFalse();
    }

    [Fact]
    public void Equals_WhenMovementPathIsSameReference_ReturnsTrue()
    {
        var path = CreatePath(1, 1, 1, 2);
        var left = CreateState(movementTaken: path);
        var right = CreateState(movementTaken: path);

        left.Equals(right).ShouldBeTrue();
    }

    [Fact]
    public void Equals_WhenOneMovementPathIsNull_ReturnsFalse()
    {
        var left = CreateState(movementTaken: CreatePath(1, 1, 1, 2));
        var right = CreateState(movementTaken: null);

        left.Equals(right).ShouldBeFalse();
    }

    private static UnitState CreateState(
        Guid? unitId = null,
        HexPosition? position = null,
        bool isDeployed = false,
        IUnit? selectedUnit = null,
        UnitSelectionKind selectionKind = UnitSelectionKind.None,
        IReadOnlyList<StateAction>? actions = null,
        bool isWeaponsPhase = false,
        HexDirection? torsoDirection = null,
        int totalMaxArmor = 0,
        int totalCurrentArmor = 0,
        int totalMaxStructure = 0,
        int totalCurrentStructure = 0,
        UnitStatus status = UnitStatus.Active,
        int currentHeat = 0,
        MovementPath? movementTaken = null,
        bool hasDeclaredMovementAttack = false,
        bool animateMovementDots = false,
        int destroyedLocationSignature = 0,
        IReadOnlyCollection<UiEvent>? events = null,
        bool isProne = false,
        bool isImmobile = false)
    {
        return new UnitState
        {
            UnitId = unitId ?? Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Position = position,
            IsDeployed = isDeployed,
            SelectedUnit = selectedUnit,
            SelectionKind = selectionKind,
            Actions = actions ?? [],
            IsWeaponsPhase = isWeaponsPhase,
            TorsoDirection = torsoDirection,
            TotalMaxArmor = totalMaxArmor,
            TotalCurrentArmor = totalCurrentArmor,
            TotalMaxStructure = totalMaxStructure,
            TotalCurrentStructure = totalCurrentStructure,
            Status = status,
            IsProne = isProne,
            IsImmobile = isImmobile,
            CurrentHeat = currentHeat,
            MovementTaken = movementTaken,
            HasDeclaredMovementAttack = hasDeclaredMovementAttack,
            AnimateMovementDots = animateMovementDots,
            DestroyedLocationSignature = destroyedLocationSignature,
            Events = events ?? []
        };
    }

    private static IUnit SubstituteUnit()
    {
        var unit = NSubstitute.Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        return unit;
    }

    private static MovementPath CreatePath(int fromQ, int fromR, int toQ, int toR, int cost = 1)
    {
        return new MovementPath(
            [
                new PathSegment(
                    new HexPosition(new HexCoordinates(fromQ, fromR), HexDirection.Top),
                    new HexPosition(new HexCoordinates(toQ, toR), HexDirection.Top),
                    [new Sanet.MakaMek.Map.Models.MovementCosts.TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = cost }])
            ],
            MovementType.Walk);
    }
}

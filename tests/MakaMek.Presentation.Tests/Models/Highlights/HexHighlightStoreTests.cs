using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Highlights;

public class HexHighlightStoreTests
{
    private static readonly HexCoordinates First = new(1, 1);
    private static readonly HexCoordinates Second = new(2, 1);
    private readonly HexHighlightStore _sut = new();

    [Fact]
    public void Add_ShouldStoreHighlightAndEmitChangedCoordinate()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var highlight = new MovementReachableHighlight(MovementType.Walk);
        var added = _sut.Add(First, highlight);

        added.ShouldBeTrue();
        _sut.Has<MovementReachableHighlight>(First).ShouldBeTrue();
        _sut.Has(First, highlight).ShouldBeTrue();
        _sut.Get(First).ShouldContain(highlight);
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First]);
    }

    [Fact]
    public void Add_SameHighlightTwice_ShouldNotEmitAgain()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);
        var highlight = new MovementReachableHighlight(MovementType.Walk);

        _sut.Add(First, highlight).ShouldBeTrue();
        _sut.Add(First, highlight).ShouldBeFalse();

        _sut.Get(First).Count.ShouldBe(1);
        changes.Count.ShouldBe(1);
    }

    [Fact]
    public void Add_ShouldSupportMultipleSimultaneousTypesAtOneCoordinate()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(First, new AttackReachableHighlight(["PPC"]));
        _sut.Add(First, new LosBlockingHighlight(LineOfSightBlockReason.Elevation));

        _sut.Get(First).Count.ShouldBe(3);
        _sut.Has<MovementReachableHighlight>(First).ShouldBeTrue();
        _sut.Has<AttackReachableHighlight>(First).ShouldBeTrue();
        _sut.Has<LosBlockingHighlight>(First).ShouldBeTrue();
        changes.Count.ShouldBe(3);
    }

    [Fact]
    public void Add_Coordinates_ShouldEmitOneBatchContainingOnlyChangedCoordinates()
    {
        var attack = new AttackReachableHighlight(["PPC"]);
        _sut.Add(Second, attack);
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var changed = _sut.Add([First, Second], attack);

        changed.ShouldBe([First]);
        _sut.Has<AttackReachableHighlight>(First).ShouldBeTrue();
        _sut.Has<AttackReachableHighlight>(Second).ShouldBeTrue();
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First]);
    }

    [Fact]
    public void Add_Dictionary_ShouldApplyPerCoordinateAndEmitChangedCoordinates()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var changed = _sut.Add(new Dictionary<HexCoordinates, IHexHighlightType>
        {
            [First] = new MovementReachableHighlight(MovementType.Walk),
            [Second] = new AttackReachableHighlight(["PPC"])
        });

        changed.ShouldBe([First, Second]);
        _sut.Has<MovementReachableHighlight>(First).ShouldBeTrue();
        _sut.Has<AttackReachableHighlight>(Second).ShouldBeTrue();
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First, Second]);
    }

    [Fact]
    public void HasAll_ShouldReturnTrueOnlyWhenEveryCoordinateHasTheType()
    {
        _sut.Add([First, Second], new MovementReachableHighlight(MovementType.Walk));

        _sut.HasAll<MovementReachableHighlight>([First, Second]).ShouldBeTrue();
        _sut.HasAll<AttackReachableHighlight>([First, Second]).ShouldBeFalse();
        _sut.HasAll<MovementReachableHighlight>([]).ShouldBeTrue();
    }

    [Fact]
    public void RemoveByType_ShouldRemoveOnlyThatTypeAtTheCoordinate()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(First, new AttackReachableHighlight(["PPC"]));
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var removed = _sut.Remove<MovementReachableHighlight>(First);

        removed.ShouldBeTrue();
        _sut.Has<MovementReachableHighlight>(First).ShouldBeFalse();
        _sut.Has<AttackReachableHighlight>(First).ShouldBeTrue();
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First]);
    }

    [Fact]
    public void RemoveByType_WhenASecondTypeExists_ShouldKeepCoordinateHighlighted()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(First, new AttackReachableHighlight(["PPC"]));

        _sut.Remove<MovementReachableHighlight>(First);

        _sut.Get(First).Count.ShouldBe(1);
        _sut.HighlightedCoordinates.ShouldContain(First);
    }

    [Fact]
    public void RemoveByType_WhenTypeIsAbsent_ShouldNotEmitOrChangeHighlights()
    {
        _sut.Add(First, new AttackReachableHighlight(["PPC"]));
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        _sut.Remove<MovementReachableHighlight>(First).ShouldBeFalse();

        _sut.Has<AttackReachableHighlight>(First).ShouldBeTrue();
        changes.ShouldBeEmpty();
    }

    [Fact]
    public void RemoveByType_Coordinates_ShouldEmitOneBatchWithChangedCoordinatesOnly()
    {
        _sut.Add([First, Second], new AttackReachableHighlight(["PPC"]));
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var changed = _sut.Remove<AttackReachableHighlight>([First, new HexCoordinates(9, 9)]);

        changed.ShouldBe([First]);
        _sut.Has<AttackReachableHighlight>(First).ShouldBeFalse();
        _sut.Has<AttackReachableHighlight>(Second).ShouldBeTrue();
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First]);
    }

    [Fact]
    public void Clear_Coordinate_ShouldRemoveAllHighlightsThereOnly()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(First, new AttackReachableHighlight(["PPC"]));
        _sut.Add(Second, new AttackReachableHighlight(["PPC"]));
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var cleared = _sut.Clear(First);

        cleared.ShouldBeTrue();
        _sut.Get(First).ShouldBeEmpty();
        _sut.Get(Second).Count.ShouldBe(1);
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe([First]);
    }

    [Fact]
    public void Clear_Coordinate_WhenEmpty_ShouldNotEmit()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        _sut.Clear(First).ShouldBeFalse();
        changes.ShouldBeEmpty();
    }

    [Fact]
    public void Clear_All_ShouldEmitEveryClearedCoordinateAndEmptyTheStore()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(Second, new AttackReachableHighlight(["PPC"]));
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        var cleared = _sut.Clear();

        cleared.ShouldBe([First, Second], ignoreOrder: true);
        _sut.GetAll().ShouldBeEmpty();
        _sut.HighlightedCoordinates.ShouldBeEmpty();
        changes.Count.ShouldBe(1);
        changes[0].ShouldBe(cleared);
    }

    [Fact]
    public void Clear_All_WhenEmpty_ShouldNotEmit()
    {
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add);

        _sut.Clear().ShouldBeEmpty();
        changes.ShouldBeEmpty();
    }

    [Fact]
    public void Get_ShouldReturnDetachedSnapshot()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        var snapshot = _sut.Get(First);

        _sut.Add(First, new AttackReachableHighlight(["PPC"]));

        snapshot.Count.ShouldBe(1);
        _sut.Get(First).Count.ShouldBe(2);
    }

    [Fact]
    public void GetAll_ShouldReturnSnapshotKeyedByCoordinates()
    {
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk));
        _sut.Add(Second, new AttackReachableHighlight(["PPC"]));

        var all = _sut.GetAll();

        all.Count.ShouldBe(2);
        all[First].ShouldContain(highlight => highlight is MovementReachableHighlight);
        all[Second].ShouldContain(highlight => highlight is AttackReachableHighlight);
    }

    [Fact]
    public void Dispose_ShouldCompleteChangedAndIgnoreFurtherMutations()
    {
        var completed = false;
        var changes = new List<IReadOnlyCollection<HexCoordinates>>();
        using var subscription = _sut.Changed.Subscribe(changes.Add, () => completed = true);

        _sut.Dispose();
        _sut.Add(First, new MovementReachableHighlight(MovementType.Walk)).ShouldBeFalse();
        _sut.Clear().ShouldBeEmpty();

        completed.ShouldBeTrue();
        changes.ShouldBeEmpty();
        _sut.Get(First).ShouldBeEmpty();
    }
}

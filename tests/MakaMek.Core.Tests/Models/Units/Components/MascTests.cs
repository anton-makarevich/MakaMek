using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Components;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Components;

public class MascTests
{
    [Fact]
    public void Constructor_InitializesCorrectly()
    {
        // Arrange & Act
        var sut = new Masc();

        // Assert
        sut.Name.ShouldBe("MASC");
        sut.Size.ShouldBe(1);
        sut.IsDestroyed.ShouldBeFalse();
        sut.IsActive.ShouldBeFalse(); // MASC starts deactivated
        sut.ComponentType.ShouldBe(MakaMekComponent.Masc);
        sut.IsRemovable.ShouldBeTrue();
        sut.ConsecutiveUseTier.ShouldBe(0);
        sut.WasUsedLastTurn.ShouldBeFalse();
        sut.NextActivationTier.ShouldBe(0);
    }

    [Fact]
    public void Constructor_WithComponentDataWithoutState_StartsDeactivated()
    {
        var data = new ComponentData
        {
            Type = MakaMekComponent.Masc,
            Assignments = []
        };

        var sut = new Masc(data);

        sut.IsActive.ShouldBeFalse();
        sut.ConsecutiveUseTier.ShouldBe(0);
        sut.WasUsedLastTurn.ShouldBeFalse();
    }

    [Fact]
    public void Hit_DestroysAndDeactivatesComponent()
    {
        // Arrange
        var sut = new Masc();
        sut.ApplyActivation(0);

        // Act
        sut.Hit();

        // Assert
        sut.IsDestroyed.ShouldBeTrue();
        sut.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void NextActivationTier_AdvancesOnlyAfterConsecutiveUse()
    {
        var sut = new Masc();

        sut.NextActivationTier.ShouldBe(0);

        sut.ApplyActivation(sut.NextActivationTier);
        sut.CompleteTurn();
        sut.WasUsedLastTurn.ShouldBeTrue();
        sut.NextActivationTier.ShouldBe(1);

        sut.ApplyActivation(sut.NextActivationTier);
        sut.CompleteTurn();
        sut.NextActivationTier.ShouldBe(2);
    }

    [Fact]
    public void CompleteTurn_WithoutActivation_CoolsDownOneTierAndClearsConsecutiveUse()
    {
        var sut = new Masc();
        sut.ApplyActivation(0);
        sut.CompleteTurn();
        sut.ApplyActivation(sut.NextActivationTier);
        sut.CompleteTurn();
        sut.ApplyActivation(sut.NextActivationTier);
        sut.CompleteTurn();
        sut.ConsecutiveUseTier.ShouldBe(2);

        sut.CompleteTurn();
        sut.WasUsedLastTurn.ShouldBeFalse();
        sut.ConsecutiveUseTier.ShouldBe(1);
        sut.IsActive.ShouldBeFalse();

        sut.CompleteTurn();
        sut.ConsecutiveUseTier.ShouldBe(0);

        sut.NextActivationTier.ShouldBe(0);
    }

    [Fact]
    public void NextActivationTier_CapsAtAutomaticFailureTier()
    {
        var sut = new Masc();
        for (var i = 0; i < 5; i++)
        {
            sut.ApplyActivation(sut.NextActivationTier);
            sut.IsActive.ShouldBeTrue();
            sut.CompleteTurn();
        }

        sut.ConsecutiveUseTier.ShouldBe(Masc.MaxConsecutiveUseTier);
        sut.NextActivationTier.ShouldBe(Masc.MaxConsecutiveUseTier);
    }

    [Fact]
    public void ToData_PreservesTierAndUsedState()
    {
        var sut = new Masc();
        sut.ApplyActivation(2);
        sut.CompleteTurn();

        var restored = new Masc(sut.ToData());

        restored.ConsecutiveUseTier.ShouldBe(2);
        restored.WasUsedLastTurn.ShouldBeTrue();
        restored.IsActive.ShouldBeFalse();
    }
}

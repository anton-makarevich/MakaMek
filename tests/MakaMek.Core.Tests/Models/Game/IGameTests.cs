using Microsoft.Extensions.Logging;
using Shouldly;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Map.Models;
using System.Reactive.Linq;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class IGameTests
{
    [Fact]
    public void MaxBattleValuePerPlayer_ShouldReturnValueFromServerConfig()
    {
        IGame sut = new TestGame(new GameServerConfig { MaxBattleValuePerPlayer = 3500 });

        sut.MaxBattleValuePerPlayer.ShouldBe(3500);
    }

    [Fact]
    public void MaxBattleValuePerPlayer_WhenUnlimited_ShouldReturnNull()
    {
        IGame sut = new TestGame(GameServerConfig.Unlimited);

        sut.MaxBattleValuePerPlayer.ShouldBeNull();
    }

    private sealed class TestGame(GameServerConfig serverConfig) : IGame
    {
        public ILogger Logger => null!;
        public IReadOnlyList<IPlayer> Players => [];
        public int Turn => 0;
        public PhaseNames TurnPhase => PhaseNames.Start;
        public PhaseStepState? PhaseStepState => null;
        public IObservable<int> TurnChanges => Observable.Empty<int>();
        public IObservable<PhaseNames> PhaseChanges => Observable.Empty<PhaseNames>();
        public IObservable<PhaseStepState?> PhaseStepChanges => Observable.Empty<PhaseStepState?>();
        public IBattleMap? BattleMap => null;
        public void SetBattleMap(IBattleMap map) { }
        public GameServerConfig ServerConfig { get; } = serverConfig;
        public Guid Id => Guid.Empty;
        public IToHitCalculator ToHitCalculator => null!;
        public IBattleValueCalculator BattleValueCalculator => null!;
        public IPhysicalAttackEligibility PhysicalAttackEligibility => null!;
        public IPhysicalAttackCalculator PhysicalAttackCalculator => null!;
        public IMovementAttackValidator MovementAttackValidator => null!;
        public IRulesProvider RulesProvider => null!;
    }
}

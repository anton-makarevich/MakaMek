using System.Reactive.Concurrency;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Events;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Views;

/// <summary>
/// The board decides how a unit is framed from the package it resolves, not from the animation flag:
/// a v2 static image is drawn 1:1 even while movement playback is disabled.
/// </summary>
public class BattleMapViewUnitFramingTests
{
    private const string AtlasPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAQAAAABACAYAAAD1Xam+AAAA4UlEQVR4nO3UgQnAMADDsBR2eD/fYG9YguQEn+2+Z5uZLbfnfyBJACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACBMACDsA3ELA7uBKX0+AAAAAElFTkSuQmCC";

    [Fact]
    public Task V2StaticImage_IsDrawnAtItsNativeSize_WhenPlaybackIsDisabled() => Dispatch(() =>
    {
        FeatureFlags.IsUnitAnimationEnabled = false;
        try
        {
            using var harness = new Harness();

            var image = harness.ImageOfUnit();
            image.Width.ShouldBe(harness.StaticImage.Size.Width);
            image.Height.ShouldBe(harness.StaticImage.Size.Height);
        }
        finally
        {
            FeatureFlags.IsUnitAnimationEnabled = false;
        }
    });

    private sealed class Harness : IDisposable
    {
        private readonly Bitmap _atlas;
        private readonly Window _window;
        private readonly UnitControl _control;

        public Harness()
        {
            _atlas = new Bitmap(new MemoryStream(Convert.FromBase64String(AtlasPngBase64)));
            StaticImage = new Bitmap(new MemoryStream(Convert.FromBase64String(AtlasPngBase64)));

            var spriteService = Substitute.For<IUnitSpriteService<UnitSpriteSet>>();
            spriteService.GetSpriteSet("AS7-D").Returns(Task.FromResult<UnitSpriteSet?>(
                new UnitSpriteSet("AS7-D", _atlas, StaticImage, 16, 16,
                    new Dictionary<string, UnitSpriteClip>(), PartMasks: null)));

            var imageService = Substitute.For<IImageService<Bitmap>>();
            imageService.GetImage("units/mechs", "AS7-D")
                .Returns(Task.FromResult<Bitmap?>(StaticImage));

            var dispatcher = Substitute.For<IDispatcherService>();
            dispatcher.RunOnUIThread(Arg.InvokeDelegate<Action>());
            dispatcher.Scheduler.Returns(Scheduler.Immediate);

            var viewModel = new BattleMapViewModel(
                imageService,
                Substitute.For<ITerrainAssetService>(),
                Substitute.For<ILocalizationService>(),
                dispatcher,
                Substitute.For<IRulesProvider>(),
                Substitute.For<IPlatformService>(),
                Substitute.For<ICombatUiStateFactory>(),
                Substitute.For<ICommandPublisher>(),
                NullLogger<BattleMapViewModel>.Instance,
                unitSpriteService: spriteService)
            {
                Game = GameWithOneDeployedUnit()
            };

            var view = new BattleMapView();
            ((IBaseView)view).ViewModel = viewModel;
            view.DataContext = viewModel;
            _window = new Window { Width = 1100, Height = 700, Content = view };
            _window.Show();
            Settle();
            _control = _window.GetVisualDescendants().OfType<UnitControl>().Single();
        }

        public Bitmap StaticImage { get; }

        public Image ImageOfUnit() =>
            _control.Children.OfType<Image>().First();

        public void Dispose()
        {
            _control.Dispose();
            _window.Close();
            _atlas.Dispose();
            StaticImage.Dispose();
        }

        private static IClientGame GameWithOneDeployedUnit()
        {
            var unit = Substitute.For<IUnit>();
            unit.Id.Returns(Guid.NewGuid());
            unit.Model.Returns("AS7-D");
            unit.IsDeployed.Returns(true);
            unit.Position.Returns(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));
            unit.Notifications.Returns(Array.Empty<UiEvent>());
            unit.Owner.Returns((IPlayer?)null);
            unit.DequeueNotification().Returns((UiEvent?)null);

            var player = Substitute.For<IPlayer>();
            player.AliveUnits.Returns([unit]);

            var game = Substitute.For<IClientGame>();
            game.Logger.Returns(NullLogger.Instance);
            game.AlivePlayers.Returns([player]);
            game.Commands.Returns(Observable.Empty<IGameCommand>());
            game.TurnChanges.Returns(Observable.Empty<int>());
            game.PhaseChanges.Returns(Observable.Empty<PhaseNames>());
            game.PhaseStepChanges.Returns(Observable.Empty<PhaseStepState?>());
            game.TurnPhase.Returns(PhaseNames.Start);
            return game;
        }

        private static void Settle()
        {
            for (var i = 0; i < 10; i++)
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(16);
            }
        }
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(BattleMapViewUnitFramingTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }
}

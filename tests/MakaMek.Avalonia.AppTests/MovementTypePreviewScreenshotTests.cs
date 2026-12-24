using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MVVM.Core.Views;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Selects a unit in the real BattleMapView during the movement phase and proves walk and run-only
/// hexes are drawn right away in different colors, and that picking a walk hex or a menu type leaves
/// a single region. Saves the frames under artifacts/app-tests/movement-type-preview/.
/// </summary>
public class MovementTypePreviewScreenshotTests
{
    [Fact]
    public Task SelectingAUnit_RendersWalkAndRunRegions_UntilATypeIsChosen() => HarnessSession.Run(async () =>
    {
        var services = ((App)Application.Current!).ServiceProvider!;
        using var dispatcher = new TestDispatcherService();
        var viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);

        JoinGameCommand? sentJoin = null;
        var publisher = Substitute.For<ICommandPublisher>();
        publisher.PublishCommand(Arg.Do<JoinGameCommand>(command => sentJoin = command));
        var game = services.GetRequiredService<IGameFactory>().CreateClientGame(publisher);
        var unitData = (await LocalGameFixture.LoadBundledUnitsAsync(services))
            .First(unit => unit.Model == "SHD-2H");
        var player = new Player(Guid.NewGuid(), "Local", PlayerControlType.Human, "#4A90D9");

        viewModel.Game = game;
        game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
            .GenerateMap(17, 17, new SingleTerrainGenerator(17, 17, new ClearTerrain())));
        _ = game.JoinGameWithUnits(player, [unitData with { Id = Guid.NewGuid() }], []);
        game.HandleCommand(sentJoin.ShouldNotBeNull() with { GameOriginId = Guid.NewGuid() });

        var unit = game.Players.Single().Units.Single();
        unit.AssignPilot(new MechWarrior("Ann", "Lee"));
        var origin = new HexCoordinates(9, 9);
        game.HandleCommand(new DeployUnitCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitId = unit.Id,
            Position = origin.ToData(),
            Direction = 0
        });
        game.HandleCommand(new ChangePhaseCommand
        {
            GameOriginId = Guid.NewGuid(),
            Phase = PhaseNames.Movement
        });
        game.HandleCommand(new ChangeActivePlayerCommand
        {
            GameOriginId = Guid.NewGuid(),
            PlayerId = player.Id,
            UnitsToPlay = 1
        });
        viewModel.HexConfiguration.ShowHighlightLabels = true;

        var view = new BattleMapView();
        ((IBaseView)view).ViewModel = viewModel;
        view.DataContext = viewModel;
        var window = new Window { Width = 1400, Height = 1400, Content = view };
        try
        {
            window.Show();
            for (var i = 0; i < 20; i++)
            {
                Settle(window);
                await Task.Delay(30);
            }

            var state = viewModel.CurrentState.ShouldBeOfType<MovementState>();
            using var idleFrame = window.CaptureRenderedFrame().ShouldNotBeNull();

            state.HandleHexSelection(new Hex(origin));
            Settle(window);
            using var previewFrame = window.CaptureRenderedFrame().ShouldNotBeNull();
            Save(previewFrame, "01-walk-and-run-preview.png");

            state.HandleHexSelection(new Hex(new HexCoordinates(9, 7)));
            Settle(window);
            HighlightedTypes(viewModel).ShouldBe([MovementType.Walk]);
            using var walkFrame = window.CaptureRenderedFrame().ShouldNotBeNull();
            Save(walkFrame, "02-walk-hex-picked.png");

            state.HandleFacingSelection(HexDirection.Top);
            state.CancelAction();
            state.HandleHexSelection(new Hex(origin));
            state.HandleMovementTypeSelection(MovementType.Jump);
            Settle(window);
            HighlightedTypes(viewModel).ShouldBe([MovementType.Jump]);
            using var jumpFrame = window.CaptureRenderedFrame().ShouldNotBeNull();
            Save(jumpFrame, "03-jump-selected-in-menu.png");

            var idle = CountStrokePixels(idleFrame);
            var preview = CountStrokePixels(previewFrame);
            var walk = CountStrokePixels(walkFrame);
            var jump = CountStrokePixels(jumpFrame);
            (preview.Walk - idle.Walk).ShouldBeGreaterThan(300, "the walk region is outlined");
            (preview.Run - idle.Run).ShouldBeGreaterThan(300, "the run-only region is outlined");
            (walk.Walk - idle.Walk).ShouldBeGreaterThan(300, "the walk region stays after picking a walk hex");
            walk.Run.ShouldBeLessThan(preview.Run / 4, "the run region is removed once walk is chosen");
            (jump.Jump - idle.Jump).ShouldBeGreaterThan(300, "the jump region has its own color");
        }
        finally
        {
            viewModel.Dispose();
            window.Close();
        }
    });

    private static IEnumerable<MovementType> HighlightedTypes(BattleMapViewModel viewModel) =>
        viewModel.Highlights.GetAll().Values
            .SelectMany(highlights => highlights)
            .OfType<MovementReachableHighlight>()
            .Select(highlight => highlight.MovementType)
            .Distinct();

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static (int Walk, int Run, int Jump) CountStrokePixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var pixels = new byte[size.Width * 4 * size.Height];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(
                new PixelRect(0, 0, size.Width, size.Height),
                handle.AddrOfPinnedObject(), pixels.Length, size.Width * 4);
        }
        finally
        {
            handle.Free();
        }

        var isRgba = bitmap.Format == global::Avalonia.Platform.PixelFormats.Rgba8888;
        var counts = (Walk: 0, Run: 0, Jump: 0);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var (r, g, b) = isRgba
                ? (pixels[i], pixels[i + 1], pixels[i + 2])
                : (pixels[i + 2], pixels[i + 1], pixels[i]);
            if (IsNear(r, g, b, 0x00, 0xBF, 0xFF)) counts.Walk++;
            else if (IsNear(r, g, b, 0x4D, 0x5B, 0xFF)) counts.Run++;
            else if (IsNear(r, g, b, 0xC7, 0x7D, 0xFF)) counts.Jump++;
        }

        return counts;
    }

    private static bool IsNear(byte r, byte g, byte b, int red, int green, int blue) =>
        Math.Abs(r - red) + Math.Abs(g - green) + Math.Abs(b - blue) < 40;

    private static void Save(Bitmap bitmap, string fileName)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "data"))) root = root.Parent;
        var directory = Path.Combine(
            root.ShouldNotBeNull().FullName, "artifacts", "app-tests", "movement-type-preview");
        Directory.CreateDirectory(directory);
        using var stream = File.Create(Path.Combine(directory, fileName));
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
    }
}

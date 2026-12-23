using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MonacoLabs.Presto;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using PathSegment = Sanet.MakaMek.Map.Models.PathSegment;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Drives the real headless application frame loop with animated directional indicators on a 24×24
/// board rendered with the bundled terrain pack. Each invocation advances a manual Presto frame
/// source and forces one headless render tick per frame, so the benchmark reports the per-frame cost
/// of the indicator redraw and allocations. The same scenarios run for weapon attack indicators
/// (including the pre-refactor unbounded layout for comparison on an older checkout), movement path
/// segments, reduced-motion static dots, and an idle board with no indicators.
/// </summary>
[MemoryDiagnoser]
[InProcess]
[WarmupCount(2)]
[IterationCount(5)]
[MarkdownExporter]
public class DirectionalIndicatorBenchmarks
{
    private const int BoardSize = 24;
    private const int ViewportWidth = 1280;
    private const int ViewportHeight = 800;
    private const int FramesPerBatch = 60;

    [Params(0, 8, 24)]
    public int Count { get; set; }

    [Params(false, true)]
    public bool ReducedMotion { get; set; }

    [Params("Weapon", "Movement", "MovementStatic")]
    public string Kind { get; set; } = "Weapon";

    private HeadlessUnitTestSession _session = null!;
    private Window _window = null!;
    private HexMap _canvas = null!;
    private ManualFrameSource _frames = null!;
    private IFrameSource? _previousFrameSource;
    private bool _previousReducedMotion;
    private readonly List<IDisposable> _indicators = [];

    [GlobalSetup]
    public void Setup()
    {
        _session = HeadlessUnitTestSession.StartNew(
            typeof(BenchmarkAvaloniaApp), AvaloniaTestIsolationLevel.PerAssembly);

        _session.Dispatch(async () =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            var terrainAssetService = services.GetRequiredService<ITerrainAssetService>();
            var bitmaskService = new TerrainBitmaskService();

            _window = new Window { Width = ViewportWidth, Height = ViewportHeight };
            _canvas = new HexMap();
            _window.Content = _canvas;
            _window.Show();

            var map = CreateMap();
            var data = map.GetHexes()
                .Select(hex => bitmaskService.CreateHexRenderData(map, hex.Coordinates))
                .ToList();
            var extentWidth = map.GetHexes().Max(hex => hex.Coordinates.H) + 2 * HexCoordinatesPixelExtensions.HexWidth;
            var extentHeight = map.GetHexes().Max(hex => hex.Coordinates.V) + 3 * HexCoordinatesPixelExtensions.HexHeight;
            _canvas.Width = extentWidth;
            _canvas.Height = extentHeight;
            _canvas.SetHexData(
                data,
                HexRenderConfiguration.Default,
                NullLogger.Instance,
                terrainAssetService,
                null,
                Scheduler.Immediate);
            _canvas.SetLayerExtent(extentWidth, extentHeight);
            await _canvas.PrefetchAllBitmapsAsync();

            PrestoAvalonia.EnsureInitialized();
            _previousReducedMotion = Presto.Defaults.ReducedMotion;
            Presto.Defaults.ReducedMotion = ReducedMotion;
            _previousFrameSource = Presto.Engine.FrameSource;
            _frames = new ManualFrameSource();
            Presto.Engine.FrameSource = _frames;

            AddIndicators();
            Settle();
            if (Kind == "MovementStatic" && Count > 0 && _frames.IsRunning)
                throw new InvalidOperationException("Static movement indicators started the Presto frame pump.");
            if (Kind == "Movement" && Count > 0 && !ReducedMotion && !_frames.IsRunning)
                throw new InvalidOperationException("Animated movement indicators did not start the Presto frame pump.");
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _session.Dispatch(() =>
        {
            foreach (var indicator in _indicators)
                indicator.Dispose();
            _indicators.Clear();
            for (var i = 0; i < 10 && _frames.IsRunning; i++)
                _frames.Advance(16);
            Presto.Engine.FrameSource = _previousFrameSource;
            Presto.Defaults.ReducedMotion = _previousReducedMotion;
            _window.Close();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
        _session.Dispose();
    }

    [Benchmark]
    public void FrameLoop() => _session.Dispatch(() =>
    {
        for (var frame = 0; frame < FramesPerBatch; frame++)
        {
            _frames.Advance(16);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
        return true;
    }, CancellationToken.None).GetAwaiter().GetResult();

    private void AddIndicators()
    {
        if (Kind == "Weapon")
            AddWeaponIndicators();
        else
            AddMovementIndicators();
    }

    private void AddWeaponIndicators()
    {
        var attacker = new HexCoordinates(10, 3);
        for (var i = 0; i < Count; i++)
        {
            var target = new HexCoordinates(8 + i % 6, 6 + i / 6);
            var indicator = new WeaponAttackIndicatorViewModel
            {
                AttackerId = Guid.Empty,
                From = attacker,
                To = target,
                Weapon = CreateWeapon(i),
                AttackerTint = "#FF5533",
                LineOffset = (i % 4 + 1) * 5,
                TargetId = new Guid(i + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
            };
            var control = new WeaponAttackIndicatorControl(indicator);
            _indicators.Add(control);
            _canvas.UiLayer.Children.Add(control);
        }
    }

    private void AddMovementIndicators()
    {
        for (var i = 0; i < Count; i++)
        {
            var q = 8 + i % 6;
            var r = 4 + i / 6;
            var from = new HexPosition(new HexCoordinates(q, r), HexDirection.Top);
            var to = new HexPosition(new HexCoordinates(q + 1, r), HexDirection.Top);
            var segment = new PathSegment(
                from,
                to,
                [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }]);
            var control = new PathSegmentControl(
                new PathSegmentViewModel(segment, isPendingAttackEntry: i % 3 == 0),
                Color.Parse("#FF5533"),
                isAnimated: Kind != "MovementStatic");
            _indicators.Add(control);
            _canvas.AmbientBelowLayer.Children.Add(control);
        }
    }

    private void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        _window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static Weapon CreateWeapon(int index) =>
        (index % 3) switch
        {
            0 => new MediumLaser(),
            1 => new Srm2(),
            _ => new MachineGun()
        };

    private static BattleMap CreateMap()
    {
        var map = (BattleMap)new BattleMapFactory().CreateEmpty(BoardSize, BoardSize);
        for (var q = 1; q <= BoardSize; q++)
        {
            for (var r = 1; r <= BoardSize; r++)
            {
                var hex = new Hex(new HexCoordinates(q, r), (q + r) % 3);
                if ((q + r) % 7 == 0) hex.AddTerrain(new LightWoodsTerrain());
                if ((q * r) % 11 == 0) hex.AddTerrain(new RoughTerrain());
                if (q == 4) hex.AddTerrain(new RoadTerrain());
                if (r == 6) hex.AddTerrain(new WaterTerrain(1));
                map.AddHex(hex);
            }
        }

        return map;
    }
}

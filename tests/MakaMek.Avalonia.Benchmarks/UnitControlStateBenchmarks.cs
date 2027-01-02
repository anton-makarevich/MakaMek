using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Map.Generators;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.Terrains;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Services;

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Measures the idle cost of the unit controls on a battle map with many deployed units: no input,
/// no command and no animation, only the real headless app, real <see cref="UnitControl"/>s and real
/// bundled units. The BenchmarkDotNet timing column includes the fixed one-second observation
/// window, so the useful evidence is in the two custom columns: process-wide bytes allocated and
/// process CPU time consumed during that idle window. Both include work on background threads, which
/// is where the old <c>Observable.Interval(32 ms)</c> polling ran.
/// </summary>
[MemoryDiagnoser]
[InProcess]
[Config(typeof(UnitControlStateConfig))]
[WarmupCount(1)]
[IterationCount(3)]
[MarkdownExporter]
public class UnitControlStateBenchmarks
{
    private const int IdleWindowMilliseconds = 1000;
    private const int MapSize = 24;

    [Params(0, 16, 24)]
    public int Count { get; set; }

    [Params(false, true)]
    public bool Damaged { get; set; }

    private HeadlessUnitTestSession _session = null!;
    private Canvas _canvas = null!;
    private BattleMapViewModel _viewModel = null!;
    private ClientGame _game = null!;
    private readonly List<UnitControl> _controls = [];

    [GlobalSetup]
    public void Setup()
    {
        UnitControlIdleMetrics.Reset(Count, Damaged);
        _session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(UnitControlStateBenchmarks).Assembly);

        _session.Dispatch(async () =>
        {
            var services = ((App)Application.Current!).ServiceProvider!;
            var dispatcher = new BenchmarkDispatcherService();
            var unitsLoader = services.GetRequiredService<IUnitsLoader>();
            var loadedUnits = (await unitsLoader.LoadUnits())
                .Select(unit => unit with { Id = Guid.NewGuid() })
                .ToList();
            if (Count > 0 && loadedUnits.Count == 0)
            {
                throw new InvalidOperationException("No unit data was loaded for the unit-state benchmark.");
            }

            var unitData = new List<UnitData>(Count);
            for (var unitIndex = 0; unitIndex < Count; unitIndex++)
            {
                unitData.Add(loadedUnits[unitIndex % loadedUnits.Count] with { Id = Guid.NewGuid() });
            }

            _viewModel = ActivatorUtilities.CreateInstance<BattleMapViewModel>(services, dispatcher);
            _game = (ClientGame)services.GetRequiredService<IGameFactory>()
                .CreateClientGame(services.GetRequiredService<ICommandPublisher>());
            var player = new Player(Guid.NewGuid(), "Idle benchmark", PlayerControlType.Human, "#4A90D9");
            _viewModel.Game = _game;
            _game.SetBattleMap(services.GetRequiredService<IBattleMapFactory>()
                .GenerateMap(MapSize, MapSize, new SingleTerrainGenerator(MapSize, MapSize, new ClearTerrain())));
            _game.HandleCommand(new JoinGameCommand
            {
                GameOriginId = Guid.NewGuid(),
                PlayerId = player.Id,
                PlayerName = player.Name,
                Tint = player.Tint,
                Units = unitData,
                PilotAssignments = []
            });

            var index = 0;
            foreach (var unit in _game.Players.SelectMany(p => p.Units))
            {
                unit.AssignPilot(new MechWarrior("Idle", $"Pilot {index}"));
                _game.HandleCommand(new DeployUnitCommand
                {
                    GameOriginId = Guid.NewGuid(),
                    PlayerId = player.Id,
                    UnitId = unit.Id,
                    Position = new HexCoordinates(2 + index % 18, 2 + index / 18).ToData(),
                    Direction = index % 6
                });
                index++;
            }

            if (Damaged)
            {
                foreach (var unit in _game.Players.SelectMany(p => p.Units))
                {
                    if (unit.Parts.TryGetValue(PartLocation.CenterTorso, out var centerTorso))
                    {
                        centerTorso.ApplyDamage(2, HitDirection.Front);
                    }
                }
            }

            _game.HandleCommand(new ChangePhaseCommand
            {
                GameOriginId = Guid.NewGuid(),
                Phase = PhaseNames.End
            });
            _game.HandleCommand(new ChangeActivePlayerCommand
            {
                GameOriginId = Guid.NewGuid(),
                PlayerId = player.Id,
                UnitsToPlay = 0
            });

            _canvas = new Canvas();

            var imageService = (IImageService<Bitmap>)services.GetRequiredService<IImageService>();
            var unitSpriteService = services.GetRequiredService<IUnitSpriteService>();
            var resourcesLocator = services.GetRequiredService<IAvaloniaResourcesLocator>();
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<UnitControl>();

            foreach (var unit in _game.Players.SelectMany(p => p.Units))
            {
                var control = new UnitControl(
                    unit,
                    imageService,
                    _viewModel,
                    unitSpriteService as IUnitSpriteService<UnitSpriteSet>,
                    resourcesLocator,
                    logger);
                _controls.Add(control);
                _canvas.Children.Add(control);
            }

            await SettleAsync();
            if (_game.HasPendingCommands)
            {
                throw new InvalidOperationException(
                    "The benchmark fixture must not have pending commands before timing idle work.");
            }

            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _session.Dispatch(() =>
        {
            foreach (var control in _controls)
            {
                control.Dispose();
            }

            _controls.Clear();
            _game.Dispose();
            return true;
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [Benchmark]
    public void IdleWindow() => _session.Dispatch(() =>
    {
        const int warmupMs = 150;
        WaitWindow(warmupMs);

        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var cpuBefore = Process.GetCurrentProcess().TotalProcessorTime;
        var elapsed = WaitWindow(IdleWindowMilliseconds);
        var cpuAfter = Process.GetCurrentProcess().TotalProcessorTime;
        var allocatedAfter = GC.GetTotalAllocatedBytes(precise: true);
        // Drain anything the old polling path posted while the UI thread was idle; the pump is
        // deliberately outside the measured window so it does not add its own cost.
        Dispatcher.UIThread.RunJobs();

        UnitControlIdleMetrics.Record(
            Count,
            Damaged,
            allocatedAfter - allocatedBefore,
            cpuAfter - cpuBefore,
            elapsed);
        return true;
    }, CancellationToken.None).GetAwaiter().GetResult();

    private static TimeSpan WaitWindow(int milliseconds)
    {
        var stopwatch = Stopwatch.StartNew();
        Thread.Sleep(milliseconds);
        stopwatch.Stop();
        return stopwatch.Elapsed;
    }

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
    }

    private sealed class BenchmarkDispatcherService : IDispatcherService
    {
        private readonly SynchronizationContextScheduler _scheduler =
            new(SynchronizationContext.Current
                ?? throw new InvalidOperationException(
                    "Construct BenchmarkDispatcherService inside a dispatch."));

        public void RunOnUIThread(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess()) action();
            else Dispatcher.UIThread.Post(action);
        }

        public async Task InvokeOnUIThread(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess()) action();
            else await Dispatcher.UIThread.InvokeAsync(action);
        }

        public void RunOnUIThread<TResult>(Func<TResult> callback)
        {
            if (Dispatcher.UIThread.CheckAccess()) callback();
            else Dispatcher.UIThread.InvokeAsync(callback);
        }

        public IScheduler Scheduler => _scheduler;
    }
}

internal static class UnitControlIdleMetrics
{
    private readonly record struct Sample(long AllocatedBytes, TimeSpan CpuTime, TimeSpan Elapsed);

    private static readonly ConcurrentDictionary<(int Count, bool Damaged), ConcurrentQueue<Sample>> Samples = new();

    public static void Reset(int count, bool damaged) =>
        Samples[(count, damaged)] = new ConcurrentQueue<Sample>();

    public static void Record(int count, bool damaged, long allocatedBytes, TimeSpan cpuTime, TimeSpan elapsed) =>
        Samples.GetOrAdd((count, damaged), _ => new ConcurrentQueue<Sample>())
            .Enqueue(new Sample(allocatedBytes, cpuTime, elapsed));

    public static (long AllocatedBytes, double CpuMilliseconds, double ElapsedMilliseconds)?
        Snapshot(int count, bool damaged)
    {
        if (!Samples.TryGetValue((count, damaged), out var queue)) return null;
        var samples = queue.ToArray();
        if (samples.Length == 0) return null;

        var elapsedMilliseconds = samples.Average(sample => sample.Elapsed.TotalMilliseconds);
        var cpuMilliseconds = samples.Average(sample => sample.CpuTime.TotalMilliseconds);
        var allocatedBytes = (long)samples.Average(sample => sample.AllocatedBytes);
        return (allocatedBytes, cpuMilliseconds, elapsedMilliseconds);
    }
}

public sealed class UnitControlStateConfig : ManualConfig
{
    public UnitControlStateConfig()
    {
        Add(DefaultConfig.Instance);
        AddColumn(
            new IdleWindowColumn(IdleWindowColumn.Kind.AllocatedBytes),
            new IdleWindowColumn(IdleWindowColumn.Kind.CpuMilliseconds));
    }
}

public sealed class IdleWindowColumn(IdleWindowColumn.Kind kind) : IColumn
{
    public enum Kind
    {
        AllocatedBytes,
        CpuMilliseconds
    }

    public string Id => kind switch
    {
        Kind.AllocatedBytes => "IdleAllocated",
        _ => "IdleCpu"
    };

    public string ColumnName => kind switch
    {
        Kind.AllocatedBytes => "Allocated/op",
        _ => "CPU/op"
    };

    public bool AlwaysShow => true;
    public ColumnCategory Category => ColumnCategory.Custom;
    public int PriorityInCategory => kind == Kind.AllocatedBytes ? 1 : 2;
    public bool IsNumeric => true;
    public UnitType UnitType => kind == Kind.AllocatedBytes ? UnitType.Size : UnitType.Time;
    public string Legend => kind switch
    {
        Kind.AllocatedBytes => "Process-wide bytes allocated during the idle observation window",
        _ => "Process CPU time consumed during the idle observation window"
    };

    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => true;

    public bool IsAvailable(Summary summary) => true;

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) =>
        GetValue(summary, benchmarkCase, SummaryStyle.Default);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        if (benchmarkCase.Parameters["Count"] is not int count) return "-";
        var damaged = benchmarkCase.Parameters["Damaged"] is true;
        var snapshot = UnitControlIdleMetrics.Snapshot(count, damaged);
        if (snapshot is not { } value) return "-";

        return kind == Kind.AllocatedBytes
            ? $"{value.AllocatedBytes:N0} B"
            : $"{value.CpuMilliseconds.ToString("F2", CultureInfo.InvariantCulture)} ms";
    }
}

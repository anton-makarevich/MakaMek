using BenchmarkDotNet.Running;
using MakaMek.Avalonia.Benchmarks;

var benchmarkArgs = args.ToList();
var runSceneBenchmarks = benchmarkArgs.Remove("--scene");
var runRenderBenchmarks = benchmarkArgs.Remove("--render");
var runPreviewBenchmarks = benchmarkArgs.Remove("--preview");

if (benchmarkArgs.Count == 0)
{
    if (runPreviewBenchmarks)
        BenchmarkRunner.Run<MapPreviewRendererBenchmarks>();
    else if (runRenderBenchmarks)
        BenchmarkRunner.Run<HexRenderControlRenderBenchmarks>();
    else if (runSceneBenchmarks)
        BenchmarkRunner.Run<BoardRefreshBenchmarks>();
    else
        BenchmarkRunner.Run<AppHexMapRefreshBenchmarks>();
}
else
{
    var benchmarkType = runPreviewBenchmarks
        ? typeof(MapPreviewRendererBenchmarks)
        : runRenderBenchmarks
            ? typeof(HexRenderControlRenderBenchmarks)
            : runSceneBenchmarks
                ? typeof(BoardRefreshBenchmarks)
                : typeof(AppHexMapRefreshBenchmarks);
    BenchmarkSwitcher.FromTypes([benchmarkType]).Run(benchmarkArgs.ToArray());
}

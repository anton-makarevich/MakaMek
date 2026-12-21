using BenchmarkDotNet.Running;
using MakaMek.Avalonia.Benchmarks;

var benchmarkArgs = args.ToList();
var runSceneBenchmarks = benchmarkArgs.Remove("--scene");
var runRenderBenchmarks = benchmarkArgs.Remove("--render");
var runPreviewBenchmarks = benchmarkArgs.Remove("--preview");
var runHighlightBenchmarks = benchmarkArgs.Remove("--highlights");

if (benchmarkArgs.Count == 0)
{
    if (runPreviewBenchmarks)
        BenchmarkRunner.Run<MapPreviewRendererBenchmarks>();
    else if (runRenderBenchmarks)
        BenchmarkRunner.Run<HexRenderControlRenderBenchmarks>();
    else if (runHighlightBenchmarks)
        BenchmarkRunner.Run<HighlightRenderBenchmarks>();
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
            : runHighlightBenchmarks
                ? typeof(HighlightRenderBenchmarks)
                : runSceneBenchmarks
                    ? typeof(BoardRefreshBenchmarks)
                    : typeof(AppHexMapRefreshBenchmarks);
    BenchmarkSwitcher.FromTypes([benchmarkType]).Run(benchmarkArgs.ToArray());
}

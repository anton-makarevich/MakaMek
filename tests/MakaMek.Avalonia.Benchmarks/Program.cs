using BenchmarkDotNet.Running;
using MakaMek.Avalonia.Benchmarks;

var benchmarkArgs = args.ToList();
var runSceneBenchmarks = benchmarkArgs.Remove("--scene");
var runRenderBenchmarks = benchmarkArgs.Remove("--render");

if (benchmarkArgs.Count == 0)
{
    if (runRenderBenchmarks)
        BenchmarkRunner.Run<HexRenderControlRenderBenchmarks>();
    else if (runSceneBenchmarks)
        BenchmarkRunner.Run<BoardRefreshBenchmarks>();
    else
        BenchmarkRunner.Run<AppHexMapRefreshBenchmarks>();
}
else
{
    var benchmarkType = runRenderBenchmarks
        ? typeof(HexRenderControlRenderBenchmarks)
        : runSceneBenchmarks
            ? typeof(BoardRefreshBenchmarks)
            : typeof(AppHexMapRefreshBenchmarks);
    BenchmarkSwitcher.FromTypes([benchmarkType]).Run(benchmarkArgs.ToArray());
}

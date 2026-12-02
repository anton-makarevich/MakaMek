using BenchmarkDotNet.Running;
using MakaMek.Avalonia.Benchmarks;

var benchmarkArgs = args.ToList();
var runSceneBenchmarks = benchmarkArgs.Remove("--scene");

if (benchmarkArgs.Count == 0)
{
    if (runSceneBenchmarks)
        BenchmarkRunner.Run<BoardRefreshBenchmarks>();
    else
        BenchmarkRunner.Run<AppHexMapRefreshBenchmarks>();
}
else
{
    var benchmarkType = runSceneBenchmarks
        ? typeof(BoardRefreshBenchmarks)
        : typeof(AppHexMapRefreshBenchmarks);
    BenchmarkSwitcher.FromTypes([benchmarkType]).Run(benchmarkArgs.ToArray());
}

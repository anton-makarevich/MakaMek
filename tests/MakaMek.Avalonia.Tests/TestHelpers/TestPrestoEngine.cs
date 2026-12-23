using MonacoLabs.Presto;

namespace MakaMek.Avalonia.Tests.TestHelpers;

/// <summary>
/// Gives a test its own Presto engine driven by a manual frame source and makes it current for
/// the test, so animations left over by another test cannot share or keep this test's pump alive.
/// </summary>
internal sealed class TestPrestoEngine : IDisposable
{
    private readonly Engine _engine;
    private readonly EngineScope _scope;

    public TestPrestoEngine()
    {
        PrestoAvalonia.EnsureInitialized();
        Frames = new ManualFrameSource();
        _engine = new Engine(Frames);
        _scope = _engine.MakeCurrent();
    }

    /// <summary>
    /// Keeps the process-wide defaults and the current engine's defaults in step. Product code
    /// reads the shared defaults while animations created in this test run on the isolated engine.
    /// </summary>
    public static bool ReducedMotion
    {
        get => Presto.Defaults.ReducedMotion;
        set
        {
            Presto.Defaults.ReducedMotion = value;
            Engine.Current.Defaults.ReducedMotion = value;
        }
    }

    public ManualFrameSource Frames { get; }

    public void Dispose()
    {
        for (var i = 0; i < 10 && Frames.IsRunning; i++)
        {
            Frames.Advance(16);
        }

        _engine.Pause();
        _scope.Dispose();
    }
}

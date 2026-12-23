using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Builds the standalone connection-status child a battle map owns from the dispatcher service that
/// is already part of the composition graph.
/// </summary>
internal static class DispatcherServiceExtensions
{
    extension(IDispatcherService dispatcherService)
    {
        public ConnectionStatusViewModel CreateStandaloneConnectionStatus(ILogger logger) =>
            new(null, dispatcherService.Scheduler, logger);
    }
}

using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

namespace Sanet.MakaMek.Presentation;

/// <summary>
/// Presentation-layer service registrations. Kept in this assembly so the combat UiState composition
/// stays internal; the application composition root only calls the extension.
/// </summary>
public static class PresentationServices
{
    /// <summary>
    /// Registers the factory that composes the combat UiStates.
    /// </summary>
    public static IServiceCollection AddCombatUiStateFactory(this IServiceCollection services)
    {
        services.AddTransient<ICombatUiStateFactory, CombatUiStateFactory>();
        return services;
    }

    /// <summary>
    /// Registers the phase-state factory, the phase-animation scheduler and the battle-map child
    /// composition factory. The battle map receives them through constructor injection.
    /// </summary>
    public static IServiceCollection AddBattleMapServices(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddTransient<PhaseAnimationGate>();
        services.AddTransient<PhaseAnimationScheduler>();
        services.AddTransient<IUiStateFactory, BattleMapUiStateFactory>();
        services.AddTransient<BattleMapChildViewModelsFactory>();
        return services;
    }
}

using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;

namespace Sanet.MakaMek.Core.Services.Logging.Factories;

public sealed class FileCommandLoggerFactory : ICommandLoggerFactory
{
    public ICommandLogger CreateLogger(ILocalizationService localizationService, IGame game)
    {
        return new FileCommandLogger(localizationService, game);
    }
}

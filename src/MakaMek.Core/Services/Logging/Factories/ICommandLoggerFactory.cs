using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;

namespace Sanet.MakaMek.Core.Services.Logging.Factories;

public interface ICommandLoggerFactory
{
    ICommandLogger CreateLogger(ILocalizationService localizationService, IGame game);
}
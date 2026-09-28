using BasicConfig.Services;
using Common.Data;
using Common.Logging;
using Common.Services;
using RecipeConfig.Services;

namespace Main.Startup;

public sealed class AppServices
{
    public AppServices(AppConfigService appConfigService, ILogService logService)
    {
        AppConfigService = appConfigService ?? throw new ArgumentNullException(nameof(appConfigService));
        LogService = logService ?? throw new ArgumentNullException(nameof(logService));

        DatabaseInitializer.Initialize();
        UserService = new UserService(new UserRepository());
        BasicConfigService = new BasicConfigService();
        RecipeConfigService = new RecipeConfigService();
        BasicConfigService.Load();
        RecipeConfigService.Load();
    }

    public AppConfigService AppConfigService { get; }

    public ILogService LogService { get; }

    public IUserService UserService { get; }

    public BasicConfigService BasicConfigService { get; }

    public RecipeConfigService RecipeConfigService { get; }
}

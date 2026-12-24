using MauiApp3.Pages;
using MauiApp3.Services;
using Microsoft.Extensions.Logging;

namespace MauiApp3
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            // Windows reserves room for On/Off text beside a switch, which pushes it out of line
            Microsoft.Maui.Handlers.SwitchHandler.Mapper.AppendToMapping("Compact", (handler, _) => handler.PlatformView.MinWidth = 0);

            builder.Services.AddSingleton<IFingerprintScanner, Mfs100Scanner>();
            builder.Services.AddSingleton<AppSettings>();
            builder.Services.AddSingleton<FingerprintMatcher>();
            builder.Services.AddSingleton(_ => new UserStore(AppPaths.Users));
            builder.Services.AddSingleton(_ => new ActivityLog(AppPaths.History));

            builder.Services.AddTransient<AppShell>();
            // Shell asks for its pages again on every visit; singletons keep what was entered on them
            builder.Services.AddSingleton<IdentifyPage>();
            builder.Services.AddSingleton<EnrollPage>();
            builder.Services.AddSingleton<UsersPage>();
            builder.Services.AddSingleton<HistoryPage>();
            builder.Services.AddSingleton<SettingsPage>();

#if DEBUG
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}

using Microsoft.Extensions.Logging;

namespace DarkMatterAtlas;

public static class MauiProgram
{
#if ATLAS_DESKTOP
	public static MauiApp CreateMauiApp(bool useSingleViewLifetime = false)
#else
	public static MauiApp CreateMauiApp()
#endif
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
#if WINDOWS
			.ConfigureMauiHandlers(handlers => handlers.AddHandler<LocationCombo, LocationComboHandler>())
#elif ATLAS_DESKTOP
			.UseAvaloniaApp(useSingleViewLifetime)
#endif
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}

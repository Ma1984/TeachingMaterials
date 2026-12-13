using Avalonia;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using TeachingMaterials.App.Localization;
using TeachingMaterials.App.Theming;
using TeachingMaterials.Core.Localization;
using TeachingMaterials.Core.Settings;

namespace TeachingMaterials.App.Services;

/// <summary>Applies the language and theme settings to the running app.</summary>
public interface IAppearance
{
    void ApplyLanguage(AppLanguage language);

    void ApplyTheme(AppTheme theme);
}

/// <summary>Sets the UI culture and the Avalonia theme variant/palette of the current application.</summary>
public sealed class AppearanceService : IAppearance
{
    public void ApplyLanguage(AppLanguage language)
    {
        Loc.Instance.SetCulture(UiLanguage.Resolve(language, Loc.SystemUICulture));
    }

    public void ApplyTheme(AppTheme theme)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        var fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (fluent is not null && fluent.Palettes.TryGetValue(ThemeVariant.Dark, out var dark))
        {
            if (ThemeMapping.UsesGreyPalette(theme))
            {
                ThemePalettes.ApplyGrey(dark);
            }
            else
            {
                ThemePalettes.ApplyDark(dark);
            }
        }

        app.RequestedThemeVariant = ThemeMapping.Variant(theme);
    }
}

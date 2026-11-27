using System.Windows;
using ZynOps.Revive.Core.Enums;

namespace ZynOps.Revive.App.Services;

public sealed class ThemeService
{
    private const string DarkUri = "Themes/DarkTheme.xaml";
    private const string LightUri = "Themes/LightTheme.xaml";

    public AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;

    public void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        var app = Application.Current;
        if (app is null) return;

        var targetUri = new Uri(theme == AppTheme.Dark ? DarkUri : LightUri, UriKind.Relative);
        var newDict = new ResourceDictionary { Source = targetUri };

        var existing = app.Resources.MergedDictionaries
            .FirstOrDefault(d => d.Source?.OriginalString is DarkUri or LightUri);

        if (existing is not null)
            app.Resources.MergedDictionaries.Remove(existing);

        app.Resources.MergedDictionaries.Insert(0, newDict);
    }
}

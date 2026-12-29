namespace BookHeaven.Server.Components.Pages.Reader.Components;

internal static class ReaderStrings
{
    public static string Get(string name) =>
        Localization.Translations.ResourceManager.GetString(name, Localization.Translations.Culture)
        ?? throw new InvalidOperationException($"Missing reader translation: {name}");
}

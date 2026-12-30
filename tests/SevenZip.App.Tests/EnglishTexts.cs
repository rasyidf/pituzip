using System.Runtime.CompilerServices;

using Rasyidf.Localization;

namespace SevenZip.App.Tests;

/// <summary>Loads the English texts, which the tests look for.</summary>
internal static class EnglishTexts
{
    [ModuleInitializer]
    internal static void Register() => LocalizationService.Current.Register(typeof(App).Assembly);
}
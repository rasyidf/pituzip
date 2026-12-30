using System.Runtime.CompilerServices;

using Rasyidf.Localization;

namespace SevenZip.Engine.Tests;

/// <summary>Loads the English texts, which belong to the app.</summary>
internal static class EnglishTexts
{
    [ModuleInitializer]
    internal static void Register() => LocalizationService.Current.Register(typeof(EnglishTexts).Assembly);
}
using PituZip.App.Models;

namespace PituZip.App.Services;

/// <summary>The places in the sidebar: those of the system and those the user added, in the order the user wants.</summary>
/// <param name="settings">Keeps what the user changed.</param>
/// <param name="home">The user's home folder.</param>
/// <param name="find">Finds the places of the system; null for the usual way.</param>
public sealed class PlaceBook(AppSettings settings, string home, Func<string, IReadOnlyList<Place>>? find = null)
{
    private readonly Func<string, IReadOnlyList<Place>> _find = find ?? SystemPlaces.Find;
    private IReadOnlyList<Place>? _system;

    /// <summary>The places of the system, hidden or not.</summary>
    public IReadOnlyList<Place> System => _system ??= _find(home);

    /// <summary>All places in their order, also the hidden ones. New disks come last.</summary>
    public IReadOnlyList<Place> All => [.. System.Concat(settings.AddedPlaces.Select(FromFolder)).OrderBy(Rank)];

    /// <summary>The places that the sidebar shows.</summary>
    public IReadOnlyList<Place> Shown => [.. All.Where(IsShown)];

    /// <summary>True if the sidebar shows a place.</summary>
    public bool IsShown(Place place) => !settings.HiddenPlaces.Contains(place.Id);

    /// <summary>Shows or hides a place.</summary>
    public void Show(Place place, bool show)
    {
        if (show != IsShown(place))
        {
            settings.HiddenPlaces = show ? [.. settings.HiddenPlaces.Where(id => id != place.Id)] : [.. settings.HiddenPlaces, place.Id];
        }
    }

    /// <summary>Adds a folder. One that is there already is shown again.</summary>
    /// <param name="folder">Full path.</param>
    public void Add(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        if (All.FirstOrDefault(p => p.Path == folder) is { } known)
        {
            Show(known, true);
        }
        else
        {
            settings.AddedPlaces = [.. settings.AddedPlaces, folder];
        }
    }

    /// <summary>Takes a place out of the sidebar. One that the user added is forgotten, the others are hidden. The folder is not touched.</summary>
    public void Remove(Place place)
    {
        if (!place.IsAdded)
        {
            Show(place, false);
            return;
        }

        settings.HiddenPlaces = [.. settings.HiddenPlaces.Where(id => id != place.Id)];
        settings.PlaceOrder = [.. settings.PlaceOrder.Where(id => id != place.Id)];
        settings.AddedPlaces = [.. settings.AddedPlaces.Where(p => p != place.Path)];
    }

    /// <summary>Moves a place up or down.</summary>
    /// <param name="place">The place.</param>
    /// <param name="step">-1 for up, 1 for down.</param>
    /// <param name="among">The places the user sees, so that it does not only move past a hidden one.</param>
    /// <returns>False if it is at the end already.</returns>
    public bool Move(Place place, int step, IReadOnlyList<Place> among)
    {
        int index = among.ToList().IndexOf(place);
        if (index < 0 || index + step < 0 || index + step >= among.Count)
        {
            return false;
        }

        List<string> ids = [.. All.Select(p => p.Id)];
        int target = ids.IndexOf(among[index + step].Id);
        ids.Remove(place.Id);
        ids.Insert(target, place.Id);

        // A disk that is not connected now keeps its entry.
        settings.PlaceOrder = [.. ids, .. settings.PlaceOrder.Except(ids)];
        return true;
    }

    /// <summary>Looks for disks that came or went. Can take a while, so call it off the UI thread.</summary>
    public void Refresh() => _system = _find(home);

    private static Place FromFolder(string folder) =>
        new(folder, Path.GetFileName(folder) is { Length: > 0 } name ? name : folder, folder, PlaceKind.Added);

    private int Rank(Place place) => settings.PlaceOrder.ToList().IndexOf(place.Id) is >= 0 and var index ? index : int.MaxValue;
}
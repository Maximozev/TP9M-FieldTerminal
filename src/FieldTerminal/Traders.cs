using Comfort.Common;
using EFT;
using EFT.Trading;
using UnityEngine;
using PictureTask = Il2CppSystem.Threading.Tasks.Task<UnityEngine.Sprite>;

namespace FieldTerminal;

/// <summary>Names and pictures of the traders, from the game's own data.</summary>
internal static class Traders
{
    private static readonly Dictionary<string, PictureTask?> Loading = [];

    public static string Name(string? id) => Text(id, " Nickname");

    public static string MapName(string? id) => id is null or "" or "any" ? "Any map" : Text(id, " Name");

    /// <summary>The name of the map being played, such as "Customs" for "bigmap".</summary>
    public static string Place(string? location)
    {
        if (string.IsNullOrEmpty(location)) return "";
        if (location == _location) return _place;
        _location = location;
        return _place = LocalizationExtensions.Localized(location, EStringCase.None) ?? location;
    }

    /// <summary>The same for a map that can be gone to. The game writes some of them with another first letter than its list of names has.</summary>
    public static string PlaceTo(string location)
    {
        if (PlacesTo.TryGetValue(location, out string? known)) return known;
        string text = LocalizationExtensions.Localized(location, EStringCase.None) ?? location;
        if (text == location && location.Length > 0)
        {
            string large = char.ToUpperInvariant(location[0]) + location.Substring(1);
            text = LocalizationExtensions.Localized(large, EStringCase.None) ?? large;
        }
        return PlacesTo[location] = text;
    }

    private static readonly Dictionary<string, string> PlacesTo = [];
    private static string _location = "", _place = "";

    /// <summary>Some letters of the game's language: Prapor's name.</summary>
    public static string Letters => Name("54cb50c76803fa8b248b4571");

    /// <summary>Null while the picture is loading, or when there is none.</summary>
    public static Sprite? Picture(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try
        {
            if (!Loading.TryGetValue(id, out PictureTask? task))
            {
                Loading[id] = null; // do not ask again after an error
                Loading[id] = task = Settings(id)?.GetAvatar();
                Plugin.Logger.LogInfo($"Picture of trader {Name(id)} ({id}): {(task == null ? "none" : "loading")}");
            }
            return task is { IsCompleted: true, IsFaulted: false, IsCanceled: false } ? task.Result : null;
        }
        catch (Exception e)
        {
            Loading[id] = null;
            Plugin.Logger.LogWarning($"No picture of trader {id}: {e.Message}");
            return null;
        }
    }

    private static GlobalConfiguration.TraderSettings? Settings(string id)
    {
        IEftSession? session = Singleton<ClientApplication<IEftSession>>.Instance?.GetClientBackEndSession();
        return session?.Cast<ITradingSession>().GetTrader(id)?.Settings;
    }

    private static string Text(string? id, string what)
    {
        if (string.IsNullOrEmpty(id)) return "";
        string key = id + what, text = LocalizationExtensions.Localized(key, EStringCase.None) ?? "";
        return text == key ? "" : text;
    }
}

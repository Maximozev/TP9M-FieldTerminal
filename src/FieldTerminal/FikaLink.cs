using System.Linq.Expressions;
using System.Reflection;
using FieldTerminal.Core;
using HarmonyLib;

namespace FieldTerminal;

/// <summary>
/// Sends a few bytes to the other players of a FIKA raid, and hears theirs. A message of FIKA's usual kind would throw an error for everyone who does not
/// have it registered, and take other messages with it. So this is a kind of its own: FIKA's host passes it on, and whoever does not know it leaves it out.
/// FIKA is found by name, so that the mod works without it.
/// </summary>
internal static class FikaLink
{
    private const string Space = "Fika.Core.Networking.", Server = Space + "FikaServer", Client = Space + "FikaClient";

    private static Action<PdaNews>? _heard;
    private static Action<PdaPing>? _pinged;
    private static Func<object, byte[]>? _data;
    private static Func<object, int>? _position, _left;
    private static object? _manager; // the connection of this raid
    private static (MethodInfo Send, object Net, object Surely, bool IsHost)? _way;
    private static bool _told;

    public static void Patch(Harmony harmony, Action<PdaNews> heard, Action<PdaPing> pinged)
    {
        try
        {
            Type reader = Find(Space + "LiteNetLib.Utils.NetDataReader");
            Func<object, T> Get<T>(string name)
            {
                ParameterExpression one = Expression.Parameter(typeof(object));
                return Expression.Lambda<Func<object, T>>(Expression.Property(Expression.Convert(one, reader), name), one).Compile();
            }
            (_data, _position, _left) = (Get<byte[]>("RawData"), Get<int>("Position"), Get<int>("AvailableBytes"));
            foreach (string side in new[] { Server, Client })
                harmony.Patch(AccessTools.DeclaredMethod(Find(side), "OnNetworkReceive") ?? throw new MissingMethodException(side, "OnNetworkReceive"), prefix: new HarmonyMethod(typeof(FikaLink), nameof(Hear)));
            MethodInfo subscribe = AccessTools.DeclaredMethod(Find("Fika.Core.Modding.FikaEventDispatcher"), "SubscribeEvent") ?? throw new MissingMethodException("FikaEventDispatcher", "SubscribeEvent");
            foreach ((string when, string then) in new[] { ("Created", nameof(Begins)), ("Destroyed", nameof(Ends)) })
            {
                Type kind = Find($"Fika.Core.Modding.Events.FikaNetworkManager{when}Event");
                subscribe.MakeGenericMethod(kind).Invoke(null, [Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(kind), AccessTools.DeclaredMethod(typeof(FikaLink), then))]);
            }
            (_heard, _pinged) = (heard, pinged);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"The PDA beside the pistol and its light are not told to the other players: {e.InnerException ?? e}"); }
    }

    private static Type Find(string name) => AccessTools.TypeByName(name) ?? throw new TypeLoadException(name);

    private static void Begins(object e)
    {
        (_manager, _way) = (e.GetType().GetProperty("Manager")?.GetValue(e), null);
        ActionLog.Did("connected to the other players");
    }

    private static void Ends(object e) => (_manager, _way) = (null, null);

    /// <summary>To everyone else in the raid.</summary>
    public static void Tell(in PdaNews news) => Send(news.Bytes());

    /// <summary>A place on the map.</summary>
    public static void Tell(in PdaPing ping) => Send(ping.Bytes());

    private static void Send(byte[] data)
    {
        if (_heard == null || _manager is not { } manager) return;
        try
        {
            if (_way is not { } way)
            {
                bool host = manager.GetType().FullName == Server;
                object net = manager.GetType().GetProperty(host ? "NetServer" : "NetClient")?.GetValue(manager) ?? throw new MissingMemberException("FIKA's connection");
                Type sure = Find(Space + "LiteNetLib.DeliveryMethod");
                MethodInfo send = net.GetType().GetMethod("SendToAll", [typeof(byte[]), typeof(byte), sure]) ?? throw new MissingMethodException("NetManager", "SendToAll");
                _way = way = (send, net, Enum.Parse(sure, "ReliableOrdered"), host);
            }
            // What comes from a player begins with a 1 when the host shall pass it on.
            way.Send.Invoke(way.Net, [way.IsHost ? data : [1, .. data], (byte)0, way.Surely]);
        }
        catch (Exception e)
        {
            _manager = null; // for this raid
            if (!_told) Plugin.Logger.LogWarning($"The other players cannot be told about the PDA: {e.InnerException ?? e}");
            _told = true;
        }
    }

    /// <summary>Before FIKA reads what has come. It is only looked at, FIKA still gets all of it.</summary>
    private static void Hear(object __instance, object reader)
    {
        try
        {
            if (_heard is not { } heard || reader == null || _data!(reader) is not { } data) return;
            int at = _position!(reader), count = _left!(reader);
            // The host sees that first byte as well.
            if (__instance.GetType().FullName == Server) { at++; count--; }
            if (count <= 0 || at < 0 || at >= data.Length || data[at] != PdaNews.Kind) return;
            if (PdaNews.Read(data, at, count) is { } news) heard(news);
            else if (PdaPing.Read(data, at, count) is { } ping) _pinged?.Invoke(ping);
        }
        catch (Exception e)
        {
            _heard = null;
            Plugin.Logger.LogWarning($"What the other players say about their PDAs is not heard any more: {e}");
        }
    }
}

using System.Collections.Concurrent;
using System.Net;
using FieldTerminal.Core.Satellite;

namespace FieldTerminal;

// By JoelHauser.

/// <summary>
/// The line to Satellite on the player's own server. One thread listens to what the raid reports; the game only sends reports while
/// somebody listens, so this is only open while the map is looked at. Nothing in here touches the game.
/// </summary>
internal sealed class SatelliteLink
{
    private const int Patience = 8000; // the server says something every two seconds, if only that nothing has changed

    private readonly string _root, _session;
    private volatile bool _stopped;
    private HttpWebRequest? _open;
    private HttpWebResponse? _answer;
    private int _lastWanted = Environment.TickCount;

    public ConcurrentQueue<SatelliteReport> Reports { get; } = new();
    public volatile SatelliteQuests? Quests;
    public volatile SatelliteThings? Things;
    /// <summary>Changes when the server got other maps.</summary>
    public volatile string MapsMark = "";
    /// <summary>Whether to read what lies about: on some maps that is a megabyte each time.</summary>
    public volatile bool WantsThings;
    public volatile bool IsConnected;
    /// <summary>What is wrong, for the page. Empty: nothing.</summary>
    public volatile string Trouble = "";
    /// <summary>Satellite itself is not on the server.</summary>
    public volatile bool IsMissing;
    public event Action<string>? Failed;

    /// <param name="host">With https:// and the port, as the game has it.</param>
    public SatelliteLink(string host, string session)
    {
        (_root, _session) = (host.TrimEnd('/') + "/satellite/", session);
        new Thread(Listen) { IsBackground = true, Name = "PDA map: reports", Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>Still looked at. Without this it closes by itself, whatever has become of the PDA.</summary>
    public void Keep() => Volatile.Write(ref _lastWanted, Environment.TickCount);
    public string Session => Uri.EscapeDataString(_session);
    public bool IsStopped => _stopped || unchecked(Environment.TickCount - Volatile.Read(ref _lastWanted)) > 30000;

    public void Stop()
    {
        _stopped = true;
        (HttpWebRequest? open, HttpWebResponse? answer) = (_open, _answer);
        // Closing waits for the other side now and then, and this is called from the game's own thread.
        if (open == null) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { open.Abort(); } catch (Exception) { /* It was over already. */ }
            // On .NET, where 5.0 runs, that does not end an answer that is still coming in.
            try { answer?.Close(); } catch (Exception) { /* As above. */ }
        });
    }

#pragma warning disable SYSLIB0014 // There is a newer way, but not on both runtimes this has to work on.
    private HttpWebRequest Ask(string path)
    {
        var request = (HttpWebRequest)WebRequest.Create(_root + path);
        // SPT makes its certificate itself, so nobody vouches for it. It is only accepted here, for the server the game is connected to.
        request.ServerCertificateValidationCallback = (_, _, _, _) => true;
        request.AllowAutoRedirect = false;
        request.Proxy = null;
        request.UserAgent = "FieldTerminal";
        request.Timeout = Patience;
        request.ReadWriteTimeout = Patience;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        request.ServicePoint.ConnectionLimit = Math.Max(request.ServicePoint.ConnectionLimit, 6);
        return request;
    }
#pragma warning restore SYSLIB0014

    /// <summary>Fetches a file whole. Null: the server does not have it. Anything else that goes wrong is thrown.</summary>
    public byte[]? Get(string path, int most)
    {
        try
        {
            using WebResponse answer = Ask(path).GetResponse();
            using Stream from = answer.GetResponseStream();
            return ReadAll(from, most);
        }
        catch (WebException e) when (e.Response is HttpWebResponse said)
        {
            using (said) if (said.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent) return null;
            throw;
        }
    }

    private static byte[] ReadAll(Stream from, int most)
    {
        var all = new byte[64 * 1024];
        int length = 0;
        while (true)
        {
            int n = from.Read(all, length, all.Length - length);
            if (n <= 0) break;
            length += n;
            if (length > most) throw new InvalidDataException($"more than {most / 1024} kB");
            if (length == all.Length) Array.Resize(ref all, length * 2);
        }
        Array.Resize(ref all, length);
        return all;
    }

    private void Listen()
    {
        int wait = 1500;
        while (!IsStopped)
        {
            try
            {
                HttpWebRequest request = Ask("api/stream?session=" + Uri.EscapeDataString(_session));
                request.AutomaticDecompression = DecompressionMethods.None;
                _open = request;
                using var answer = (HttpWebResponse)request.GetResponse();
                _answer = answer;
                if (IsStopped) break;
                if (!answer.ContentType.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase))
                {
                    // SPT answers anything it does not know with a text of its own.
                    (IsMissing, Trouble) = (true, "Satellite is not on this server");
                    wait = 15000;
                }
                else
                {
                    (IsMissing, IsConnected, Trouble) = (false, true, "");
                    wait = 1500;
                    using Stream from = answer.GetResponseStream();
                    Read(from);
                }
            }
            catch (WebException e) when (e.Response is HttpWebResponse { StatusCode: HttpStatusCode.NotFound })
            {
                (IsMissing, Trouble) = (true, "Satellite is not on this server");
                wait = 15000;
                e.Response.Close();
            }
            catch (Exception e)
            {
                (e as WebException)?.Response?.Close(); // or it keeps one of the few connections
                if (!IsStopped)
                {
                    Trouble = "No connection to Satellite";
                    Failed?.Invoke($"the connection to Satellite was lost ({e.GetType().Name}: {e.Message})");
                }
            }
            (IsConnected, _open, _answer) = (false, null, null);
            for (int slept = 0; slept < wait && !IsStopped; slept += 100) Thread.Sleep(100);
            wait = Math.Min(wait * 2, 15000);
        }
        _stopped = true;
    }

    // The stream is lines of text: "event: things", "data: {..}", and an empty one after each message.
    private void Read(Stream from)
    {
        var json = new JsonText();
        var buffer = new byte[128 * 1024];
        int have = 0, searched = 0, start = 0;
        string kind = "";
        while (!IsStopped)
        {
            if (have == buffer.Length)
            {
                if (start > 0) { Buffer.BlockCopy(buffer, start, buffer, 0, have - start); have -= start; searched -= start; start = 0; }
                else if (buffer.Length > 32 * 1024 * 1024) throw new InvalidDataException("a message without an end");
                else Array.Resize(ref buffer, buffer.Length * 2);
            }
            int n = from.Read(buffer, have, buffer.Length - have);
            if (n <= 0) return;
            have += n;
            while (true)
            {
                int end = Array.IndexOf(buffer, (byte)'\n', searched, have - searched);
                if (end < 0) { searched = have; break; }
                int stop = end > start && buffer[end - 1] == '\r' ? end - 1 : end;
                if (stop == start) kind = "";
                else if (Begins(buffer, start, stop, "event:")) kind = System.Text.Encoding.ASCII.GetString(buffer, start + 6, stop - start - 6).Trim();
                else if (Begins(buffer, start, stop, "data:"))
                {
                    try { Take(json.On(buffer, start + 5, stop), kind); }
                    catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { Failed?.Invoke($"a message of the kind '{kind}' could not be read ({e.Message})"); }
                }
                start = searched = end + 1;
            }
            if (start == have) have = start = searched = 0;
        }
    }

    private static bool Begins(byte[] text, int start, int end, string with)
    {
        if (end - start < with.Length) return false;
        for (int i = 0; i < with.Length; i++) if (text[start + i] != with[i]) return false;
        return true;
    }

    private void Take(JsonText json, string kind)
    {
        switch (kind)
        {
            case "":
                if (SatelliteReport.Read(json) is not { IsThings: false } report) return;
                // Nobody is taking them, such as while the game stands still: only what is new counts.
                while (Reports.Count > 40) Reports.TryDequeue(out _);
                Reports.Enqueue(report);
                break;
            case "things": if (WantsThings) Things = SatelliteThings.Read(json); break;
            case "quests": Quests = SatelliteQuests.Read(json); break;
            case "maps":
                if (json.Enter('{')) while (json.Next()) { if (json.Is("print")) MapsMark = json.Text(); else json.Skip(); }
                break;
        }
    }
}

using System.Collections.Concurrent;

namespace Sage.Api;

public sealed class SpikeSessions(TimeProvider? clock=null)
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> sessions = new();
    public string Create()
    {
        foreach (var pair in sessions.Where(x => x.Value < (clock??TimeProvider.System).GetUtcNow())) sessions.TryRemove(pair.Key, out _);
        var id = Guid.NewGuid().ToString("N"); sessions[id] = (clock??TimeProvider.System).GetUtcNow().AddHours(1); return id;
    }
    public bool Valid(string? id) => id != null && sessions.TryGetValue(id, out var expires) && expires > (clock??TimeProvider.System).GetUtcNow();
    public string[] RevokeAll() { var ids=sessions.Keys.ToArray(); foreach(var id in ids) Revoke(id); return ids; }
    public void Revoke(string id) => sessions.TryRemove(id, out _);
}

public sealed class StreamAttempt(string session, string requestId)
{
    public string Session { get; } = session;
    public string RequestId { get; } = requestId;
    public string Status { get; set; } = "running";
    public CancellationTokenSource Stop { get; } = new();
}

public sealed class SpikeStreams
{
    private readonly object gate = new();
    private readonly Dictionary<string, StreamAttempt> attempts = new();
    public (StreamAttempt? Attempt, string? Error) Begin(string session, string id, string prompt)
    {
        lock (gate)
        {
            var key = session + ":" + id;
            if (attempts.TryGetValue(key, out var previous)) return (previous, "duplicate_request");
            if (attempts.Values.Any(x => x.Session == session && x.Status == "running")) return (null, "generation_running");
            if (attempts.Count >= 1000)
                foreach(var old in attempts.Where(x=>x.Value.Status!="running").Take(250).ToArray())
                    attempts.Remove(old.Key);
            if (attempts.Count >= 1000) return (null, "spike_capacity_reached");
            var attempt = new StreamAttempt(session, id); attempts.Add(key, attempt); return (attempt, null);
        }
    }
    public bool Cancel(string session, string id)
    {
        lock (gate) { if (!attempts.TryGetValue(session + ":" + id, out var a)) return false; a.Stop.Cancel(); return true; }
    }
    public void Revoke(string session)
    {
        lock (gate) foreach (var item in attempts.Where(x => x.Value.Session == session).ToArray())
        { item.Value.Stop.Cancel(); attempts.Remove(item.Key); }
    }
    public object Status(string session)
    {
        lock (gate) return new { requests = attempts.Values.Count(x => x.Session == session), attempts = attempts.Values.Where(x => x.Session == session).Select(x => new { requestId = x.RequestId, status = x.Status }).ToArray() };
    }
    public void Finish(StreamAttempt a, string state) { lock (gate) if (a.Status == "running") a.Status = state; }
}

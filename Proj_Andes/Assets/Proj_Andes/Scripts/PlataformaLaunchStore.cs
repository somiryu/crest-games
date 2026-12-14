using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// A Plataforma launch whose data is held on this tablet until Plataforma is told it was completed (/complete). Its
/// sessions and its profile are not uploaded meanwhile. Saved locally so it survives the app being closed.
/// </summary>
[Serializable]
public class HeldLaunch
{
    public PlataformaClient.Launch launch;
    public string profileId;
    /// <summary>The profile already existed in Firestore (only its data was overwritten by Plataforma's).</summary>
    public bool profileOnServer;
    /// <summary>Every session (id_prueba) started for this launch.</summary>
    public List<string> sessionIds = new List<string>();
    /// <summary>Sessions that reached the closing screen.</summary>
    public List<string> finishedSessionIds = new List<string>();
    /// <summary>When the last session was finished (UTC, ISO 8601).</summary>
    public string lastFinishedAtUtc;
    /// <summary>Historias: the story (1, 2, 3...) each session played.</summary>
    public Dictionary<string, int> sessionNarratives = new Dictionary<string, int>();
    /// <summary>Historias: the stories already finished in this launch (a story can't be played twice in a launch).</summary>
    public List<int> finishedNarratives = new List<int>();

    public long LaunchId => launch?.launch_id ?? 0;
    public bool HasFinishedSessions => finishedSessionIds.Count > 0;
}

public static class PlataformaLaunchStore
{
    const string Key = "PlataformaHeldLaunches";
    static List<HeldLaunch> held;

    /// <summary>The launches held on this tablet, oldest first.</summary>
    public static IReadOnlyList<HeldLaunch> All { get { EnsureLoaded(); return held; } }

    public static HeldLaunch Find(long launchId) { EnsureLoaded(); return held.Find(h => h.LaunchId == launchId); }

    public static HeldLaunch Current => PlataformaSession.IsActive ? Find(PlataformaSession.CurrentLaunch.launch_id) : null;

    /// <summary>
    /// Starts holding a launch. The same launch opened again (its link reused) keeps the sessions it already had, so
    /// none of them can slip out of the hold.
    /// </summary>
    public static HeldLaunch Hold(PlataformaClient.Launch launch, string profileId, bool profileOnServer)
    {
        EnsureLoaded();
        var h = held.Find(x => x.LaunchId == launch.launch_id);
        if (h == null)
        {
            h = new HeldLaunch();
            held.Add(h);
        }
        h.launch = launch;
        h.profileId = profileId;
        h.profileOnServer = h.profileOnServer || profileOnServer;
        Save();
        return h;
    }

    /// <summary>A session of the launch in progress started (narrative: the story it plays, 0 in Juegos).</summary>
    public static void AddSessionToCurrent(string sessionId, int narrative = 0)
    {
        var h = Current;
        if (h == null || string.IsNullOrEmpty(sessionId) || h.sessionIds.Contains(sessionId)) return;
        h.sessionIds.Add(sessionId);
        if (narrative > 0) h.sessionNarratives[sessionId] = narrative;
        Save();
    }

    /// <summary>A session of the launch in progress reached its closing screen.</summary>
    public static void MarkFinishedInCurrent(string sessionId, DateTime finishedAtUtc)
    {
        var h = Current;
        if (h == null || !h.sessionIds.Contains(sessionId)) return;
        if (!h.finishedSessionIds.Contains(sessionId)) h.finishedSessionIds.Add(sessionId);
        if (h.sessionNarratives.TryGetValue(sessionId, out var narrative) && !h.finishedNarratives.Contains(narrative))
            h.finishedNarratives.Add(narrative);
        h.lastFinishedAtUtc = finishedAtUtc.ToString("yyyy-MM-ddTHH:mm:ssZ");
        Save();
    }

    /// <summary>Stops holding a launch: its data uploads normally from now on (after /complete).</summary>
    public static void Release(long launchId)
    {
        EnsureLoaded();
        if (held.RemoveAll(h => h.LaunchId == launchId) > 0) Save();
    }

    public static bool IsHeldSession(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return false;
        EnsureLoaded();
        return held.Exists(h => h.sessionIds.Contains(sessionId));
    }

    public static bool IsHeldProfile(string userId)
    {
        if (string.IsNullOrEmpty(userId)) return false;
        EnsureLoaded();
        return held.Exists(h => h.profileId == userId);
    }

    public static HashSet<string> HeldSessionIds()
    {
        EnsureLoaded();
        var ids = new HashSet<string>();
        foreach (var h in held) ids.UnionWith(h.sessionIds);
        return ids;
    }

    /// <summary>A copy of the queued sessions without the documents of held sessions.</summary>
    public static Dictionary<string, Dictionary<string, Dictionary<string, object>>> WithoutHeldSessions(
        Dictionary<string, Dictionary<string, Dictionary<string, object>>> sessions) => WithoutSessions(sessions, HeldSessionIds());

    public static Dictionary<string, Dictionary<string, Dictionary<string, object>>> WithoutSessions(
        Dictionary<string, Dictionary<string, Dictionary<string, object>>> sessions, HashSet<string> sessionIds)
    {
        var result = new Dictionary<string, Dictionary<string, Dictionary<string, object>>>();
        if (sessions == null) return result;
        foreach (var collection in sessions)
        {
            var docs = new Dictionary<string, Dictionary<string, object>>();
            foreach (var doc in collection.Value)
            {
                var inHeld = doc.Value != null && doc.Value.TryGetValue(DataIds.TestID, out var id) && id != null && sessionIds.Contains(id.ToString());
                if (!inHeld) docs.Add(doc.Key, doc.Value);
            }
            if (docs.Count > 0) result.Add(collection.Key, docs);
        }
        return result;
    }

    static void EnsureLoaded()
    {
        if (held != null) return;
        held = new List<HeldLaunch>();
        if (!PlayerPrefs.HasKey(Key)) return;
        try
        {
            var saved = JsonConvert.DeserializeObject<List<HeldLaunch>>(PlayerPrefs.GetString(Key));
            if (saved != null) held.AddRange(saved.FindAll(h => h != null && h.launch != null));
        }
        catch (Exception e)
        {
            Debug.LogError("Plataforma: couldn't read the held launches: " + e.Message);
        }
    }

    static void Save()
    {
        if (held.Count == 0) PlayerPrefs.DeleteKey(Key);
        else PlayerPrefs.SetString(Key, JsonConvert.SerializeObject(held));
        PlayerPrefs.Save();
    }

    /// <summary>Tests only: forgets the in-memory copy so the next access reads PlayerPrefs again.</summary>
    public static void ReloadForTests() => held = null;
}
